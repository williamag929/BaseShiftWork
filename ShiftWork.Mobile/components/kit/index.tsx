import { type ComponentProps, type ReactNode } from 'react';
import { KeyboardAvoidingView, Platform, Pressable, RefreshControl, ScrollView, StyleSheet, TextInput, type TextInputProps, View, type ViewStyle } from 'react-native';
import { StatusBar } from 'expo-status-bar';
import { useRouter } from 'expo-router';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { Ionicons } from '@expo/vector-icons';
import { Logo } from '@/components/ui/Logo';
import { Text } from '@/components/ui/Text';
import { useTranslation } from '@/i18n';
import { useModeStore, type Mode } from '@/store/modeStore';
import { colors } from '@/styles/tokens';

type Icon = ComponentProps<typeof Ionicons>['name'];

function ModeSwitch() {
  const { t } = useTranslation();
  const router = useRouter();
  const { mode, setMode } = useModeStore();
  const side = (value: Mode, label: string) => (
    <Pressable
      style={[s.side, mode === value && s.sideOn]}
      onPress={() => { setMode(value); router.navigate('/(tabs)/dashboard' as any); }}
      accessibilityRole="button"
      accessibilityState={{ selected: mode === value }}
    >
      <Text style={[s.sideText, mode === value && s.sideTextOn]} maxFontSizeMultiplier={1.15}>{label}</Text>
    </Pressable>
  );
  return <View style={s.switch} accessibilityLabel={t('kit.mode')}>{side('assistant', t('kit.assistant'))}{side('hand', t('kit.by_hand'))}</View>;
}

/** Every screen of the app: the band with the name and the switch, and one column that scrolls. */
export function Page({ children, foot, back, onBack, refreshing = false, onRefresh }: {
  children: ReactNode; foot?: ReactNode; back?: string; onBack?: () => void; refreshing?: boolean; onRefresh?: () => void;
}) {
  const { t } = useTranslation();
  const router = useRouter();
  const top = useSafeAreaInsets().top;
  return (
    // Android draws behind its keyboard; the iPhone moves the list by itself, below.
    <KeyboardAvoidingView style={s.page} behavior="padding" enabled={Platform.OS === 'android'}>
      <StatusBar style="dark" />
      <View style={[s.band, { paddingTop: top + 12 }]}>
        <View style={s.brand}><Logo size={32} /><Text style={s.name} maxFontSizeMultiplier={1.15}>Loqzen</Text></View>
        <ModeSwitch />
      </View>
      <ScrollView
        contentContainerStyle={s.column}
        keyboardShouldPersistTaps="handled"
        automaticallyAdjustKeyboardInsets
        refreshControl={onRefresh ? <RefreshControl refreshing={refreshing} onRefresh={onRefresh} tintColor={colors.primary} colors={[colors.primary]} /> : undefined}
      >
        {!!back && (
          <Pressable style={s.back} onPress={onBack ?? (() => router.navigate(back as any))} accessibilityRole="button">
            <Text style={s.link}>{t('kit.back')}</Text>
          </Pressable>
        )}
        {children}
      </ScrollView>
      {!!foot && <View style={s.foot}>{foot}</View>}
    </KeyboardAvoidingView>
  );
}

export const H1 = ({ children }: { children: ReactNode }) => <Text style={s.h1} accessibilityRole="header">{children}</Text>;
export const H2 = ({ children }: { children: ReactNode }) => <Text style={s.h2} accessibilityRole="header">{children}</Text>;
export const Quiet = ({ children }: { children: ReactNode }) => <Text style={s.quiet}>{children}</Text>;
export const Title = ({ title, text }: { title: string; text?: string | null }) => <View style={s.title}><H1>{title}</H1>{!!text && <Quiet>{text}</Quiet>}</View>;

export const Panel = ({ children, style }: { children: ReactNode; style?: ViewStyle }) => <View style={[s.panel, style]}>{children}</View>;

/** Something the assistant prepared. The stripes say that nothing has been sent. */
export function Draft({ children }: { children: ReactNode }) {
  return (
    <View style={s.draft}>
      <View style={s.stripes} importantForAccessibility="no-hide-descendants" accessibilityElementsHidden>
        {Array.from({ length: 44 }, (_, i) => <View key={i} style={s.stripe} />)}
      </View>
      <View style={s.draftBody}>{children}</View>
    </View>
  );
}

export function Fact({ children, bad = false, note = false }: { children: ReactNode; bad?: boolean; note?: boolean }) {
  const [icon, color] = bad ? ['warning-outline' as const, colors.danger]
    : note ? ['information-circle-outline' as const, colors.textSecondary]
    : ['checkmark' as const, colors.success];
  return (
    <View style={s.fact}>
      <Ionicons name={icon} size={20} color={color} />
      <Text style={s.factText}>{children}</Text>
    </View>
  );
}

export type ChipTone = 'draft' | 'good' | 'bad' | 'plain';
const TONES = {
  draft: [colors.warningLight, colors.warningText], good: [colors.successLight, colors.successText],
  bad: [colors.dangerLight, colors.danger], plain: [colors.neutralLight, colors.textSecondary],
} as const;
export const Chip = ({ children, tone = 'draft' }: { children: ReactNode; tone?: ChipTone }) => (
  <View style={[s.chip, { backgroundColor: TONES[tone][0] }]}><Text style={[s.chipText, { color: TONES[tone][1] }]}>{children}</Text></View>
);

/** Rows in one frame. Falsy children are left out, so a row can depend on what a person may see. */
export function Rows({ children }: { children: ReactNode }) {
  return <View style={s.rows}>{children}</View>;
}
export function Row({ icon, title, text, value, chip, onPress, done = false, checked }: {
  icon?: Icon; title: string; text?: string | null; value?: string | null; chip?: string | null; onPress?: () => void; done?: boolean;
  /** Makes the row one of several to tick, with its box at the left. */
  checked?: boolean;
}) {
  const ticks = checked !== undefined;
  const body = (
    <>
      {ticks && <Ionicons name={checked ? 'checkbox' : 'square-outline'} size={24} color={checked ? colors.info : colors.muted} />}
      {!!icon && <Ionicons name={icon} size={22} color={colors.info} />}
      <View style={s.rowText}>
        <Text style={s.rowTitle}>{title}</Text>
        {!!text && <Text style={s.rowSub}>{text}</Text>}
      </View>
      {!!value && <Text style={s.rowTitle}>{value}</Text>}
      {!!chip && <View><Chip>{chip}</Chip></View>}
      {done && <Ionicons name="checkmark" size={20} color={colors.success} />}
      {!!onPress && !ticks && <Ionicons name="chevron-forward" size={18} color={colors.muted} />}
    </>
  );
  if (!onPress) return <View style={s.row}>{body}</View>;
  return <Pressable style={({ pressed }) => [s.row, pressed && s.pressed]} onPress={onPress} accessibilityRole={ticks ? 'checkbox' : 'button'} accessibilityState={ticks ? { checked } : undefined}>{body}</Pressable>;
}

export const Pair = ({ name, value }: { name: string; value: string }) => (
  <View style={s.pair}><Text style={s.pairName}>{name}</Text><Text style={s.pairValue}>{value}</Text></View>
);

export function Input({ label, error, ...input }: { label: string; error?: string | null } & TextInputProps) {
  return (
    <View style={s.field}>
      <Text style={s.label}>{label}</Text>
      <TextInput style={[s.input, input.multiline && s.tall, !!error && s.inputBad]} accessibilityLabel={label} placeholderTextColor={colors.muted} {...input} />
      {!!error && <Text style={s.error} accessibilityRole="alert">{error}</Text>}
    </View>
  );
}

const s = StyleSheet.create({
  page: { flex: 1, backgroundColor: colors.background },
  band: { backgroundColor: colors.header, paddingHorizontal: 16, paddingBottom: 12, flexDirection: 'row', justifyContent: 'space-between', alignItems: 'center', gap: 8 },
  brand: { flexDirection: 'row', alignItems: 'center', gap: 10 },
  name: { fontSize: 17, fontFamily: 'Sora-SemiBold', color: colors.onHeader },
  switch: { flexDirection: 'row', borderWidth: 1, borderColor: colors.headerLine, borderRadius: 8, overflow: 'hidden' },
  side: { minHeight: 48, paddingHorizontal: 13, justifyContent: 'center' },
  sideOn: { backgroundColor: colors.primary },
  sideText: { fontSize: 15, fontWeight: '500', color: colors.onHeader },
  sideTextOn: { color: colors.onPrimary },
  column: { paddingHorizontal: 16, paddingVertical: 20, gap: 18 },
  back: { alignSelf: 'flex-start', minHeight: 48, justifyContent: 'center', paddingRight: 16, marginVertical: -10 },
  link: { fontSize: 16, fontWeight: '500', color: colors.info },
  foot: { backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border, paddingHorizontal: 16, paddingVertical: 12, gap: 8 },
  title: { gap: 6 },
  h1: { fontSize: 24, lineHeight: 30, fontWeight: '600', color: colors.text },
  h2: { fontSize: 16, fontWeight: '600', color: colors.text },
  quiet: { fontSize: 15, lineHeight: 21, color: colors.muted },
  panel: { backgroundColor: colors.surface, borderWidth: 1, borderColor: colors.border, borderRadius: 12, padding: 18, gap: 12 },
  draft: { backgroundColor: colors.surface, borderWidth: 1, borderStyle: 'dashed', borderColor: colors.draftLine, borderRadius: 12, overflow: 'hidden' },
  stripes: { height: 14, flexDirection: 'row', backgroundColor: colors.warningLight, overflow: 'hidden', gap: 6 },
  stripe: { width: 6, height: 26, marginTop: -6, backgroundColor: colors.draftStripe, transform: [{ rotate: '45deg' }] },
  draftBody: { padding: 18, gap: 12 },
  fact: { flexDirection: 'row', gap: 10 },
  factText: { flex: 1, fontSize: 15, lineHeight: 21, color: colors.textSecondary },
  chip: { alignSelf: 'flex-start', borderRadius: 999, paddingHorizontal: 10, paddingVertical: 3 },
  chipText: { fontSize: 14, fontWeight: '600' },
  rows: { borderRadius: 12, overflow: 'hidden', borderWidth: 1, borderColor: colors.border, backgroundColor: colors.rowLine, gap: 1 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 14, minHeight: 64, paddingHorizontal: 16, paddingVertical: 9, backgroundColor: colors.surface },
  pressed: { backgroundColor: colors.primaryLight },
  rowText: { flex: 1 },
  rowTitle: { fontSize: 16, lineHeight: 22, fontWeight: '600', color: colors.text },
  rowSub: { fontSize: 14, lineHeight: 20, color: colors.muted },
  pair: { flexDirection: 'row', justifyContent: 'space-between', gap: 12, paddingVertical: 9, borderBottomWidth: 1, borderBottomColor: colors.rowLine },
  pairName: { fontSize: 16, color: colors.muted },
  pairValue: { flexShrink: 1, fontSize: 16, fontWeight: '600', color: colors.text, textAlign: 'right' },
  field: { gap: 6 },
  label: { fontSize: 16, fontWeight: '500', color: colors.text },
  input: { minHeight: 48, borderWidth: 1, borderColor: colors.inputLine, borderRadius: 8, paddingHorizontal: 12, fontSize: 16, fontFamily: 'IBMPlexSans-Regular', backgroundColor: colors.surface, color: colors.text },
  tall: { minHeight: 96, paddingVertical: 12, textAlignVertical: 'top' },
  inputBad: { borderColor: colors.danger },
  error: { fontSize: 14, color: colors.danger },
});
