import { useEffect } from 'react';
import { AppState } from 'react-native';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { bulletinService } from '@/services/bulletin.service';
import { notificationService } from '@/services/notification.service';
import { peopleService } from '@/services/people.service';
import { safetyService } from '@/services/safety.service';
import { shiftOfferService } from '@/services/shift-offer.service';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';

// "data" stays undefined when the server doesn't answer, so no screen says "all done" about something it couldn't read.
const useCompanyQuery = <T,>(name: string, queryFn: (companyId: string) => Promise<T>) => {
  const { companyId, personId } = useAuthStore();
  return useQuery({ queryKey: [name, companyId, personId], enabled: !!companyId && !!personId, staleTime: 30_000, retry: 1, queryFn: () => queryFn(companyId) });
};

export const useUnreadBulletins = () => useCompanyQuery('bulletins-unread', (c) => bulletinService.getUnread(c));
export const useBulletins = () => useCompanyQuery('bulletins', async (c) => (await bulletinService.getBulletins(c)).filter((b) => b.status === 'Published'));
export const usePendingSafety = () => useCompanyQuery('safety-pending', (c) => safetyService.getPending(c));
export const useShiftOffers = () => useCompanyQuery('shift-offers', (c) => shiftOfferService.mine(c));
export const useSafety = () => useCompanyQuery('safety', (c) => safetyService.getContents(c));
export const usePtoBalance = () => {
  const personId = useAuthStore((s) => s.personId);
  return useCompanyQuery('pto-balance', async (c) => (await timeOffRequestService.getPtoBalance(c, personId!)).balance);
};
/** Names by person number. Undefined for somebody who may not read the list. */
export const usePeopleNames = () => useCompanyQuery('people-names', async (c) =>
  Object.fromEntries((await peopleService.getPeople(c)).map((p) => [p.personId, p.name])) as Record<number, string>);

/** Reads again when the app comes back or a notification arrives, so nobody decides on yesterday's list. */
export function useKeepFresh() {
  const client = useQueryClient();
  useEffect(() => {
    const again = () => { client.invalidateQueries(); };
    let before = AppState.currentState;
    const app = AppState.addEventListener('change', (now) => { if (before !== 'active' && now === 'active') again(); before = now; });
    const arrived = notificationService.addNotificationReceivedListener(again);
    return () => { app.remove(); arrived.remove(); };
  }, [client]);
}
