import type { ClockEventType, KioskAnswer, KioskClockRequest, KioskEmployee } from '@/types';

export const MAX_ENTRIES = 200;
export const MAX_AGE_MS = 24 * 60 * 60 * 1000;
export const UNDO_HOLD_MS = 3_000;
const MAX_PHOTO_ATTEMPTS = 5;

export interface OutboxEntry {
  eventLogId: string;
  companyId: string;
  personId: number;
  eventType: ClockEventType;
  locationId?: number;
  kioskDevice: string;
  /** ISO timestamp of the real tap. */
  eventDate: string;
  geoLocation?: string;
  /** Saved by earlier builds; sealed or dropped as soon as possible. */
  pin?: string;
  /** The sealed PIN, see pinProof.ts. */
  pinProof?: string;
  /** The server asked for this person's punches to be sent later. */
  waiting?: boolean;
  answers?: KioskAnswer[];
  photoUri?: string;
  photoUrl?: string;
  photoFailed?: boolean;
  photoAttempts: number;
  status: 'pending' | 'sending' | 'failed';
  /** Epoch ms. The entry is not sent before this (Undo window). */
  holdUntil: number;
  attempts: number;
  /** Epoch ms. Backoff gate after a transient failure. */
  nextAttemptAt: number;
  /** Epoch ms when the server refused it for good. */
  failedAt?: number;
  lastError?: string;
  createdAt: number;
}

export type NewPunch = Pick<
  OutboxEntry,
  'companyId' | 'personId' | 'eventType' | 'locationId' | 'kioskDevice' | 'geoLocation' | 'answers' | 'photoUri'
> & {
  /** Seals the PIN for the id and time the punch gets, so the PIN itself is never stored. */
  sealPin?: (punch: { eventLogId: string; eventDate: string }) => string;
};

export interface OutboxDeps {
  load(): Promise<OutboxEntry[]>;
  save(entries: OutboxEntry[]): Promise<void>;
  uploadPhoto(companyId: string, uri: string): Promise<string>;
  clock(companyId: string, request: KioskClockRequest): Promise<unknown>;
  now(): number;
  newId(): string;
  /** False while nothing should leave the tablet. */
  canSend?(): boolean;
  /** The company this tablet belongs to now. */
  companyId?(): string;
  /** A proof for a PIN that an earlier build saved in clear, when the site's key is known. */
  sealPin?(entry: OutboxEntry): Promise<string | undefined>;
}

/** A punch that was sent but whose effect the cached employee list may not show yet. */
export interface RecentlySent {
  eventLogId: string;
  personId: number;
  eventType: ClockEventType;
  eventDate: string;
  /** Epoch ms when the server accepted it. */
  sentAt: number;
}

/** How long a sent punch keeps overriding the cached status if no fresher data arrives. */
export const RECENT_MAX_AGE_MS = 2 * 60_000;
/** Employee data must be fetched this long after the send to be trusted over the overlay. */
export const RECENT_MARGIN_MS = 5_000;

export interface OutboxSnapshot {
  entries: OutboxEntry[];
  /** In-memory only: punches sent recently, kept so In/Out does not flip back before a refetch. */
  recentSent: RecentlySent[];
  pendingCount: number;
  failedCount: number;
  /** True when the queue holds more than MAX_ENTRIES or an entry older than MAX_AGE_MS. */
  overCap: boolean;
}

/** Milliseconds left in an entry's Undo window (0 when closed or unknown). */
export function undoRemainingMs(entry: { holdUntil: number } | undefined, now: number): number {
  return entry ? Math.max(0, entry.holdUntil - now) : 0;
}

export class OutboxStorageError extends Error {
  constructor(message = 'Could not save the punch on this device') {
    super(message);
    this.name = 'OutboxStorageError';
  }
}

/** The server turned the tablet away, not the punch. */
function isKeyError(err: unknown): boolean {
  const code = (err as { response?: { data?: { code?: string } } })?.response?.data?.code;
  return code === 'kiosk_key_refused' || code === 'kiosk_activation_required';
}

const REFUSED_SHOWN_MS = 7 * 24 * 60 * 60 * 1000;

/** The punches to keep on the screen so that nobody believes they were recorded. */
export function refusedToShow(entries: OutboxEntry[], companyId: string, now: number): OutboxEntry[] {
  return entries.filter(
    (e) => e.status === 'failed' && e.companyId === companyId && now - (e.failedAt ?? e.createdAt) < REFUSED_SHOWN_MS
  );
}

/** 4xx (except 408/429) will never succeed on retry; everything else is transient. */
export function isPermanentError(err: unknown): boolean {
  const response = (err as { response?: { status?: number; data?: { code?: string } } })?.response;
  // A tablet that was switched off keeps its punches, to send them once it is activated again.
  if (isKeyError(err)) return false;
  const status = response?.status;
  return typeof status === 'number' && status >= 400 && status < 500 && status !== 408 && status !== 429;
}

export class Outbox {
  private entries: OutboxEntry[] = [];
  private listeners = new Set<() => void>();
  private draining = false;
  /** Every save goes through this chain so an older, slower save can never land after a newer one. */
  private saveChain: Promise<void> = Promise.resolve();
  private recentSent: RecentlySent[] = [];
  private snapshot: OutboxSnapshot = { entries: [], recentSent: [], pendingCount: 0, failedCount: 0, overCap: false };

  constructor(private readonly deps: OutboxDeps) {}

  /** Load persisted entries; anything left "sending" by a crash goes back to pending. */
  async init(): Promise<void> {
    const loaded = await this.deps.load();
    this.entries = loaded.map((e) => (e.status === 'sending' ? { ...e, status: 'pending' as const } : e));
    await this.sealSaved();
    this.publish();
  }

  async enqueue(punch: NewPunch): Promise<{ eventLogId: string; eventDate: string }> {
    const now = this.deps.now();
    const { sealPin, ...rest } = punch;
    const eventLogId = this.deps.newId();
    const eventDate = new Date(now).toISOString();
    const entry: OutboxEntry = {
      ...rest,
      pinProof: sealPin?.({ eventLogId, eventDate }),
      eventLogId,
      eventDate,
      photoAttempts: 0,
      status: 'pending',
      holdUntil: now + UNDO_HOLD_MS,
      attempts: 0,
      nextAttemptAt: 0,
      createdAt: now,
    };
    // Added synchronously so concurrent enqueue/undo/drain never work from a stale copy.
    this.entries = [...this.entries, entry];
    this.publish();
    try {
      await this.save();
    } catch {
      this.entries = this.entries.filter((e) => e.eventLogId !== entry.eventLogId);
      this.publish();
      throw new OutboxStorageError();
    }
    return { eventLogId: entry.eventLogId, eventDate: entry.eventDate };
  }

  /** Removes the punch if it is still inside its Undo window and unsent. */
  async undo(eventLogId: string): Promise<boolean> {
    const entry = this.entries.find((e) => e.eventLogId === eventLogId);
    if (!entry || entry.status !== 'pending' || this.deps.now() >= entry.holdUntil) return false;
    this.entries = this.entries.filter((e) => e.eventLogId !== eventLogId);
    this.recentSent = this.recentSent.filter((r) => r.eventLogId !== eventLogId);
    await this.persist();
    this.publish();
    return true;
  }

  /** For starting over: drops what was never accepted or refused. */
  async discardUnsent(): Promise<void> {
    this.entries = this.entries.filter((e) => e.status === 'failed');
    this.publish();
    await this.persist();
  }

  /**
   * Sends due entries oldest first. Stops at the first transient failure to keep order. A person the server told
   * to wait holds up only their own punches.
   */
  async drain(): Promise<void> {
    if (this.draining) return;
    this.draining = true;
    try {
      await this.sealSaved();
      const waiting = new Set<number>();
      for (const id of this.entries.map((e) => e.eventLogId)) {
        const entry = this.entries.find((e) => e.eventLogId === id);
        if (!entry || entry.status !== 'pending') continue;
        if (this.deps.canSend && !this.deps.canSend()) break;
        // Left from before the tablet changed company: its key can't send it, so it must not block.
        if (this.deps.companyId && entry.companyId !== this.deps.companyId()) continue;
        if (waiting.has(entry.personId)) continue;
        const now = this.deps.now();
        if (entry.waiting && now < entry.nextAttemptAt) {
          waiting.add(entry.personId);
          continue;
        }
        // Not due yet: everything behind it is newer, so wait too. This keeps punches in order.
        if (now < entry.holdUntil || now < entry.nextAttemptAt) break;
        const ok = await this.sendOne(entry);
        if (!ok) break;
        if (this.entries.some((e) => e.eventLogId === id && e.waiting)) waiting.add(entry.personId);
      }
    } finally {
      this.draining = false;
    }
  }

  /** Re-evaluates clock-dependent state (overCap); notifies subscribers only if it changed. */
  refresh(): void {
    const before = this.snapshot;
    this.publish(false);
    if (this.snapshot.overCap !== before.overCap) this.listeners.forEach((l) => l());
    else this.snapshot = before;
  }

  getSnapshot(): OutboxSnapshot {
    return this.snapshot;
  }

  subscribe(listener: () => void): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  // ── internals ──────────────────────────────────────────────────────────────

  /** Returns false when a transient failure means the rest of the queue should wait. */
  private async sendOne(entry: OutboxEntry): Promise<boolean> {
    this.patch(entry.eventLogId, { status: 'sending' });
    let photoUrl = entry.photoUrl;
    let photoFailed = entry.photoFailed ?? false;

    if (entry.photoUri && !photoUrl && !photoFailed) {
      try {
        photoUrl = await this.deps.uploadPhoto(entry.companyId, entry.photoUri);
        this.patch(entry.eventLogId, { photoUrl });
      } catch (err) {
        const attempts = entry.photoAttempts + 1;
        if (await this.toldToWait(entry, err)) return true;
        if (isKeyError(err)) {
          this.retryLater(entry, err, {});
          await this.persist();
          return false;
        }
        if (isPermanentError(err) || attempts >= MAX_PHOTO_ATTEMPTS) {
          photoFailed = true; // give up on the photo; never lose the time record
          this.patch(entry.eventLogId, { photoFailed: true, photoAttempts: attempts });
        } else {
          this.retryLater(entry, err, { photoAttempts: attempts });
          await this.persist();
          return false;
        }
      }
    }

    try {
      await this.deps.clock(entry.companyId, {
        personId: entry.personId,
        eventType: entry.eventType,
        locationId: entry.locationId,
        kioskDevice: entry.kioskDevice,
        geoLocation: entry.geoLocation,
        answers: entry.answers,
        pin: entry.pin,
        pinProof: entry.pinProof,
        eventLogId: entry.eventLogId,
        eventDate: entry.eventDate,
        photoUrl: photoFailed ? undefined : photoUrl,
      });
      this.entries = this.entries.filter((e) => e.eventLogId !== entry.eventLogId);
      this.recentSent = [
        ...this.recentSent,
        {
          eventLogId: entry.eventLogId,
          personId: entry.personId,
          eventType: entry.eventType,
          eventDate: entry.eventDate,
          sentAt: this.deps.now(),
        },
      ];
      await this.persist();
      this.publish();
      return true;
    } catch (err) {
      if (isPermanentError(err)) {
        this.patch(entry.eventLogId, {
          status: 'failed', failedAt: this.deps.now(), lastError: errorMessage(err),
          pin: undefined, pinProof: undefined,
        });
        await this.persist();
        return true; // a permanently failed punch must not block the ones behind it
      }
      if (await this.toldToWait(entry, err)) return true;
      this.retryLater(entry, err, {});
      await this.persist();
      return false;
    }
  }

  /** A 429 keeps the punch for as long as the server says, without counting against it. */
  private async toldToWait(entry: OutboxEntry, err: unknown): Promise<boolean> {
    const response = (err as { response?: { status?: number; headers?: Record<string, string> } })?.response;
    if (response?.status !== 429) return false;
    const seconds = Number(response.headers?.['retry-after']) || 60;
    this.patch(entry.eventLogId, {
      status: 'pending', waiting: true, nextAttemptAt: this.deps.now() + seconds * 1000, lastError: errorMessage(err),
    });
    await this.persist();
    return true;
  }

  private async sealSaved(): Promise<void> {
    if (!this.deps.sealPin) return;
    for (const entry of this.entries.filter((e) => e.pin)) {
      const pinProof = await this.deps.sealPin(entry).catch(() => undefined);
      if (!pinProof) continue;
      this.patch(entry.eventLogId, { pin: undefined, pinProof });
      await this.persist();
    }
  }

  private retryLater(entry: OutboxEntry, err: unknown, extra: Partial<OutboxEntry>): void {
    const attempts = entry.attempts + 1;
    const backoff = Math.min(60_000, 2_000 * 2 ** attempts);
    this.patch(entry.eventLogId, {
      ...extra,
      status: 'pending',
      waiting: false,
      attempts,
      nextAttemptAt: this.deps.now() + backoff,
      lastError: errorMessage(err),
    });
  }

  private patch(eventLogId: string, changes: Partial<OutboxEntry>): void {
    this.entries = this.entries.map((e) => (e.eventLogId === eventLogId ? { ...e, ...changes } : e));
    this.publish();
  }

  /** Queues a save of the latest entries; rejects if this save fails, later saves are unaffected. */
  private save(): Promise<void> {
    const run = this.saveChain.then(() => this.deps.save(this.entries));
    this.saveChain = run.catch(() => undefined);
    return run;
  }

  private async persist(): Promise<void> {
    try {
      await this.save();
    } catch {
      // The in-memory queue is still correct; the next successful save catches up.
    }
  }

  private publish(notify = true): void {
    const now = this.deps.now();
    // Failed punches are kept for the badge but must not, by age alone, keep the queue "over cap".
    const oldest = this.entries
      .filter((e) => e.status !== 'failed')
      .reduce((min, e) => Math.min(min, e.createdAt), Infinity);
    this.recentSent = this.recentSent.filter((r) => now - r.sentAt < RECENT_MAX_AGE_MS);
    this.snapshot = {
      entries: this.entries,
      recentSent: this.recentSent,
      pendingCount: this.entries.filter((e) => e.status !== 'failed').length,
      failedCount: this.entries.filter((e) => e.status === 'failed').length,
      overCap: this.entries.length > MAX_ENTRIES || (oldest !== Infinity && now - oldest > MAX_AGE_MS),
    };
    if (notify) this.listeners.forEach((l) => l());
  }
}

function errorMessage(err: unknown): string {
  return err instanceof Error ? err.message : String(err);
}

/**
 * Server status for each person, with this tablet's own punches applied on top: unsent ones,
 * and recently sent ones until the employee data is provably newer than the send
 * (fetched after sentAt + RECENT_MARGIN_MS) or the overlay is older than RECENT_MAX_AGE_MS.
 */
export function applyPendingStatus(
  employees: KioskEmployee[],
  entries: OutboxEntry[],
  recentSent: RecentlySent[] = [],
  dataUpdatedAt = 0,
  now: number = Date.now()
): KioskEmployee[] {
  const latest = new Map<number, { eventType: ClockEventType; eventDate: string }>();
  const consider = (personId: number, eventType: ClockEventType, eventDate: string) => {
    const cur = latest.get(personId);
    if (!cur || eventDate > cur.eventDate) latest.set(personId, { eventType, eventDate });
  };
  for (const e of entries) {
    if (e.status !== 'failed') consider(e.personId, e.eventType, e.eventDate);
  }
  for (const r of recentSent) {
    const superseded = dataUpdatedAt > r.sentAt + RECENT_MARGIN_MS;
    const expired = now - r.sentAt >= RECENT_MAX_AGE_MS;
    if (!superseded && !expired) consider(r.personId, r.eventType, r.eventDate);
  }
  if (latest.size === 0) return employees;
  return employees.map((emp) => {
    const e = latest.get(emp.personId);
    return e ? { ...emp, statusShiftWork: e.eventType === 'ClockIn' ? 'OnShift' : 'OffShift' } : emp;
  });
}
