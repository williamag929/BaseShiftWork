import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import * as Haptics from 'expo-haptics';
import { useRouter } from 'expo-router';
import { accountService } from '@/services/account.service';
import type { SessionTokens } from '@/services/session';
import { useAuthStore } from '@/store/authStore';
import { useTranslation } from '@/i18n';
import { accountError } from '@/utils/accountError';
import { loginSchema, LoginFormData } from '@/utils/schemas/auth';

/** Where to go after signing in: straight in with one company, the picker otherwise. */
export function useEnter() {
  const router = useRouter();
  return async (tokens: SessionTokens) => {
    const { enter, selectCompany } = useAuthStore.getState();
    const companies = await enter(tokens);
    if (companies.length === 1 && companies[0].personId) {
      await selectCompany(companies[0]);
      router.replace('/(tabs)/dashboard' as any);
    } else {
      router.replace('/(auth)/company-select' as any);
    }
  };
}

export function useLogin() {
  const router = useRouter();
  const { t } = useTranslation();
  const enter = useEnter();
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const form = useForm<LoginFormData>({ resolver: zodResolver(loginSchema) });

  const handleLogin = async (data: LoginFormData) => {
    setLoading(true);
    setError(null);
    try {
      const answer = await accountService.signIn(data.email.trim(), data.password);
      if ('secondStep' in answer) {
        router.push({ pathname: '/(auth)/code', params: { ticket: answer.ticket } } as any);
        return;
      }
      await enter(answer);
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
    } catch (e) {
      setError(accountError(t, e));
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    } finally {
      setLoading(false);
    }
  };

  return { form, loading, error, handleLogin };
}
