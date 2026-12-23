import { useCallback } from 'react';
import AsyncStorage from '@react-native-async-storage/async-storage';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { kioskService } from '@/services/kiosk.service';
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
    const questions = (await kioskService.getKioskQuestions(companyId)).filter((q) => q.isActive);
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

  /** What to ask right now. Nothing to ask when they can't be had in time. */
  const ready = useCallback(async (): Promise<KioskQuestionDto[]> => {
    if (!companyId) return [];
    const have = client.getQueryData<KioskQuestionDto[]>(['clockOutQuestions', companyId]) ?? await seenLast(companyId);
    if (have) return have;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const late = new Promise<KioskQuestionDto[]>((resolve) => { timer = setTimeout(() => resolve([]), WAIT_MS); });
    const asked = await Promise.race([load(companyId).catch(() => [] as KioskQuestionDto[]), late]);
    clearTimeout(timer);
    return asked;
  }, [companyId, client]);

  return { ready };
}
