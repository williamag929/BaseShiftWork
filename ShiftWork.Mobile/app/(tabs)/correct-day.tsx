import { decimalFrom } from '@/utils/numbers';
import { type MutableRefObject, useEffect, useRef, useState } from 'react';
import { ActivityIndicator, Platform, Pressable, StyleSheet, View } from 'react-native';
import { useLocalSearchParams, useRouter } from 'expo-router';
import DateTimePicker from '@react-native-community/datetimepicker';
import { Draft, Fact, H2, Input, Page, Panel, Quiet, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useDayCorrection } from '@/hooks/useDayCorrection';
import { useTranslation } from '@/i18n';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { complete, endsNextDay, spanOf, toRequest, type DayShift, type TimesheetDay, underRule } from '@/utils/correction';
import { formatDay, formatTime } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

type Correction = ReturnType<typeof useDayCorrection>;

export default function CorrectDayScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const params = useLocalSearchParams<{ personId: string; day: string; issue?: string }>();
  const day = String(params.day ?? '');
  const changed = params.issue === 'changed';
  const c = useDayCorrection(Number(params.personId), day, changed);
  const mode = useModeStore((m) => m.mode);
  const dirty = useRef(false);
  const [leaving, setLeaving] = useState(false);
  const [round, setRound] = useState(0);
  const toList = () => router.navigate({ pathname: '/(tabs)/approvals', params: { kind: 'hours' } } as any);
  const leave = () => {
    setLeaving(false);
    setRound((n) => n + 1);
    c.dropDoubt();
    toList();
  };
  return (
    <Page
      back="/(tabs)/approvals" onBack={() => (dirty.current ? setLeaving(true) : toList())}
      // Pinned, so the question is seen without scrolling; the buttons it stands for are gone meanwhile.
      foot={!!c.doubt && (
        <>
          <Text style={s.problem} accessibilityRole="alert" accessibilityLiveRegion="polite">{t(`correct.confirm_${c.doubt.code}`)}</Text>
          <Button variant="secondary" label={t('correct.confirm_no')} onPress={c.dropDoubt} disabled={c.busy} />
          <Button variant="ghost" label={t('correct.confirm_yes')} onPress={() => c.save(c.doubt!.shifts, c.doubt!.reason, c.doubt!.approve, true)} loading={c.busy} />
        </>
      )}
    >
      <Title title={c.day?.personName ?? t('correct.title')} text={day ? formatDay(requestDay(`${day}T00:00:00Z`)) : null} />
      {leaving && (
        <Panel>
          <H2>{t('correct.discard_title')}</H2>
          <Button variant="secondary" label={t('correct.discard_stay')} onPress={() => setLeaving(false)} />
          <Button variant="ghost" label={t('correct.discard_leave')} onPress={leave} />
        </Panel>
      )}
      {!c.allowed && <Quiet>{t('correct.not_allowed')}</Quiet>}
      {c.loading && (
        <>
          <Quiet>{t('correct.loading')}</Quiet>
          <ActivityIndicator color={colors.primary} />
        </>
      )}
      {c.failed && (
        <>
          <Text style={s.problem} accessibilityRole="alert">{t('correct.load_failed')}</Text>
          <Button variant="secondary" label={t('correct.try_again')} onPress={() => c.refetch()} />
        </>
      )}
      {/* A new version of the day, or the other way of working, starts the form again. */}
      {!!c.day && <Form key={`${c.day.personId}|${c.day.day}|${c.day.version}|${mode}|${round}`} c={c} found={c.day} changed={changed} dirty={dirty} />}
      {!!c.problem && <Text style={s.problem} accessibilityRole="alert" accessibilityLiveRegion="polite">{c.problem}</Text>}
    </Page>
  );
}

function Form({ c, found, changed, dirty }: { c: Correction; found: TimesheetDay; changed: boolean; dirty: MutableRefObject<boolean> }) {
  const { t } = useTranslation();
  const mode = useModeStore((m) => m.mode);
  const [changing, setChanging] = useState(false);
  // The question was about this version, read this way: another one starts without it.
  const { dropDoubt } = c;
  useEffect(() => dropDoubt, []); // eslint-disable-line react-hooks/exhaustive-deps
  const proposed = mode === 'assistant' ? c.proposed ?? null : null;
  const usual = () => {
    const [first] = found.shifts;
    if (!proposed || !first) return '';
    return t(first.issue === 'auto-clock-out' ? 'correct.why_auto' : first.start ? 'correct.why_out' : 'correct.why_in');
  };
  const [initial] = useState(() => ({ shifts: proposed ? underRule(found.shifts, proposed) : found.shifts, reason: usual() }));
  const [shifts, setShifts] = useState<DayShift[]>(initial.shifts);
  const [reason, setReason] = useState(initial.reason);
  const same = JSON.stringify(toRequest(shifts)) === JSON.stringify(toRequest(found.shifts));
  dirty.current = reason !== initial.reason || JSON.stringify(toRequest(shifts)) !== JSON.stringify(toRequest(initial.shifts));
  // What was asked about is no longer what is on the screen.
  const touched = <T,>(change: (value: T) => void) => (value: T) => { c.dropDoubt(); change(value); };
  // A wall time of the site, written the way the rest of the app writes a time in this language.
  const time = (hm: string) => formatTime(new Date(2000, 0, 1, Number(hm.slice(0, 2)), Number(hm.slice(3, 5))));
  const edit = touched(setShifts);
  const set = (index: number, change: Partial<DayShift>) => edit((all) => {
    const next = all.map((x, i) => (i === index ? { ...x, ...change } : x));
    return 'start' in change || 'end' in change ? underRule(found.shifts, next) : next;
  });

  // The server writes what it kept as 24 h text; here times read as everywhere else in the app.
  const asTimes = (text: string) => (text ? text.replace(/\b([01]\d|2[0-3]):[0-5]\d\b/g, time) : '–');

  const notes = found.shifts.flatMap((shift) => shift.notes ?? []).flatMap((n) => {
    const entry = n.punch === 'clockin';
    return [
      ...(n.clockCorrectedMinutes ? [t('correct.moved', { punch: t(entry ? 'correct.clock_in' : 'correct.clock_out'), count: Math.abs(n.clockCorrectedMinutes) })] : []),
      ...(n.arrivedLateHours ? [t(entry ? 'correct.received_in' : 'correct.received_out', { count: n.arrivedLateHours })] : []),
    ];
  });

  const siteName = (id: number | null) => c.sites.find((x) => x.locationId === id)?.name;
  const asItIs = changed && complete(found.shifts) && c.canApprove && mode === 'assistant';

  if ((proposed || asItIs) && !changing) {
    const card = proposed ? initial.shifts : found.shifts;
    const facts = (proposed ?? []).flatMap((p, i) => {
      const was = found.shifts[i];
      return [
        ...(p.start !== was.start ? [t('correct.proposed_in', { time: time(p.start!) })] : []),
        ...(p.end !== was.end ? [t('correct.proposed_out', { time: time(p.end!) })] : []),
      ];
    });
    const worked = (p: DayShift) => Math.max(0, (spanOf(p) ?? 0) - (p.breakMinutes ?? 0));
    const length = (minutes: number) => t('correct.hours_value', { h: Math.floor(minutes / 60), m: minutes % 60 });
    const total = card.reduce((sum, p) => sum + worked(p), 0);
    const said = (hm: string | null) => (hm ? time(hm) : t('correct.no_punch'));
    return (
      <Draft>
        {facts.map((f) => <Fact key={f}>{f}</Fact>)}
        {notes.map((n) => <Fact key={n} note>{n}</Fact>)}
        {!!c.own && <Fact note>{t(`correct.own_${c.own}`)}</Fact>}
        {card.map((p, i) => (
          <View key={`${p.clockInId}|${p.clockOutId}`} style={s.shift}>
            <H2>{[t('correct.shift', { count: i + 1 }), siteName(p.locationId)].filter(Boolean).join(', ')}</H2>
            <View style={s.line} importantForAccessibility="no-hide-descendants" accessibilityElementsHidden>
              <Text style={s.head} />
              <Text style={s.head}>{t('correct.recorded')}</Text>
              {!!proposed && <Text style={s.head}>{t('correct.proposed')}</Text>}
            </View>
            {([['correct.clock_in', 'start'], ['correct.clock_out', 'end']] as const).map(([name, end]) => (
              <View
                key={end} style={s.line} accessible
                accessibilityLabel={t(proposed ? 'correct.both' : 'correct.one', { punch: t(name), recorded: said(found.shifts[i][end]), proposed: said(p[end]) })}
              >
                <Text style={s.cell}>{t(name)}</Text>
                <Text style={s.cell}>{said(found.shifts[i][end])}</Text>
                {!!proposed && <Text style={[s.cell, p[end] !== found.shifts[i][end] && s.new]}>{said(p[end])}</Text>}
              </View>
            ))}
            <Quiet>{t(p.breakMinutes === null ? 'correct.hours_rule' : 'correct.hours_break', { hours: length(worked(p)), count: p.breakMinutes ?? 0 })}</Quiet>
            {endsNextDay(p) && <Fact bad>{t('correct.next_day')}</Fact>}
          </View>
        ))}
        <Text style={s.total}>{t(card.some((p) => p.breakMinutes === null) ? 'correct.total_before' : 'correct.total', { hours: length(total) })}</Text>
        {!!proposed && <Quiet>{t('correct.reason_kept', { reason })}</Quiet>}
        {!c.doubt && (
          <>
            {c.canApprove
              ? <Button label={t(same ? 'correct.approve' : 'correct.save_approve')} onPress={() => c.save(shifts, reason, true)} loading={c.busy} />
              : <Button label={t('correct.save')} onPress={() => c.save(shifts, reason, false)} loading={c.busy} />}
            <Button variant="ghost" label={t('correct.change')} onPress={() => setChanging(true)} disabled={c.busy} />
          </>
        )}
      </Draft>
    );
  }

  return (
    <>
      {mode === 'assistant' && !proposed && found.shifts.some((x) => x.issue === 'auto-clock-out' || (x.issue !== 'open' && !(x.start && x.end))) && <Quiet>{t('correct.no_proposal')}</Quiet>}
      {notes.map((n) => <Fact key={n} note>{n}</Fact>)}
      {!!c.own && <Fact note>{t(`correct.own_${c.own}`)}</Fact>}
      {shifts.map((shift, index) => (
        <Panel key={`${shift.clockInId}|${shift.clockOutId}|${index}`}>
          <H2>{t('correct.shift', { count: index + 1 })}</H2>
          <Quiet>{t('correct.site')}</Quiet>
          <View style={s.chips} accessibilityRole="radiogroup" accessibilityLabel={t('correct.site')}>
            {c.sites.map((site) => (
              <Choice key={site.locationId} label={site.name} spoken={`${t('correct.site')} ${site.name}`} on={shift.locationId === site.locationId} onPress={() => set(index, { locationId: site.locationId })} />
            ))}
          </View>
          <Time label={t('correct.clock_in')} value={shift.start} text={shift.start ? time(shift.start) : null} onChange={(start) => set(index, { start })} />
          <Time label={t('correct.clock_out')} value={shift.end} text={shift.end ? time(shift.end) : null} onChange={(end) => set(index, { end })} />
          {endsNextDay(shift) && <Quiet>{t('correct.next_day')}</Quiet>}
          {shift.issue === 'open' && <Quiet>{t('correct.still_working')}</Quiet>}
          {shift.issue === 'auto-clock-out' && <Quiet>{t('correct.auto_out')}</Quiet>}
          <Input
            label={t('correct.break')} keyboardType="number-pad" placeholder={t('correct.break_auto')}
            value={shift.breakText ?? (shift.breakMinutes === null ? '' : String(shift.breakMinutes))}
            onChangeText={(text) => {
              // Pay comes out of these minutes: a decimal mark is rounded, never dropped, and anything else is not taken.
              if (!/^\d*([.,]\d*)?$/.test(text)) return;
              const minutes = decimalFrom(text);
              set(index, { breakMinutes: minutes === null ? null : Math.round(minutes), breakTyped: minutes !== null, breakText: /[.,]/.test(text) ? text : undefined });
            }}
          />
          <Button variant="ghost" label={t('correct.remove')} onPress={() => edit((all) => underRule(found.shifts, all.filter((_, i) => i !== index)))} />
        </Panel>
      ))}
      <Button
        variant="secondary" label={t('correct.add')}
        onPress={() => edit((all) => [...all, { clockInId: null, clockOutId: null, locationId: all[0]?.locationId ?? (c.sites.length === 1 ? c.sites[0].locationId : null), start: null, end: null, breakMinutes: null }])}
      />
      <Input label={t('correct.reason')} placeholder={t('correct.reason_example')} value={reason} onChangeText={touched(setReason)} maxLength={500} />
      {!c.doubt && c.canApprove && <Button label={t(changed && same ? 'correct.approve' : 'correct.save_approve')} onPress={() => c.save(shifts, reason, true)} loading={c.busy} disabled={!complete(shifts)} />}
      {!c.doubt && <Button variant={c.canApprove ? 'secondary' : 'primary'} label={t('correct.save')} onPress={() => c.save(shifts, reason, false)} disabled={c.busy} />}
      {found.corrections.length > 0 && (
        <>
          <H2>{t('correct.history')}</H2>
          {found.corrections.map((x) => <Quiet key={x.at}>{`${x.by}, ${formatDay(new Date(x.at))}: ${x.reason}\n${asTimes(x.before)} → ${asTimes(x.after)}`}</Quiet>)}
        </>
      )}
    </>
  );
}

function Choice({ label, spoken, on, onPress }: { label: string; spoken: string; on: boolean; onPress: () => void }) {
  return (
    <Pressable style={[s.chip, on && s.chipOn]} onPress={onPress} accessibilityRole="radio" accessibilityLabel={spoken} accessibilityState={{ checked: on }}>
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
          value={at} mode="time" is24Hour={false}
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
  shift: { gap: 6 },
  line: { flexDirection: 'row', gap: 8, alignItems: 'center' },
  head: { flex: 1, fontSize: 13, color: colors.muted },
  cell: { flex: 1, fontSize: 15, color: colors.text },
  new: { fontFamily: 'IBMPlexSans-SemiBold' },
  total: { fontSize: 16, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text },
  time: { minHeight: 48, justifyContent: 'center', paddingHorizontal: 12, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  timeText: { fontSize: 16, color: colors.text },
});
