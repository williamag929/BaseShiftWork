import { Pressable, StyleSheet, View } from 'react-native';
import { Text } from '@/components/ui/Text';
import { colors } from '@/styles/tokens';

/** One or several of a few words, each big enough for a finger. */
export function Choices<T extends string | number>({ label, options, chosen, many = false, onPress }: {
  label: string; options: { value: T; label: string }[]; chosen: T[]; many?: boolean; onPress: (value: T) => void;
}) {
  return (
    <View style={s.field}>
      <Text style={s.label}>{label}</Text>
      <View style={s.list}>
        {options.map((o) => {
          const on = chosen.includes(o.value);
          return (
            <Pressable key={o.value} style={[s.choice, on && s.on]} onPress={() => onPress(o.value)} accessibilityRole={many ? 'checkbox' : 'radio'} accessibilityState={{ checked: on }}>
              <Text style={[s.text, on && s.textOn]}>{o.label}</Text>
            </Pressable>
          );
        })}
      </View>
    </View>
  );
}

const s = StyleSheet.create({
  field: { gap: 6 },
  label: { fontSize: 16, fontWeight: '500', color: colors.text },
  list: { flexDirection: 'row', flexWrap: 'wrap', gap: 8 },
  choice: { minHeight: 48, minWidth: 48, justifyContent: 'center', paddingHorizontal: 14, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, backgroundColor: colors.surface },
  on: { backgroundColor: colors.primary, borderColor: colors.primary },
  text: { fontSize: 15, color: colors.text },
  textOn: { color: colors.onPrimary, fontWeight: '600' },
});
