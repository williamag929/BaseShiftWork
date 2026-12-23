import { Pressable, StyleSheet, View } from 'react-native';
import { Panel } from '@/components/kit';
import { Text } from '@/components/ui/Text';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';

export type Change = 'address' | 'distance' | 'time';

/** What was worked out about a site, each line with its own way to correct it. */
export function WhereSummary({ lines, onChange }: { lines: { key: Change; name: string; value: string }[]; onChange: (key: Change) => void }) {
  const { t } = useTranslation();
  return (
    <Panel>
      {lines.map((line) => (
        <View key={line.key} style={s.line}>
          <View style={s.text}>
            <Text style={s.name}>{line.name}</Text>
            <Text style={s.value}>{line.value}</Text>
          </View>
          <Pressable style={s.change} onPress={() => onChange(line.key)} accessibilityRole="button" accessibilityLabel={t(`sites.change_${line.key}`)}>
            <Text style={s.link}>{t('sites.change')}</Text>
          </Pressable>
        </View>
      ))}
    </Panel>
  );
}

const s = StyleSheet.create({
  line: { flexDirection: 'row', alignItems: 'center', gap: 12 },
  text: { flex: 1 },
  name: { fontSize: 14, color: colors.muted },
  value: { fontSize: 16, lineHeight: 22, fontWeight: '600', color: colors.text },
  change: { minHeight: 48, minWidth: 48, justifyContent: 'center', alignItems: 'flex-end' },
  link: { fontSize: 16, fontWeight: '500', color: colors.info },
});
