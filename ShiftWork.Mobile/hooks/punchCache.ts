import type { QueryClient } from '@tanstack/react-query';
import { shiftEventsKey } from '@/hooks/queries';
import { dbService } from '@/services/db';
import type { ShiftEventDto } from '@/types/api';

/** Newest first: a punch that was kept can be older than one already listed. */
export const newestFirst = (events: ShiftEventDto[]) =>
  [...events].sort((a, b) => new Date(b.eventDate).getTime() - new Date(a.eventDate).getTime());

/** Shows a punch at once, and keeps it on the phone: reopened without signal, the app must not go back to the one before. */
export async function rememberPunch(client: QueryClient, companyId: string, personId: number, event: ShiftEventDto) {
  client.setQueryData<ShiftEventDto[]>(shiftEventsKey(companyId, personId), (prev) =>
    newestFirst([event, ...(prev ?? []).filter((e) => e.eventLogId !== event.eventLogId)]));
  client.invalidateQueries({ queryKey: ['my-hours'] });
  await dbService.upsertShiftEvents([{ ...event, companyId, personId }]).catch(() => { /* the next reading keeps it */ });
}
