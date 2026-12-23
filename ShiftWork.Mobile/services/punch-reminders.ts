import * as Notifications from 'expo-notifications';
import { translate } from '@/i18n';
import type { PunchEntry } from './punch-outbox.service';
import { logger } from '@/utils/logger';

const AFTER_MS = 3 * 3_600_000;

/**
 * A local notice for what nobody may be looking at: a punch still on the phone hours later, or one refused.
 * Returns a function to call with the list each time it changes.
 */
export function punchReminders(now: () => number, watching: () => boolean): (entries: PunchEntry[]) => void {
  const waiting = new Set<string>();
  const told = new Set<string>();

  const notify = (identifier: string, key: string, at: number | null) => {
    void (async () => {
      await Notifications.scheduleNotificationAsync({
        identifier,
        content: { title: await translate(`punch.${key}_title`), body: await translate(`punch.${key}_text`) },
        trigger: at === null ? null : { type: Notifications.SchedulableTriggerInputTypes.DATE, date: new Date(at) },
      });
    })().catch((error) => logger.warn('[Punches] no reminder:', error?.message));
  };

  return (entries) => {
    const pending = new Set(entries.filter((e) => e.status === 'pending').map((e) => e.eventLogId));
    for (const id of waiting) {
      if (pending.has(id)) continue;
      waiting.delete(id);
      void Notifications.cancelScheduledNotificationAsync(`punch-${id}`).catch(() => undefined);
    }
    for (const entry of entries) {
      if (entry.status === 'pending' && !waiting.has(entry.eventLogId)) {
        waiting.add(entry.eventLogId);
        const at = Date.parse(entry.eventDate) + AFTER_MS;
        // Past that time it was scheduled before the app was closed.
        if (at > now()) notify(`punch-${entry.eventLogId}`, 'reminder', at);
      }
      if (entry.status === 'failed' && !told.has(entry.eventLogId)) {
        told.add(entry.eventLogId);
        if (!watching()) notify(`punch-refused-${entry.eventLogId}`, 'refused', null);
      }
    }
  };
}
