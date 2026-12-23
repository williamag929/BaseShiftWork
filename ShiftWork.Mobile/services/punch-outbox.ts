import AsyncStorage from '@react-native-async-storage/async-storage';
import * as Crypto from 'expo-crypto';
import { File, Paths } from 'expo-file-system';
import { dbService } from './db';
import { kioskService } from './kiosk.service';
import { nfcPunchService } from './nfc-punch.service';
import { phonePunchService } from './phone-punch.service';
import { PunchOutbox, type NewPunch, type PunchEntry, type PunchOutcome, type SentPunch } from './punch-outbox.service';
import { hasSession } from './session';
import { uploadService } from './upload.service';
import { clearActiveClockInAt, getActiveClockInAt, saveActiveClockInAt } from '@/utils';
import { getCompanyId, getUserData } from '@/utils/storage.utils';
import type { ShiftEventDto } from '@/types/api';

const KEY = 'punch_outbox_v1';
/** Somebody is looking at the screen: after this long they are told it is saved and will be sent. */
const ANSWER_WAIT_MS = 8_000;

export type SentResult = SentPunch & { locationId?: number; geofenceStatus?: ShiftEventDto['geofenceStatus']; repeated?: boolean };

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

export const outbox = new PunchOutbox({
  load: async () => {
    const text = await AsyncStorage.getItem(KEY);
    if (!text) return [];
    try {
      return JSON.parse(text) as PunchEntry[];
    } catch {
      // Kept aside: an unreadable list must not stop anybody from clocking in.
      await AsyncStorage.setItem(`${KEY}_unreadable`, text);
      return [];
    }
  },
  save: (entries) => AsyncStorage.setItem(KEY, JSON.stringify(entries)),
  // Read from the phone's storage: in the background no screen has restored the session.
  who: async () => {
    const [signedIn, user, companyId] = await Promise.all([hasSession(), getUserData(), getCompanyId()]);
    return signedIn && user?.personId && companyId ? { companyId, personId: Number(user.personId) } : null;
  },
  uploadPhoto: (uri) => uploadService.uploadPhoto(uri),
  send: (entry) => {
    const { companyId, personId, eventLogId, eventDate, geoLocation, device } = entry;
    return entry.kind === 'tag'
      ? nfcPunchService.punch(companyId, { tagKey: entry.tagKey!, personId, eventLogId, eventDate, geoLocation, device })
      : phonePunchService.punch(companyId, { eventLogId, personId, eventType: entry.eventType, eventDate, locationId: entry.locationId, geoLocation, photoUrl: entry.photoUrl, device });
  },
  sendAnswers: (shiftEventId, answers) => kioskService.submitKioskAnswers(answers.map((a) => ({ shiftEventId, ...a }))),
  onSent: async (entry, result: SentResult) => {
    if (!result.repeated) await dbService.upsertShiftEvents([sentEvent(entry, result)]).catch(() => { /* the next reading keeps it */ });
    for (const listener of listeners) await listener(entry, result);
  },
  onRefused: async (entry) => {
    if (entry.eventType === 'clockin') await clearActiveClockInAt();
  },
  discardPhoto: async (uri) => {
    if (Paths.document && uri.startsWith(Paths.document.uri)) new File(uri).delete();
  },
  now: () => Date.now(),
  newId: () => Crypto.randomUUID(),
});

/** The camera writes to a folder the phone may empty, so a photo that has to wait is copied somewhere it stays. */
export function keepPhoto(uri: string): string {
  try {
    const kept = new File(Paths.document, `punch-${Crypto.randomUUID()}.jpg`);
    new File(uri).copy(kept);
    return kept.uri;
  } catch {
    return uri;
  }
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
    await outbox.dismiss(entry.eventLogId);
    await (before ? saveActiveClockInAt(before) : clearActiveClockInAt());
  }
  return { entry, outcome };
}
