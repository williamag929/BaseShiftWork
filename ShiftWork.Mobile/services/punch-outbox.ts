import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Crypto from 'expo-crypto';
import { File, Paths } from 'expo-file-system';
import * as Network from 'expo-network';
import { AppState, Platform } from 'react-native';
import { dbService } from './db';
import { kioskService } from './kiosk.service';
import { nfcPunchService } from './nfc-punch.service';
import { phonePunchService } from './phone-punch.service';
import { punchReminders } from './punch-reminders';
import { PunchOutbox, type NewPunch, type PunchEntry, type PunchOutcome, type SentPunch } from './punch-outbox.service';
import { getAccessToken, hasSession } from './session';
import { uploadService } from './upload.service';
import { clearActiveClockInAt, getActiveClockInAt, saveActiveClockInAt } from '@/utils';
import { getCompanyId, getUserData } from '@/utils/storage.utils';
import type { ShiftEventDto } from '@/types/api';

const KEY = 'punch_outbox_v1';
/** What could not be read: kept until it reaches the office, and also after. */
const UNREADABLE = `${KEY}_unreadable`;
const SHARED = `${KEY}_shared`;
/** Where punches still to reach the office live. */
export const UNSENT_KEYS: readonly string[] = [KEY, UNREADABLE];
/** Somebody is looking at the screen: after this long they are told it is saved and will be sent. */
const ANSWER_WAIT_MS = 8_000;

export type SentResult = SentPunch & { locationId?: number; geofenceStatus?: ShiftEventDto['geofenceStatus']; repeated?: boolean; clockOffsetSeconds?: number };

export function sentEvent(entry: PunchEntry, result: SentResult): ShiftEventDto {
  // The screens read the dates of an event as they come from the server; the other fields are filled by the next reading.
  return {
    eventLogId: result.eventLogId,
    eventDate: new Date(result.eventDate),
    eventType: result.eventType as ShiftEventDto['eventType'],
    companyId: entry.companyId,
    personId: entry.personId,
    locationId: result.locationId ?? entry.locationId,
    geofenceStatus: result.geofenceStatus,
  } as ShiftEventDto;
}

const listeners = new Set<(entry: PunchEntry, result: SentResult) => Promise<unknown> | void>();

/** For the screens, to show what was just sent. */
export function onPunchSent(listener: (entry: PunchEntry, result: SentResult) => Promise<unknown> | void): () => void {
  listeners.add(listener);
  return () => { listeners.delete(listener); };
}

const listOf = async (key: string): Promise<string[]> => {
  const text = await AsyncStorage.getItem(key);
  if (!text) return [];
  try {
    const list = JSON.parse(text);
    if (Array.isArray(list) && list.every((x) => typeof x === 'string')) return list;
  } catch { /* what an older build set aside, as it was */ }
  return [text];
};

async function setAside(text: string): Promise<void> {
  const list = await listOf(UNREADABLE);
  if (!list.includes(text)) await AsyncStorage.setItem(UNREADABLE, JSON.stringify([...list, text]));
}

export const unreadablePunches = async (): Promise<string[]> => [...(await listOf(SHARED)), ...(await listOf(UNREADABLE))];
export const unreadableIsNew = async (): Promise<boolean> => (await listOf(UNREADABLE)).length > 0;

export async function unreadablePunchesShared(): Promise<void> {
  const [kept, shared] = [await listOf(UNREADABLE), await listOf(SHARED)];
  await AsyncStorage.setItem(SHARED, JSON.stringify([...shared, ...kept]));
  await AsyncStorage.removeItem(UNREADABLE);
}

const isEntry = (value: unknown): boolean => {
  const e = value as Partial<PunchEntry> | null;
  return !!e && typeof e.eventLogId === 'string' && typeof e.companyId === 'string' && typeof e.personId === 'number'
    && typeof e.eventDate === 'string' && typeof e.eventType === 'string';
};

/** The folder of the app moves when it is updated, so a kept photo is known by its name alone. */
export const photoName = (ref: string): string => ref.split('/').pop()!;

const isKept = (ref: string) => /^punch-[^/]+\.jpg$/.test(photoName(ref));

async function findPhoto(ref: string): Promise<string | null> {
  if (Platform.OS === 'web') return ref;
  try {
    const file = isKept(ref) ? new File(Paths.document, photoName(ref)) : new File(ref);
    return file.exists ? file.uri : null;
  } catch {
    return null;
  }
}

export const outbox = new PunchOutbox({
  load: async () => {
    const text = await AsyncStorage.getItem(KEY);
    if (!text) return [];
    let list: unknown;
    try { list = JSON.parse(text); } catch { list = null; }
    // An unreadable list must not stop anybody from clocking in, nor be written over.
    if (!Array.isArray(list)) {
      await setAside(text);
      await AsyncStorage.removeItem(KEY);
      return [];
    }
    const good = list.filter(isEntry) as PunchEntry[];
    if (good.length < list.length) {
      await setAside(JSON.stringify(list.filter((x) => !isEntry(x))));
      await AsyncStorage.setItem(KEY, JSON.stringify(good));
    }
    return good;
  },
  save: (entries) => AsyncStorage.setItem(KEY, JSON.stringify(entries)),
  // Read from the phone's storage: in the background no screen has restored the session.
  who: async () => {
    const [signedIn, user, companyId] = await Promise.all([hasSession(), getUserData(), getCompanyId()]);
    return signedIn && user?.personId && companyId ? { companyId, personId: Number(user.personId) } : null;
  },
  findPhoto,
  online: async () => {
    try {
      const state = await Network.getNetworkStateAsync();
      return state.isConnected !== false && state.isInternetReachable !== false;
    } catch {
      return true;
    }
  },
  uploadPhoto: (uri) => uploadService.uploadPhoto(uri),
  send: async (entry) => {
    const { companyId, personId, eventLogId, eventDate, geoLocation, device } = entry;
    // Renewing the sign-in can take long, and must not look like a wrong clock: it is done before reading it.
    await getAccessToken().catch(() => null);
    // What the phone says the time is now: the server can tell a wrong clock from a late punch.
    const sentAt = new Date().toISOString();
    return entry.kind === 'tag'
      ? nfcPunchService.punch(companyId, { tagKey: entry.tagKey!, personId, eventLogId, eventDate, sentAt, geoLocation, device, answers: entry.answers })
      : phonePunchService.punch(companyId, { eventLogId, personId, eventType: entry.eventType, eventDate, locationId: entry.locationId, geoLocation, photoUrl: entry.photoUrl, answers: entry.answers, sentAt, device });
  },
  sendAnswers: (shiftEventId, answers) => kioskService.submitKioskAnswers(answers.map((a) => ({ shiftEventId, ...a }))),
  onSent: async (entry, result: SentResult) => {
    if (!result.repeated) await dbService.upsertShiftEvents([sentEvent(entry, result)]).catch(() => { /* the next reading keeps it */ });
    for (const listener of listeners) await listener(entry, result);
  },
  onRefused: async (entry) => {
    if (entry.eventType === 'clockin') await clearActiveClockInAt();
  },
  discardPhoto: async (ref) => {
    if (!isKept(ref)) return;
    const uri = await findPhoto(ref);
    if (uri) new File(uri).delete();
  },
  now: () => Date.now(),
  newId: () => Crypto.randomUUID(),
});

/** The camera writes to a folder the phone may empty, so a photo that has to wait is copied somewhere it stays. */
export function keepPhoto(uri: string): string {
  try {
    const kept = new File(Paths.document, `punch-${Crypto.randomUUID()}.jpg`);
    new File(uri).copy(kept);
    return photoName(kept.uri);
  } catch {
    return uri;
  }
}

if (Platform.OS !== 'web') {
  const remind = punchReminders(() => Date.now(), () => AppState.currentState === 'active');
  outbox.subscribe(() => remind(outbox.getSnapshot()));
}

const rememberClockIn = (eventType: string, at: string) =>
  eventType === 'clockin' ? saveActiveClockInAt(new Date(at).toISOString()) : clearActiveClockInAt();

/**
 * Writes the punch down, then tries to send it. "waiting" means it is safe on the phone and goes later;
 * a refusal known at once is told to the person and not kept.
 */
export async function punchNow(punch: NewPunch): Promise<{ entry: PunchEntry; outcome: PunchOutcome }> {
  const entry = await outbox.add(punch);
  const before = await getActiveClockInAt();
  await rememberClockIn(entry.eventType, entry.eventDate);

  let timer: ReturnType<typeof setTimeout> | undefined;
  const slow = new Promise<PunchOutcome>((resolve) => { timer = setTimeout(() => resolve({ status: 'waiting' }), ANSWER_WAIT_MS); });
  // It is written down already: whatever goes wrong while sending, it is waiting.
  const outcome = await Promise.race([
    outbox.sendNow(entry.eventLogId).catch((error): PunchOutcome => ({ status: 'waiting', error })),
    slow,
  ]);
  clearTimeout(timer);

  if (outcome.status === 'sent') await rememberClockIn(outcome.result.eventType, String(outcome.result.eventDate));
  if (outcome.status === 'refused') {
    // Kept while answers to it are still to reach the office.
    if (!outbox.getSnapshot().some((e) => e.eventLogId === entry.eventLogId && e.status === 'pending')) await outbox.dismiss(entry.eventLogId);
    await (before ? saveActiveClockInAt(before) : clearActiveClockInAt());
  }
  return { entry, outcome };
}
