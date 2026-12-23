import { useMemo, useSyncExternalStore } from 'react';
import { outbox } from '@/services/punch-outbox';
import type { PunchEntry } from '@/services/punch-outbox.service';

/** This person's punches that are still on the phone: waiting to be sent, or refused by the server. */
export function useWaitingPunches(companyId?: string | null, personId?: number | null): PunchEntry[] {
  const all = useSyncExternalStore(outbox.subscribe, outbox.getSnapshot);
  return useMemo(
    () => all.filter((p) => p.companyId === companyId && p.personId === personId && !p.sentAs),
    [all, companyId, personId],
  );
}
