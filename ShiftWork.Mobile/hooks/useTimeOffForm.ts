import { useState, useEffect } from 'react';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Platform } from 'react-native';
import * as Haptics from 'expo-haptics';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useAuthStore } from '@/store/authStore';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useQueryClient } from '@tanstack/react-query';
import { useToast } from '@/hooks/useToast';
import { apiError } from '@/utils/apiError';
import { logger } from '@/utils/logger';
import { formatDate, localDay } from '@/utils/date.utils';
import { useTranslation } from '@/i18n';
import { timeOffSchema, TimeOffFormData, type TimeOffType } from '@/utils/schemas/timeoff';

export interface UseTimeOffFormReturn {
  form: ReturnType<typeof useForm<TimeOffFormData>>;
  ptoBalance: number | null;
  estimatedHours: number;
  businessDays: number;
  showStartPicker: boolean;
  setShowStartPicker: (v: boolean) => void;
  showEndPicker: boolean;
  setShowEndPicker: (v: boolean) => void;
  submitting: boolean;
  onSubmit: (data: TimeOffFormData) => Promise<void>;
  onStartDateChange: (event: any, date?: Date) => void;
  onEndDateChange: (event: any, date?: Date) => void;
  formatDate: (date: Date) => string;
}

const today = () => readDay(localDay());
const readDay = (day: string) => { const [y, m, d] = day.split('-').map(Number); return new Date(y, m - 1, d); };

export function useTimeOffForm(): UseTimeOffFormReturn {
  const router = useRouter();
  const { companyId, personId } = useAuthStore();
  const toast = useToast();
  const client = useQueryClient();
  const { t } = useTranslation();

  const [ptoBalance, setPtoBalance] = useState<number | null>(null);
  const [showStartPicker, setShowStartPicker] = useState(false);
  const [showEndPicker, setShowEndPicker] = useState(false);
  const [submitting, setSubmitting] = useState(false);

  const form = useForm<TimeOffFormData>({
    resolver: zodResolver(timeOffSchema),
    defaultValues: { type: 'PTO', startDate: today(), endDate: today(), reason: '' },
  });

  // The assistant hands over what it prepared.
  const given = useLocalSearchParams<{ start?: string; end?: string; type?: TimeOffType }>();
  useEffect(() => {
    if (!given.start || !given.end) return;
    form.reset({ type: given.type ?? 'PTO', startDate: readDay(given.start), endDate: readDay(given.end), reason: '' });
  }, [given.start, given.end, given.type]); // eslint-disable-line react-hooks/exhaustive-deps

  const watchedStart = form.watch('startDate');
  const watchedEnd = form.watch('endDate');
  const estimatedHours = timeOffRequestService.calculateHoursRequested(watchedStart, watchedEnd);
  const businessDays = timeOffRequestService.calculateBusinessDays(watchedStart, watchedEnd);

  useEffect(() => {
    if (companyId && personId) {
      timeOffRequestService.getPtoBalance(companyId, personId)
        .then((b) => setPtoBalance(b.balance))
        .catch((err) => logger.error('[TimeOff] Error loading PTO balance:', err));
    }
  }, [companyId, personId]);

  const onSubmit = async (data: TimeOffFormData) => {
    if (!companyId || !personId) { toast.error(t('clock.please_login')); return; }
    setSubmitting(true);
    try {
      await timeOffRequestService.createTimeOffRequest(companyId, {
        personId,
        type: data.type,
        startDate: `${localDay(data.startDate)}T00:00:00Z`,
        endDate: `${localDay(data.endDate)}T00:00:00Z`,
        isPartialDay: false,
        reason: data.reason?.trim() || undefined,
      });
      client.invalidateQueries({ queryKey: ['timeOffRequests'] });
      // The screen stays alive behind the tabs: left filled in, the same request would go twice.
      form.reset({ type: 'PTO', startDate: today(), endDate: today(), reason: '' });
      toast.success(t('time_off.sent'));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
      router.navigate('/(tabs)/dashboard' as any);
    } catch (error: any) {
      logger.error('[TimeOff] Error submitting:', error);
      toast.error(apiError(t, error, 'time_off.send_failed'));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    } finally {
      setSubmitting(false);
    }
  };

  const onStartDateChange = (event: any, selectedDate?: Date) => {
    setShowStartPicker(Platform.OS === 'ios');
    if (selectedDate) {
      form.setValue('startDate', selectedDate);
      const end = form.getValues('endDate');
      if (selectedDate > end) form.setValue('endDate', selectedDate);
    }
  };

  const onEndDateChange = (event: any, selectedDate?: Date) => {
    setShowEndPicker(Platform.OS === 'ios');
    if (selectedDate) form.setValue('endDate', selectedDate);
  };

  return { form, ptoBalance, estimatedHours, businessDays, showStartPicker, setShowStartPicker, showEndPicker, setShowEndPicker, submitting, onSubmit, onStartDateChange, onEndDateChange, formatDate };
}
