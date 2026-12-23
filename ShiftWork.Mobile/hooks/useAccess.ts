import { useEffect, useState } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useQuery } from '@tanstack/react-query';
import { apiClient } from '@/services/api-client';
import { useAuthStore } from '@/store/authStore';

// Closed to a role limited to some sites, whatever else it holds.
const NEEDS_EVERY_SITE = ['people.create', 'people.update', 'locations.create'];

export function useMySites(enabled: boolean) {
  const { companyId, personId } = useAuthStore();
  return useQuery({
    queryKey: ['my-sites', companyId, personId],
    enabled: !!companyId && enabled,
    queryFn: () => apiClient.get<{ limited: boolean; siteIds: number[]; askNames: string[] }>(`/api/companies/${companyId}/users/me/sites`),
  }).data;
}

/**
 * What this person may do in this company. The server decides every time; this only chooses what to show, so the last
 * answer is kept for a start without signal.
 */
export function useAccess() {
  const { companyId, personId } = useAuthStore();
  const key = `@access:${companyId}:${personId}`;
  const [kept, setKept] = useState<{ key: string; permissions: string[] } | null>(null);
  useEffect(() => {
    let left = false;
    AsyncStorage.getItem(key).then((text) => { if (!left && text) setKept({ key, permissions: JSON.parse(text) }); }).catch(() => {});
    return () => { left = true; };
  }, [key]);
  const { data } = useQuery({
    queryKey: ['access', companyId, personId],
    enabled: !!companyId && !!personId,
    staleTime: 60_000,
    queryFn: async () => {
      const { permissions } = await apiClient.get<{ permissions: string[] }>(`/api/companies/${companyId}/users/me/claims`).catch((e) => {
        // An employee without a web user has no permissions to read.
        if (e?.statusCode === 404) return { permissions: [] as string[] };
        throw e;
      });
      AsyncStorage.setItem(key, JSON.stringify(permissions)).catch(() => {});
      return permissions;
    },
  });
  const permissions = data ?? (kept?.key === key ? kept.permissions : []);
  const limited = !!useMySites(permissions.some((p) => NEEDS_EVERY_SITE.includes(p)))?.limited;
  const can = (permission: string) => permissions.includes(permission) && !(limited && NEEDS_EVERY_SITE.includes(permission));
  return { can, manages: can('timeoff-requests.approve') || can('shift-summary-approvals.update') || can('schedules.update') };
}
