export interface PunchAnswer { kioskQuestionId: number; answerText: string }

export interface NewPunch {
  companyId: string;
  personId: number;
  /** "button" is the round button; "tag" is a tap on the site's NFC tag, where the server says in or out. */
  kind: 'button' | 'tag';
  /** For a tag, what the phone expects, so the screen is right until the server answers. */
  eventType: 'clockin' | 'clockout';
  /** When the person tapped. */
  eventDate: string;
  device: string;
  locationId?: number;
  tagKey?: string;
  geoLocation?: string;
  photoUri?: string;
  answers?: PunchAnswer[];
}

export interface PunchEntry extends NewPunch {
  eventLogId: string;
  status: 'pending' | 'failed';
  attempts: number;
  nextAttemptAt: number;
  photoUrl?: string;
  photoAttempts: number;
  /** The server has the punch; only the answers are still to go. */
  sentAs?: string;
  errorCode?: string;
}

export interface SentPunch { eventLogId: string; eventType: string; eventDate: string | Date }

export type PunchOutcome =
  | { status: 'sent'; result: SentPunch }
  | { status: 'waiting'; error?: unknown }
  | { status: 'refused'; error: unknown };

export interface OutboxDeps {
  load(): Promise<PunchEntry[]>;
  save(entries: PunchEntry[]): Promise<void>;
  /** Who is signed in now. */
  who(): Promise<{ companyId: string; personId: number } | null>;
  uploadPhoto(uri: string): Promise<string>;
  send(entry: PunchEntry): Promise<SentPunch>;
  sendAnswers(eventLogId: string, answers: PunchAnswer[]): Promise<unknown>;
  onSent(entry: PunchEntry, result: SentPunch): Promise<void>;
  onRefused(entry: PunchEntry): Promise<void>;
  discardPhoto(uri: string): Promise<void>;
  now(): number;
  newId(): string;
}

/** The same tap reported twice, or a button pressed again because nothing seemed to happen. */
const SAME_TAP_MS = 60_000;
const MAX_PHOTO_REFUSALS = 5;
const MAX_WAIT_MS = 60_000;

/** Whether the server will answer the same however often it is asked. */
function isRefusal(error: unknown): boolean {
  const { statusCode, code } = (error ?? {}) as { statusCode?: number; code?: string };
  if (code === 'second_step_required' || code === 'other_person') return false;
  // Without a code, a 404 is a server that doesn't have the route yet.
  if (statusCode === 404) return !!code;
  return typeof statusCode === 'number' && statusCode >= 400 && statusCode < 500 && ![401, 408, 429].includes(statusCode);
}

/**
 * Punches are written here first and sent from here, oldest first, so they survive having no signal, closing the app
 * and restarting the phone. Each keeps one id, so sending it again never records it twice.
 */
export class PunchOutbox {
  private entries: PunchEntry[] = [];
  private listeners = new Set<() => void>();
  private ready: Promise<void> | null = null;
  private running: Promise<void> = Promise.resolve();
  private writing: Promise<void> = Promise.resolve();
  private outcomes = new Map<string, PunchOutcome>();

  constructor(private readonly deps: OutboxDeps) {}

  init(): Promise<void> {
    this.ready ??= this.deps.load()
      .then((entries) => { this.publish(entries); })
      .catch((error) => { this.ready = null; throw error; });
    return this.ready;
  }

  async add(punch: NewPunch): Promise<PunchEntry> {
    await this.init();
    const at = Date.parse(punch.eventDate);
    const same = this.entries.find((e) => e.status === 'pending' && !e.sentAs && e.kind === punch.kind
      && e.personId === punch.personId && e.companyId === punch.companyId
      && (punch.kind === 'tag' ? e.tagKey === punch.tagKey : e.eventType === punch.eventType)
      && Math.abs(Date.parse(e.eventDate) - at) < SAME_TAP_MS);
    if (same) return same;

    const entry: PunchEntry = { ...punch, eventLogId: this.deps.newId(), status: 'pending', attempts: 0, nextAttemptAt: 0, photoAttempts: 0 };
    this.publish([...this.entries, entry]);
    try {
      await this.save();
    } catch (error) {
      this.publish(this.entries.filter((e) => e.eventLogId !== entry.eventLogId));
      throw error;
    }
    return entry;
  }

  /** Sends what is due. Calls made meanwhile run after, never side by side. */
  drain(): Promise<void> {
    const run = this.running.then(() => this.sendDue());
    this.running = run.catch(() => undefined);
    return run;
  }

  /** Tries at once, also a punch that was waiting to be tried again, and says what became of this one. */
  async sendNow(eventLogId: string): Promise<PunchOutcome> {
    await this.retryNow();
    return this.outcomes.get(eventLogId) ?? { status: 'waiting' };
  }

  async retryNow(): Promise<void> {
    await this.init();
    this.publish(this.entries.map((e) => ({ ...e, nextAttemptAt: 0 })));
    await this.drain();
  }

  async dismiss(eventLogId: string): Promise<void> {
    await this.init();
    await this.remove(eventLogId);
  }

  getSnapshot = (): PunchEntry[] => this.entries;

  subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  private async sendDue(): Promise<void> {
    await this.init();
    const who = await this.deps.who();
    if (!who) return;
    for (const { eventLogId } of this.entries) {
      const entry = this.entries.find((e) => e.eventLogId === eventLogId);
      if (!entry || entry.status !== 'pending') continue;
      if (entry.companyId !== who.companyId || entry.personId !== who.personId) continue;
      if (entry.sentAs) {
        await this.sendAnswers(entry);
        continue;
      }
      // Everything behind it is newer, so it waits too.
      if (this.deps.now() < entry.nextAttemptAt || !(await this.sendOne(entry))) break;
    }
  }

  /** False when the ones behind it have to wait. */
  private async sendOne(entry: PunchEntry): Promise<boolean> {
    let current = entry;
    if (current.photoUri && !current.photoUrl && current.photoAttempts < MAX_PHOTO_REFUSALS) {
      try {
        current = await this.patch(current, { photoUrl: await this.deps.uploadPhoto(current.photoUri) });
      } catch (error) {
        // Only a photo the server turned down counts against it: without signal it just waits.
        const refused = /Upload failed: \d{3}/.test(String((error as Error)?.message));
        current = await this.patch(current, { photoAttempts: current.photoAttempts + (refused ? 1 : 0) });
        if (current.photoAttempts < MAX_PHOTO_REFUSALS) return this.later(current, error);
      }
    }

    let result: SentPunch;
    try {
      result = await this.deps.send(current);
    } catch (error) {
      if (!isRefusal(error)) return this.later(current, error);
      this.outcomes.set(current.eventLogId, { status: 'refused', error });
      // Before the screens look again, so nothing still counts it.
      await this.deps.onRefused(current).catch(() => undefined);
      await this.patch(current, { status: 'failed', errorCode: (error as { code?: string }).code });
      return true;
    }

    this.outcomes.set(current.eventLogId, { status: 'sent', result });
    // Before it leaves the queue, so the screen never shows the state from before the punch.
    await this.deps.onSent(current, result).catch(() => undefined);
    if (current.photoUri) await this.deps.discardPhoto(current.photoUri).catch(() => undefined);
    if (current.answers?.length) await this.sendAnswers(await this.patch(current, { sentAs: result.eventLogId }));
    else await this.remove(current.eventLogId);
    return true;
  }

  private async sendAnswers(entry: PunchEntry): Promise<void> {
    if (this.deps.now() < entry.nextAttemptAt) return;
    try {
      await this.deps.sendAnswers(entry.sentAs!, entry.answers!);
    } catch (error) {
      if (!isRefusal(error)) {
        await this.later(entry, error);
        return;
      }
    }
    await this.remove(entry.eventLogId);
  }

  private async later(entry: PunchEntry, error: unknown): Promise<boolean> {
    if (!entry.sentAs) this.outcomes.set(entry.eventLogId, { status: 'waiting', error });
    const attempts = entry.attempts + 1;
    await this.patch(entry, { attempts, nextAttemptAt: this.deps.now() + Math.min(MAX_WAIT_MS, 2_000 * 2 ** attempts) });
    return false;
  }

  private async patch(entry: PunchEntry, changes: Partial<PunchEntry>): Promise<PunchEntry> {
    const next = { ...entry, ...changes };
    this.publish(this.entries.map((e) => (e.eventLogId === entry.eventLogId ? next : e)));
    await this.persist();
    return next;
  }

  private async remove(eventLogId: string): Promise<void> {
    this.publish(this.entries.filter((e) => e.eventLogId !== eventLogId));
    await this.persist();
  }

  /** One write at a time, always of the latest list. */
  private save(): Promise<void> {
    const run = this.writing.then(() => this.deps.save(this.entries));
    this.writing = run.catch(() => undefined);
    return run;
  }

  private persist(): Promise<void> {
    // The list in memory is right; the next write that works catches up.
    return this.save().catch(() => undefined);
  }

  private publish(entries: PunchEntry[]): void {
    this.entries = entries;
    this.listeners.forEach((l) => l());
  }
}
