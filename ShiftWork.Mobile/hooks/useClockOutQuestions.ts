import { useCallback } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { kioskService } from '@/services/kiosk.service';
import { answerable } from '@/utils/clockOutQuestions';
import type { KioskQuestionDto } from '@/types/api';

/** Nobody stays on the clock because a question is slow to come. */
const WAIT_MS = 3_000;
const keyOf = (companyId: string) => `@clockout_questions:${companyId}`;

async function seenLast(companyId: string): Promise<KioskQuestionDto[] | null> {
  try {
    const text = await AsyncStorage.getItem(keyOf(companyId));
    return text ? (JSON.parse(text) as KioskQuestionDto[]) : null;
  } catch {
    return null;
  }
}

/** The questions for the way out: the server's, or without it the ones this phone saw last. */
async function load(companyId: string): Promise<KioskQuestionDto[]> {
  try {
    const questions = (await kioskService.getKioskQuestions(companyId)).filter((q) => q.isActive && answerable(q));
    AsyncStorage.setItem(keyOf(companyId), JSON.stringify(questions)).catch(() => {});
    return questions;
  } catch (error) {
    const kept = await seenLast(companyId);
    if (kept) return kept;
    throw error;
  }
}

export function useClockOutQuestions(companyId?: string | null) {
  const client = useQueryClient();
  const queryKey = ['clockOutQuestions', companyId];
  useQuery({ queryKey, queryFn: () => load(companyId!), enabled: !!companyId, staleTime: 10 * 60_000, networkMode: 'always' });

  /** What to ask right now: the server's if they come in time, or else what this phone saw last. */
  const ready = useCallback(async (): Promise<KioskQuestionDto[]> => {
    if (!companyId) return [];
    const have = client.getQueryData<KioskQuestionDto[]>(['clockOutQuestions', companyId]);
    if (have) return have;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const late = new Promise<null>((resolve) => { timer = setTimeout(() => resolve(null), WAIT_MS); });
    const fresh = client.fetchQuery({ queryKey: ['clockOutQuestions', companyId], queryFn: () => load(companyId), networkMode: 'always', retry: false });
    const asked = await Promise.race([fresh.catch(() => null), late]);
    clearTimeout(timer);
    return asked ?? await seenLast(companyId) ?? [];
  }, [companyId, client]);

  return { ready };
}
