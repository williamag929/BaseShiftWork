import { type ReactNode, useRef } from 'react';
import { KeyboardAvoidingView, ScrollView, StyleSheet, TextInput, type TextInputProps, View } from 'react-native';
import { Text } from '@/components/ui/Text';
import { StatusBar } from 'expo-status-bar';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { colors, radius, spacing } from '@/styles/tokens';

/** One question per screen: a title, a sentence, the fields and one button. `toEnd` keeps in view what grows under a long text. */
export function FormScreen({ title, text, error, header = false, toEnd = false, children }: { title: string; text?: string; error?: string | null; header?: boolean; toEnd?: boolean; children: ReactNode }) {
  const insets = useSafeAreaInsets();
  const scroll = useRef<ScrollView>(null);
  return (
    <KeyboardAvoidingView style={styles.root} behavior="padding" keyboardVerticalOffset={header ? insets.top + 56 : 0}>
      {/* The blue screens left underneath ask for white icons, which can't be seen here. */}
      <StatusBar style="dark" />
      <ScrollView
        ref={scroll}
        onContentSizeChange={() => { if (toEnd) scroll.current?.scrollToEnd(); }}
        contentContainerStyle={[styles.content, { paddingTop: header ? spacing.xxl : insets.top + 48, paddingBottom: insets.bottom + spacing.xxxl }]}
        keyboardShouldPersistTaps="handled"
      >
        <Text style={styles.title} accessibilityRole="header">{title}</Text>
        {!!text && <Text style={styles.text}>{text}</Text>}
        <FormError error={error} />
        {children}
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

export function FormError({ error }: { error?: string | null }) {
  return error ? <Text style={styles.error} accessibilityRole="alert" accessibilityLiveRegion="polite">{error}</Text> : null;
}

export function Field({ label, hint, ...input }: { label: string; hint?: string } & TextInputProps) {
  return (
    <View style={styles.field}>
      <Text style={styles.label}>{label}</Text>
      <TextInput style={styles.input} accessibilityLabel={label} placeholderTextColor={colors.muted} autoCapitalize="none" autoCorrect={false} {...input} />
      {!!hint && <Text style={styles.hint}>{hint}</Text>}
    </View>
  );
}

const styles = StyleSheet.create({
  root: { flex: 1, backgroundColor: colors.background },
  content: { flexGrow: 1, paddingHorizontal: spacing.xxl, gap: spacing.lg },
  title: { fontSize: 28, fontWeight: '700', color: colors.text },
  text: { fontSize: 16, lineHeight: 23, color: colors.textSecondary },
  error: { fontSize: 15, lineHeight: 21, fontWeight: '600', color: colors.danger, backgroundColor: colors.dangerLight, padding: spacing.md, borderRadius: radius.md },
  field: { gap: 6 },
  label: { fontSize: 14, fontWeight: '600', color: colors.textSecondary },
  input: { minHeight: 52, paddingHorizontal: 14, fontSize: 16, color: colors.text, backgroundColor: colors.surface, borderRadius: radius.lg, borderWidth: 1, borderColor: colors.borderOpaque },
  hint: { fontSize: 13, color: colors.textSecondary },
});
