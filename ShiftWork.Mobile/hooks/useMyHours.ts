import { useQuery } from '@tanstack/react-query';
import { readMyHours } from '@/services/my-hours.service';
import { useAuthStore } from '@/store/authStore';
import { localDay } from '@/utils/date.utils';

export const myHoursKey = ['my-hours'] as const;

/** The signed-in person's hours as the server counts them: after breaks, the same numbers payroll gets. */
export function useMyHours() {
  const { companyId, personId } = useAuthStore();
  const query = useQuery({
    queryKey: [...myHoursKey, companyId, personId], enabled: !!companyId && !!personId, staleTime: 30_000, retry: false,
    queryFn: () => readMyHours(companyId, personId!),
  });
  const hours = query.data?.hours;
  // Hours kept from an earlier week are not this week's.
  const week = hours && hours.week.end >= localDay() ? hours.week : undefined;
  const savedAt = query.data?.savedAt ?? null;
  const lastKnownKey = query.data?.serverFailed ? 'my_hours.last_known_server' : 'my_hours.last_known';
  return { ...query, hours, week, savedAt, lastKnownKey };
}
