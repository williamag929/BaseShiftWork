import { useState } from 'react';
import { ActivityIndicator, Platform, Pressable, StyleSheet, View } from 'react-native';
import { useLocalSearchParams } from 'expo-router';
import DateTimePicker from '@react-native-community/datetimepicker';
import { Draft, Fact, H2, Input, Page, Panel, Quiet, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useDayCorrection } from '@/hooks/useDayCorrection';
import { useTranslation } from '@/i18n';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { complete, endsNextDay, type DayShift, type TimesheetDay } from '@/utils/correction';
import { formatDay, formatScheduleTime } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

type Correction = ReturnType<typeof useDayCorrection>;

export default function CorrectDayScreen() {
  const { t } = useTranslation();
  const params = useLocalSearchParams<{ personId: string; day: string }>();
  const day = String(params.day ?? '');
  const c = useDayCorrection(Number(params.personId), day);
  return (
    <Page back="/(tabs)/dashboard">
      <Title title={c.day?.personName ?? t('correct.title')} text={day ? formatDay(requestDay(`${day}T00:00:00Z`)) : null} />
      {!c.allowed && <Quiet>{t('correct.not_allowed')}</Quiet>}
      {c.loading && <ActivityIndicator color={colors.primary} />}
      {c.failed && <Button variant="secondary" label={t('correct.try_again')} onPress={() => c.refetch()} />}
      {/* A new version of the day starts the form again. */}
      {!!c.day && <Form key={`${c.day.personId}|${c.day.day}|${c.day.version}`} c={c} found={c.day} />}
      {!!c.problem && <Text style={s.problem} accessibilityRole="alert">{c.problem}</Text>}
    </Page>
  );
}

function Form({ c, found }: { c: Correction; found: TimesheetDay }) {
  const { t } = useTranslation();
  const mode = useModeStore((m) => m.mode);
  const [changing, setChanging] = useState(false);
  const proposed = mode === 'assistant' ? c.proposed ?? null : null;
  const usual = () => {
    const [first] = found.shifts;
    if (!proposed || !first) return '';
    return t(first.issue === 'auto-clock-out' ? 'correct.why_auto' : first.start ? 'correct.why_out' : 'correct.why_in');
  };
  const [shifts, setShifts] = useState<DayShift[]>(() => proposed ?? found.shifts);
  const [reason, setReason] = useState(usual);
  const time = (hm: string) => formatScheduleTime(`${found.day}T${hm}:00Z`);
  const set = (index: number, change: Partial<DayShift>) => setShifts((all) => all.map((x, i) => (i === index ? { ...x, ...change } : x)));

  const notes = found.shifts.flatMap((shift) => shift.notes ?? []).flatMap((n) => {
    const punch = t(n.punch === 'clockin' ? 'correct.clock_in' : 'correct.clock_out');
    return [
      ...(n.clockCorrectedMinutes ? [t('correct.moved', { punch, count: Math.abs(n.clockCorrectedMinutes) })] : []),
      ...(n.arrivedLateHours ? [t('correct.late', { punch, count: n.arrivedLateHours })] : []),
    ];
  });

  if (proposed && !changing) {
    const facts = proposed.flatMap((p, i) => {
      const was = found.shifts[i];
      return [
        ...(p.start !== was.start ? [t('correct.proposed_in', { time: time(p.start!) })] : []),
        ...(p.end !== was.end ? [t('correct.proposed_out', { time: time(p.end!) })] : []),
      ];
    });
    return (
      <Draft>
        {facts.map((f) => <Fact key={f}>{f}</Fact>)}
        {notes.map((n) => <Fact key={n} bad>{n}</Fact>)}
        <Quiet>{t('correct.reason_kept', { reason })}</Quiet>
        {c.canApprove
          ? <Button label={t('correct.save_approve')} onPress={() => c.save(shifts, reason, true)} loading={c.busy} />
          : <Button label={t('correct.save')} onPress={() => c.save(shifts, reason, false)} loading={c.busy} />}
        <Button variant="ghost" label={t('correct.change')} onPress={() => setChanging(true)} disabled={c.busy} />
      </Draft>
    );
  }

  return (
    <>
      {mode === 'assistant' && !proposed && <Quiet>{t('correct.no_proposal')}</Quiet>}
      {notes.map((n) => <Fact key={n} bad>{n}</Fact>)}
      {shifts.map((shift, index) => (
        <Panel key={`${shift.clockInId}|${shift.clockOutId}|${index}`}>
          <H2>{t('correct.shift', { count: index + 1 })}</H2>
          <View style={s.chips} accessibilityLabel={t('correct.site')}>
            {c.sites.map((site) => (
              <Choice key={site.locationId} label={site.name} on={shift.locationId === site.locationId} onPress={() => set(index, { locationId: site.locationId })} />
            ))}
          </View>
          <Time label={t('correct.clock_in')} value={shift.start} text={shift.start ? time(shift.start) : null} onChange={(start) => set(index, { start })} />
          <Time label={t('correct.clock_out')} value={shift.end} text={shift.end ? time(shift.end) : null} onChange={(end) => set(index, { end })} />
          {endsNextDay(shift) && <Quiet>{t('correct.next_day')}</Quiet>}
          {shift.issue === 'auto-clock-out' && <Quiet>{t('correct.auto_out')}</Quiet>}
          <Input
            label={t('correct.break')} keyboardType="number-pad" placeholder={t('correct.break_auto')}
            value={shift.breakMinutes === null ? '' : String(shift.breakMinutes)}
            onChangeText={(text) => set(index, { breakMinutes: /\d/.test(text) ? Number(text.replace(/\D/g, '')) : null })}
          />
          <Button variant="ghost" label={t('correct.remove')} onPress={() => setShifts((all) => all.filter((_, i) => i !== index))} />
        </Panel>
      ))}
      <Button
        variant="secondary" label={t('correct.add')}
        onPress={() => setShifts((all) => [...all, { clockInId: null, clockOutId: null, locationId: all[0]?.locationId ?? (c.sites.length === 1 ? c.sites[0].locationId : null), start: null, end: null, breakMinutes: null }])}
      />
      <Input label={t('correct.reason')} placeholder={t('correct.reason_example')} value={reason} onChangeText={setReason} maxLength={500} />
      {c.canApprove && <Button label={t('correct.save_approve')} onPress={() => c.save(shifts, reason, true)} loading={c.busy} disabled={!complete(shifts) && shifts.length > 0} />}
      <Button variant={c.canApprove ? 'secondary' : 'primary'} label={t('correct.save')} onPress={() => c.save(shifts, reason, false)} disabled={c.busy} />
      {found.corrections.length > 0 && (
        <>
          <H2>{t('correct.history')}</H2>
          {found.corrections.map((x) => <Quiet key={x.at}>{`${x.by}, ${formatDay(new Date(x.at))}: ${x.reason}\n${x.before || '–'} → ${x.after || '–'}`}</Quiet>)}
        </>
      )}
    </>
  );
}

function Choice({ label, on, onPress }: { label: string; on: boolean; onPress: () => void }) {
  return (
    <Pressable style={[s.chip, on && s.chipOn]} onPress={onPress} accessibilityRole="radio" accessibilityState={{ checked: on }}>
      <Text style={[s.chipText, on && s.chipTextOn]}>{label}</Text>
    </Pressable>
  );
}

function Time({ label, value, text, onChange }: { label: string; value: string | null; text: string | null; onChange: (hm: string) => void }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [hours, minutes] = (value ?? '12:00').split(':').map(Number);
  const at = new Date();
  at.setHours(hours, minutes, 0, 0);
  const two = (n: number) => String(n).padStart(2, '0');
  return (
    <>
      <Pressable style={s.time} onPress={() => setOpen((is) => !is)} accessibilityRole="button">
        <Text style={s.timeText}>{`${label}: ${text ?? t('correct.no_punch')}`}</Text>
      </Pressable>
      {open && (
        <DateTimePicker
          value={at} mode="time"
          onChange={(event: { type?: string }, date?: Date) => {
            setOpen(Platform.OS === 'ios');
            if (date && event.type !== 'dismissed') onChange(`${two(date.getHours())}:${two(date.getMinutes())}`);
          }}
        />
      )}
    </>
  );
}

const s = StyleSheet.create({
  problem: { fontSize: 15, lineHeight: 21, color: colors.danger },
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { minHeight: 48, justifyContent: 'center', paddingHorizontal: 14, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  chipOn: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { fontSize: 15, fontWeight: '500', color: colors.text },
  chipTextOn: { color: colors.onPrimary },
  time: { minHeight: 48, justifyContent: 'center', paddingHorizontal: 12, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  timeText: { fontSize: 16, color: colors.text },
});
