import { ActivityIndicator, StyleSheet, View } from 'react-native';
import { Draft, Fact } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import type { Decision } from '@/hooks/useDecisions';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';

export function DecisionCard({ decision, busy, onLater }: { decision: Decision; busy: boolean; onLater?: () => void }) {
  const { t } = useTranslation();
  return (
    <Draft>
      <Text style={s.title}>{decision.title}</Text>
      <View style={s.facts}>{decision.facts.map((f) => <Fact key={f.text} bad={f.bad} note={f.note}>{f.text}</Fact>)}</View>
      {decision.pending ? <ActivityIndicator color={colors.primary} /> : <Button label={decision.yes} onPress={decision.approve} loading={busy} />}
      {decision.others?.map((o) => <Button key={o.label} variant="ghost" label={o.label} onPress={o.onPress} disabled={busy} />)}
      <View style={s.pair}>
        {!!decision.decline && <Button style={s.half} variant="ghost" label={t('decide.decline')} onPress={decision.decline} disabled={busy} />}
        {!!onLater && <Button style={s.half} variant="ghost" label={t('decide.later')} onPress={onLater} disabled={busy} />}
      </View>
    </Draft>
  );
}

const s = StyleSheet.create({
  title: { fontSize: 19, lineHeight: 25, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text },
  facts: { gap: 10 },
  pair: { flexDirection: 'row', gap: 8, marginBottom: -6 },
  half: { flex: 1 },
});
