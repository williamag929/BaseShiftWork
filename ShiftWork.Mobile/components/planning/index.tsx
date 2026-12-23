import { useState } from 'react';
import { Platform, Pressable, StyleSheet, View } from 'react-native';
import DateTimePicker from '@react-native-community/datetimepicker';
import { Fact } from '@/components/kit';
import { Text } from '@/components/ui/Text';
import { useTranslation } from '@/i18n';
import type { Candidate, Conflict } from '@/services/planning.service';
import { colors } from '@/styles/tokens';
import { formatDay, formatTime } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

export function Choice({ label, on, onPress, spoken }: { label: string; on: boolean; onPress: () => void; spoken?: string }) {
  return (
    <Pressable style={[s.chip, on && s.chipOn]} onPress={onPress} accessibilityRole="button" accessibilityState={{ selected: on }} accessibilityLabel={spoken}>
      <Text style={[s.chipText, on && s.chipTextOn]}>{label}</Text>
    </Pressable>
  );
}

export const Choices = ({ children }: { children: React.ReactNode }) => <View style={s.chips}>{children}</View>;

/** A wall time of the site, written the way the rest of the app writes a time in this language. */
export const clockText = (hm: string) => formatTime(new Date(2000, 0, 1, Number(hm.slice(0, 2)), Number(hm.slice(3, 5))));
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

export function conflictText(t: (key: string, vars?: any) => string, c: Conflict): string {
  return t(`plan.conflict_${c.code}`, {
    hours: c.hours ?? '', limit: c.limit ?? '', name: c.name ?? '', date: c.date ? formatDay(requestDay(c.date.slice(0, 10))) : '',
  });
}

export function Conflicts({ conflicts }: { conflicts: Conflict[] }) {
  const { t } = useTranslation();
  return <>{conflicts.map((c) => <Fact key={c.code} bad>{conflictText(t, c)}</Fact>)}</>;
}

/** Who could take a shift, in one line. The hours are left out when a conflict already says them. */
export function candidateText(t: (key: string, vars?: any) => string, c: Candidate): string {
  const hoursSaid = c.conflicts.some((x) => x.code === 'overtime' || x.code === 'weekly_max');
  return [c.workedHere ? t('plan.knows_site') : null, hoursSaid ? null : t('plan.week_hours', { hours: c.weekHours }), ...c.conflicts.map((x) => conflictText(t, x))]
    .filter(Boolean).join(' · ');
}

const s = StyleSheet.create({
  chips: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  chip: { minHeight: 48, minWidth: 48, justifyContent: 'center', paddingHorizontal: 14, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  chipOn: { backgroundColor: colors.primary, borderColor: colors.primary },
  chipText: { fontSize: 15, fontWeight: '500', color: colors.text },
  chipTextOn: { color: colors.onPrimary },
});
