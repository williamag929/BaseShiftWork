import AsyncStorage from '@react-native-async-storage/async-storage';
import { useQuery } from '@tanstack/react-query';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';
import { toLeave, type Leave } from '@/utils/timeOff';

const none: Leave[] = [];

/** The person's approved time off. A copy stays on the phone, without the reasons, for when there is no signal. */
export function useMyLeave(): Leave[] {
  const { companyId, personId } = useAuthStore();
  const { data } = useQuery({
    queryKey: ['timeOffRequests', companyId, personId, 'leave'],
    enabled: !!companyId && !!personId,
    staleTime: 60_000,
    networkMode: 'always',
    queryFn: async (): Promise<Leave[]> => {
      const key = `leave:${companyId}:${personId}`;
      try {
        const found = (await timeOffRequestService.getTimeOffRequests(companyId!, personId!, 'Approved')).filter((r) => r.status === 'Approved').map(toLeave);
        await AsyncStorage.setItem(key, JSON.stringify(found));
        return found;
      } catch (error) {
        const kept = await AsyncStorage.getItem(key);
        if (kept) return JSON.parse(kept);
        throw error;
      }
    },
  });
  return data ?? none;
}
