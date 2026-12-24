import { useQuery } from '@tanstack/react-query';
import { locationService } from '@/services/location.service';
import { peopleService, type PersonRow } from '@/services/people.service';
import { useAuthStore } from '@/store/authStore';

/** The server answers 404 for an empty list. */
const orNone = <T,>(list: Promise<T[]>) => list.catch((e) => { if (e?.statusCode === 404) return [] as T[]; throw e; });

export const peopleKey = (companyId: string) => ['people', companyId] as const;
export const sitesKey = (companyId: string) => ['sites', companyId] as const;

export function usePeople() {
  const companyId = useAuthStore((s) => s.companyId)!;
  return useQuery({ queryKey: peopleKey(companyId), enabled: !!companyId, queryFn: () => orNone<PersonRow>(peopleService.getPeople(companyId) as Promise<any>) });
}

export function useRoles(enabled: boolean) {
  const companyId = useAuthStore((s) => s.companyId)!;
  return useQuery({ queryKey: ['roles', companyId], enabled: enabled && !!companyId, queryFn: () => orNone(peopleService.getRoles(companyId)) });
}

export function useSites() {
  const companyId = useAuthStore((s) => s.companyId)!;
  return useQuery({ queryKey: sitesKey(companyId), enabled: !!companyId, queryFn: () => orNone(locationService.getLocations(companyId)) });
}
