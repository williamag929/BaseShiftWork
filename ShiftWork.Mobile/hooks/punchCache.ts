import type { QueryClient } from '@tanstack/react-query';
import { shiftEventsKey } from '@/hooks/queries';
import { dbService } from '@/services/db';
import type { ShiftEventDto } from '@/types/api';

/** Shows a punch at once, and keeps it on the phone: reopened without signal, the app must not go back to the one before. */
export async function rememberPunch(client: QueryClient, companyId: string, personId: number, event: ShiftEventDto) {
  client.setQueryData<ShiftEventDto[]>(shiftEventsKey(companyId, personId), (prev) => [event, ...(prev ?? [])]);
  await dbService.upsertShiftEvents([{ ...event, companyId, personId }]).catch(() => { /* the next reading keeps it */ });
}
