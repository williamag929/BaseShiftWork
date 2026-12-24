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
  /** Uploads that failed without the store turning the photo down, and since when. */
  photoFailures?: number;
  photoFailedAt?: number;
  /** Answers from the server since the phone was last without signal, that were not the punch going in. */
  failures?: number;
  /** Of those, the ones about this punch: a server that is failing (5xx) is not. */
  refusals?: number;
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
  /** Where the kept photo is now; null when it is gone. */
  findPhoto?(ref: string): Promise<string | null>;
  uploadPhoto(uri: string): Promise<string>;
  /** Whether the phone says it is connected. */
  online?(): Promise<boolean>;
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
/** A photo that keeps failing for this long stops holding its punch back. */
const PHOTO_PATIENCE_MS = 3_600_000;
const STUCK_AFTER = 5;
const MAX_WAIT_MS = 60_000;
/** Statuses that say "not now", whatever is being sent. */
const NOT_NOW = [401, 408, 429];

/** The refusals that mean the server holds the punch for the office. Anything else waits on the phone. */
export const FINAL_CODES = ['punch_refused', 'NFC_REQUIRED', 'TAG_NOT_FOUND', 'SITE_NOT_FOUND', 'EVENT_DATE_INVALID', 'ALREADY_ON_SHIFT', 'NOT_ON_SHIFT', 'TRANSITION_CONFLICT'];

const isFinal = (error: unknown) => FINAL_CODES.includes((error as { code?: string } | null)?.code ?? '');

const turnedDown = (status: number) => status >= 400 && status < 500 && !NOT_NOW.includes(status);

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
  /** The id the server knows a sent punch by: not the phone's when it matched an earlier one. */
  private sentIds = new Map<string, string>();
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
    // Only the last one: in, out and in again are three punches, however close.
    const last = this.entries.filter((e) => e.status === 'pending' && !e.sentAs
      && e.personId === punch.personId && e.companyId === punch.companyId).at(-1);
    if (last && last.kind === punch.kind && Math.abs(Date.parse(last.eventDate) - at) < SAME_TAP_MS
      && (punch.kind === 'tag' ? last.tagKey === punch.tagKey : last.eventType === punch.eventType)) return last;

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

  /** Answers given after the punch was made go with it, or after it when it has already gone. */
  async answer(punch: PunchEntry, answers: PunchAnswer[], sentAs?: string): Promise<void> {
    await this.init();
    const kept = this.entries.find((e) => e.eventLogId === punch.eventLogId);
    // A punch already held for the office goes again, so the answers reach it there.
    const entry: PunchEntry = kept
      ? { ...kept, answers, status: 'pending', nextAttemptAt: kept.sentAs || kept.status === 'failed' ? 0 : kept.nextAttemptAt }
      : { ...punch, photoUri: undefined, answers, sentAs: sentAs ?? this.sentIds.get(punch.eventLogId) ?? punch.eventLogId, status: 'pending', attempts: 0, nextAttemptAt: 0 };
    this.publish(kept ? this.entries.map((e) => (e === kept ? entry : e)) : [...this.entries, entry]);
    await this.persist();
    await this.drain();
  }

  /** Forgets everything but what is asked to stay, on the phone too. */
  async keep(stays: (entry: PunchEntry) => boolean): Promise<void> {
    // Saving a list that was never read would lose what the phone holds.
    await this.init();
    this.publish(this.entries.filter(stays));
    await this.persist();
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
    if (!this.entries.some((e) => e.status === 'pending')) return;
    const who = await this.deps.who();
    if (!who) return;
    let passed = false;
    for (const { eventLogId } of this.entries) {
      const entry = this.entries.find((e) => e.eventLogId === eventLogId);
      if (!entry || entry.status !== 'pending') continue;
      if (entry.companyId !== who.companyId || entry.personId !== who.personId) continue;
      if (entry.sentAs) {
        await this.sendAnswers(entry);
        continue;
      }
      // For a tag the server decides in or out from what came before, so it never goes ahead of an older one.
      if (passed && entry.kind === 'tag') break;
      if (this.deps.now() >= entry.nextAttemptAt && (await this.sendOne(entry))) continue;
      // Everything behind it is newer, so it waits too, unless the trouble is this one's alone.
      const now = this.entries.find((e) => e.eventLogId === eventLogId);
      if ((now?.refusals ?? 0) < STUCK_AFTER) break;
      passed = true;
    }
  }

  /** False when the ones behind it have to wait. */
  private async sendOne(entry: PunchEntry): Promise<boolean> {
    let current = entry;
    if (current.photoUri && !current.photoUrl && current.photoAttempts < MAX_PHOTO_REFUSALS) {
      const uri = this.deps.findPhoto ? await this.deps.findPhoto(current.photoUri) : current.photoUri;
      if (uri) {
        try {
          current = await this.patch(current, { photoUrl: await this.deps.uploadPhoto(uri) });
        } catch (error) {
          const status = Number(/Upload failed: (\d{3})/.exec(String((error as Error)?.message))?.[1]);
          if (turnedDown(status)) {
            current = await this.patch(current, { photoAttempts: current.photoAttempts + 1 });
            if (current.photoAttempts < MAX_PHOTO_REFUSALS) return this.later(current, error);
          } else {
            // Without a connection there was nothing to fail: that time is not counted.
            if (!status && this.deps.online && !(await this.deps.online())) return this.later(current, error);
            const failures = (current.photoFailures ?? 0) + 1;
            const since = current.photoFailedAt ?? this.deps.now();
            current = await this.patch(current, { photoFailures: failures, photoFailedAt: since });
            if (failures < MAX_PHOTO_REFUSALS || this.deps.now() - since < PHOTO_PATIENCE_MS) return this.later(current, error);
          }
        }
      }
    }

    let result: SentPunch;
    try {
      result = await this.deps.send(current);
    } catch (error) {
      if (!isFinal(error)) return this.later(current, error);
      // Answers given while it was on its way are not in what the office got, so it goes once more.
      const answered = this.entries.find((e) => e.eventLogId === current.eventLogId)?.answers !== current.answers;
      // Before the screens look again, so nothing still counts it. Only once: they may have clocked again since.
      if (!current.errorCode) await this.deps.onRefused(current).catch(() => undefined);
      const held = await this.patch(current, { status: answered ? 'pending' : 'failed', errorCode: current.errorCode ?? (error as { code?: string }).code, nextAttemptAt: 0 });
      const passed = answered ? await this.sendOne(held) : true;
      this.outcomes.set(current.eventLogId, { status: 'refused', error });
      return passed;
    }

    this.sentIds.set(current.eventLogId, result.eventLogId);
    this.outcomes.set(current.eventLogId, { status: 'sent', result });
    // Before it leaves the queue, so the screen never shows the state from before the punch.
    await this.deps.onSent(current, result).catch(() => undefined);
    if (current.photoUri) await this.deps.discardPhoto(current.photoUri).catch(() => undefined);
    // Answers may have been given while it was on its way, or while the screens were told.
    current = this.entries.find((e) => e.eventLogId === current.eventLogId) ?? current;
    if (current.answers?.length) await this.sendAnswers(await this.patch(current, { sentAs: result.eventLogId }));
    else await this.remove(current.eventLogId);
    return true;
  }

  private async sendAnswers(entry: PunchEntry): Promise<void> {
    if (this.deps.now() < entry.nextAttemptAt) return;
    const answers = entry.answers!;
    // The punch is already in; answers the server turns down are not asked again.
    const refused = (error: unknown) => turnedDown((error as { statusCode?: number }).statusCode ?? 0);
    try {
      try {
        await this.deps.sendAnswers(entry.sentAs!, answers);
      } catch (error) {
        if (!refused(error)) throw error;
        // One question deleted meanwhile must not cost the others: each goes by itself.
        for (const answer of answers.length > 1 ? answers : []) {
          await this.deps.sendAnswers(entry.sentAs!, [answer]).catch((e) => { if (!refused(e)) throw e; });
        }
      }
    } catch (error) {
      await this.later(entry, error);
      return;
    }
    await this.remove(entry.eventLogId);
  }

  private async later(entry: PunchEntry, error: unknown): Promise<boolean> {
    if (!entry.sentAs) this.outcomes.set(entry.eventLogId, { status: 'waiting', error });
    const attempts = entry.attempts + 1;
    const status = (error as { statusCode?: number } | null)?.statusCode;
    const counted: Partial<PunchEntry> = {};
    if (status === 0) {
      // No signal: what was counted before starts again, and so does the wait for the photo.
      Object.assign(counted, { failures: 0, refusals: 0, photoFailures: 0, photoFailedAt: undefined });
    } else if (status && !NOT_NOW.includes(status)) {
      counted.failures = (entry.failures ?? 0) + 1;
      if (status < 500) counted.refusals = (entry.refusals ?? 0) + 1;
    }
    await this.patch(entry, { ...counted, attempts, nextAttemptAt: this.deps.now() + Math.min(MAX_WAIT_MS, 2_000 * 2 ** attempts) });
    return false;
  }

  private async patch(entry: PunchEntry, changes: Partial<PunchEntry>): Promise<PunchEntry> {
    // Onto what is kept now: answers may have been added while this one was on its way.
    const next = { ...(this.entries.find((e) => e.eventLogId === entry.eventLogId) ?? entry), ...changes };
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
