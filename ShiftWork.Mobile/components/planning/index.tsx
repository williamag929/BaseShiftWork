import { useMySites } from '@/hooks/useAccess';
import { Quiet } from '@/components/kit';
import { useState } from 'react';
import { Platform, Pressable, StyleSheet, View } from 'react-native';
import DateTimePicker from '@react-native-community/datetimepicker';
import { Fact, Input } from '@/components/kit';
import { Text } from '@/components/ui/Text';
import { useTranslation } from '@/i18n';
import type { Candidate, Conflict } from '@/services/planning.service';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatDay, getDateLocale } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

export function Choice({ label, on, onPress, spoken }: { label: string; on: boolean; onPress: () => void; spoken?: string }) {
  return (
    <Pressable style={[s.chip, on && s.chipOn]} onPress={onPress} accessibilityRole="button" accessibilityState={{ selected: on }} accessibilityLabel={spoken}>
      <Text style={[s.chipText, on && s.chipTextOn]}>{label}</Text>
    </Pressable>
  );
}

export const Choices = ({ children }: { children: React.ReactNode }) => <View style={s.chips}>{children}</View>;

/** A wall time of the site, on the clock the language reads: 3:00 PM, or 15:00 in Spanish. */
export const clockText = (hm: string) =>
  new Date(2000, 0, 1, Number(hm.slice(0, 2)), Number(hm.slice(3, 5))).toLocaleTimeString(getDateLocale(), { hour: 'numeric', minute: '2-digit' });
export const numberText = (n: number | null | undefined) => (n == null ? '' : n.toLocaleString(getDateLocale()));
export const hoursText = (start: string, end: string) => `${clockText(start)} – ${clockText(end)}`;

export function TimeButton({ label, value, onChange }: { label: string; value: string; onChange: (hm: string) => void }) {
  const [open, setOpen] = useState(false);
  const at = new Date();
  at.setHours(Number(value.slice(0, 2)), Number(value.slice(3, 5)), 0, 0);
  const two = (n: number) => String(n).padStart(2, '0');
  return (
    <>
      <Choice label={`${label}: ${clockText(value)}`} on={false} onPress={() => setOpen((is) => !is)} />
      {open && (
        <DateTimePicker
          value={at} mode="time" is24Hour={getDateLocale() === 'es'}
          onChange={(event: { type?: string }, date?: Date) => {
            setOpen(Platform.OS === 'ios');
            if (date && event.type !== 'dismissed') onChange(`${two(date.getHours())}:${two(date.getMinutes())}`);
          }}
        />
      )}
    </>
  );
}

export function conflictText(t: (key: string, vars?: any) => string, c: Conflict): string {
  return t(`plan.conflict_${c.code}`, {
    hours: numberText(c.hours), limit: numberText(c.limit), name: c.name ?? '', date: c.date ? formatDay(requestDay(c.date.slice(0, 10))) : '',
  });
}

/** An answer to an offer, and for a yes that waits, what it waits for. */
export function answerText(t: (key: string, vars?: any) => string, a: { answer: string; why?: Conflict[] }): string {
  return [t(`offers.answer_${a.answer}`), ...(a.why ?? []).map((c) => conflictText(t, c))].join(' · ');
}

export function Conflicts({ conflicts }: { conflicts: Conflict[] }) {
  const { t } = useTranslation();
  return <>{conflicts.map((c) => <Fact key={c.code} bad>{conflictText(t, c)}</Fact>)}</>;
}

/** Who could take a shift, in one line. The hours are left out when a conflict already says them. */
export function candidateText(t: (key: string, vars?: any) => string, c: Candidate): string {
  const hoursSaid = c.conflicts.some((x) => x.code === 'overtime' || x.code === 'weekly_max');
  return [c.workedHere ? t('plan.knows_site') : null, hoursSaid ? null : t('plan.week_hours', { hours: numberText(c.weekHours) }), ...c.conflicts.map((x) => conflictText(t, x))]
    .filter(Boolean).join(' · ');
}

/** Why the server did not take a shift, in the words of the app. */
export function refusalText(t: (key: string) => string, error: any): string {
  const known: Record<string, string> = { seat_must_be_filled: 'plan.seat_must', shift_worked: 'plan.shift_worked', shift_ended: 'plan.shift_ended', empty_shift: 'plan.same_times', shift_has_parts: 'plan.shift_has_parts', not_in_company: 'plan.not_in_company', shift_changed: 'propose.changed', changed: 'offers.answer_changed' };
  return known[error?.code] ? t(known[error.code]) : apiError(t, error, 'plan.not_saved');
}

/** Anybody in the company by name, for when the one wanted is not among those shown. */
export function PersonSearch({ people, onPick }: { people: { personId: number; name: string }[]; onPick: (personId: number) => void }) {
  const { t } = useTranslation();
  const [typed, setTyped] = useState('');
  const plain = (text: string) => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  const found = typed.trim() ? people.filter((p) => plain(p.name).includes(plain(typed.trim()))).slice(0, 8) : [];
  const nobody = !!typed.trim() && !found.length;
  const mine = useMySites(nobody);
  return (
    <>
      <Input label={t('plan.search_person')} value={typed} onChangeText={setTyped} autoCorrect={false} />
      {nobody && mine?.limited && <Quiet>{t('siteAccess.new_person')}</Quiet>}
      {found.length > 0 && (
        <Choices>{found.map((p) => <Choice key={p.personId} label={p.name} on={false} onPress={() => { setTyped(''); onPick(p.personId); }} />)}</Choices>
      )}
    </>
  );
}

const s = StyleSheet.create({
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { minHeight: 48, minWidth: 48, justifyContent: 'center', paddingHorizontal: 14, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  chipOn: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { fontSize: 15, fontWeight: '500', color: colors.text },
  chipTextOn: { color: colors.onPrimary },
});
