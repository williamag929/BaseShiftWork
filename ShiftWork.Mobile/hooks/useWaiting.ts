import { useCallback, useRef } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useFocusEffect } from 'expo-router';
import { useAccess } from '@/hooks/useAccess';
import { shiftOfferService } from '@/services/shift-offer.service';
import { useAuthStore } from '@/store/authStore';

/** Who said yes and waits for this person, soonest shift first. */
export function useWaiting() {
  const { companyId, personId } = useAuthStore();
  const { can } = useAccess();
  const confirms = can('schedules.update') || (can('replacement-requests.update') && can('replacement-requests.read'));
  const query = useQuery({
    queryKey: ['shift-offers-waiting', companyId, personId],
    enabled: !!companyId && confirms,
    staleTime: 0,
    // The notice may never arrive, so an open screen looks for itself.
    refetchInterval: 60_000,
    queryFn: () => shiftOfferService.waiting(companyId),
  });
  const first = useRef(true);
  const { refetch } = query;
  useFocusEffect(useCallback(() => {
    if (first.current) first.current = false;
    else if (confirms) refetch();
  }, [confirms, refetch]));
  return { ...query, confirms };
}
