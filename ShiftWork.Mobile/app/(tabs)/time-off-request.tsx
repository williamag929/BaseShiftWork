import { useRef, useState } from 'react';
import { numberText } from '@/utils/numbers';
import { Alert, Pressable, StyleSheet, View } from 'react-native';
import { useQueryClient } from '@tanstack/react-query';
import { Controller } from 'react-hook-form';
import DateTimePicker from '@react-native-community/datetimepicker';
import { H2, Input, Page, Pair, Panel, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useTimeOffRequests } from '@/hooks/queries';
import { useTimeOffForm } from '@/hooks/useTimeOffForm';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatDay } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';
import { labelOf } from '@/utils/labels';
import { timeOffTypes } from '@/utils/schemas/timeoff';


export default function TimeOffRequestScreen() {
  const { t } = useTranslation();
  const { companyId, personId } = useAuthStore();
  const f = useTimeOffForm();
  const { control, handleSubmit, watch, formState: { errors } } = f.form;
  const { data: mine = [] } = useTimeOffRequests(companyId, personId);
  const [type, start, end] = [watch('type'), watch('startDate'), watch('endDate')];
  const toast = useToast();
  const client = useQueryClient();
  const [cancelling, setCancelling] = useState(false);
  const inFlight = useRef(false);
  const cancel = (id: number, days: string) => Alert.alert(t('time_off.cancel_title'), days, [
    { text: t('time_off.keep'), style: 'cancel' },
    {
      text: t('time_off.cancel'),
      style: 'destructive',
      onPress: async () => {
        if (inFlight.current) return;
        inFlight.current = true;
        setCancelling(true);
        try {
          await timeOffRequestService.cancelTimeOffRequest(companyId!, personId!, id);
          toast.success(t('time_off.cancelled'));
        } catch (error) {
          toast.error(apiError(t, error, 'time_off.cancel_failed'));
        } finally {
          await client.invalidateQueries({ queryKey: ['timeOffRequests'] });
          inFlight.current = false;
          setCancelling(false);
        }
      },
    },
  ]);
  const usesBalance = type === 'PTO' || type === 'Vacation';
  const day = (label: string, value: Date, open: () => void) => (
    <View style={s.half}>
      <Text style={s.label}>{label}</Text>
      <Pressable style={s.date} onPress={open} accessibilityRole="button" accessibilityLabel={`${label}, ${formatDay(value)}`}><Text style={s.dateText}>{formatDay(value)}</Text></Pressable>
    </View>
  );
  return (
    <Page back="/(tabs)/dashboard">
      <Title title={t('time_off.title')} text={f.ptoBalance === null ? null : t('hand.balance', { hours: numberText(f.ptoBalance) })} />
      <View style={{ gap: 6 }}>
        <Text style={s.label}>{t('time_off.type_label')}</Text>
        <Controller control={control} name="type" render={({ field: { value, onChange } }) => (
          <View style={s.types}>
            {timeOffTypes.map((x) => (
              <Pressable key={x} style={[s.type, value === x && s.typeOn]} onPress={() => onChange(x)} accessibilityRole="radio" accessibilityState={{ checked: value === x }}>
                <Text style={[s.typeText, value === x && s.typeTextOn]}>{labelOf(t, 'time_off_type', x)}</Text>
              </Pressable>
            ))}
          </View>
        )} />
      </View>
      <View style={s.pair}>
        {day(t('time_off.start_date'), start, () => f.setShowStartPicker(true))}
        {day(t('time_off.end_date'), end, () => f.setShowEndPicker(true))}
      </View>
      {f.showStartPicker && <DateTimePicker value={start} mode="date" onChange={f.onStartDateChange} minimumDate={new Date()} />}
      {f.showEndPicker && <DateTimePicker value={end} mode="date" onChange={f.onEndDateChange} minimumDate={start} />}
      {!!errors.endDate && <Text style={s.error} accessibilityRole="alert">{t(errors.endDate.message ?? '')}</Text>}
      <Controller control={control} name="reason" render={({ field: { value, onChange } }) => (
        <Input label={t('time_off.reason_label')} placeholder={t('time_off.reason_placeholder')} value={value} onChangeText={onChange} multiline />
      )} />
      <Panel>
        <Pair name={t('time_off.would_use')} value={t('time_off.balance_hours', { value: numberText(f.estimatedHours) })} />
        {usesBalance && f.ptoBalance !== null && <Pair name={t('time_off.would_keep')} value={t('time_off.balance_hours', { value: numberText(f.ptoBalance - f.estimatedHours) })} />}
      </Panel>
      <Button label={t('ask.send')} onPress={handleSubmit(f.onSubmit)} loading={f.submitting} />
      {mine.length > 0 && (
        <>
          <H2>{t('time_off.yours')}</H2>
          <Rows>
            {mine.map((r) => {
              const [from, to] = [formatDay(requestDay(r.startDate)), formatDay(requestDay(r.endDate))];
              const days = from === to ? from : t('decide.days', { from, to });
              return (
                <View key={r.timeOffRequestId} style={s.request}>
                  <Row title={days} text={`${labelOf(t, 'time_off_type', r.type)}, ${labelOf(t, 'status', r.status).toLowerCase()}`} />
                  {r.status === 'Pending' && <Button variant="ghost" label={t('time_off.cancel')} onPress={() => cancel(r.timeOffRequestId, days)} disabled={cancelling} />}
                </View>
              );
            })}
          </Rows>
        </>
      )}
    </Page>
  );
}

const s = StyleSheet.create({
  request: { backgroundColor: colors.surface },
  label: { fontSize: 16, fontWeight: '500', color: colors.text },
  types: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  type: { minHeight: 48, justifyContent: 'center', paddingHorizontal: 14, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  typeOn: { backgroundColor: colors.primary, borderColor: colors.primary },
  typeText: { fontSize: 15, fontWeight: '500', color: colors.text },
  typeTextOn: { color: colors.onPrimary },
  pair: { flexDirection: 'row', gap: 10 },
  half: { flex: 1, gap: 6 },
  date: { minHeight: 48, justifyContent: 'center', paddingHorizontal: 12, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  dateText: { fontSize: 16, color: colors.text },
  error: { fontSize: 14, color: colors.danger },
});
