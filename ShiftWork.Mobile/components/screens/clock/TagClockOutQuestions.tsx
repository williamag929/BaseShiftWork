import { type ReactNode, useEffect, useState } from 'react';
import { ActivityIndicator, KeyboardAvoidingView, ScrollView, StyleSheet, View } from 'react-native';
import { SafetyQuestionnaire } from '@/components/screens/clock/SafetyQuestionnaire';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useClockOutQuestions } from '@/hooks/useClockOutQuestions';
import { useTranslation } from '@/i18n';
import { outbox } from '@/services/punch-outbox';
import type { PunchEntry } from '@/services/punch-outbox.service';
import { colors, spacing } from '@/styles/tokens';
import type { KioskQuestionDto } from '@/types/api';
import { missingAnswer, toAnswers, type QuestionAnswers } from '@/utils/clockOutQuestions';

/**
 * A tag clocks out as it is tapped: the punch is already safe, and the questions come right after,
 * in front of the result. Asking first would lose the tap if the app were closed meanwhile.
 */
export function TagClockOutQuestions({ companyId, entry, sentAs, children }: {
  companyId: string; entry: PunchEntry; sentAs?: string; children: ReactNode;
}) {
  const { t } = useTranslation();
  const { ready } = useClockOutQuestions(companyId);
  const [questions, setQuestions] = useState<KioskQuestionDto[] | null>(null);
  const [answers, setAnswers] = useState<QuestionAnswers>({});
  const [missing, setMissing] = useState<string | null>(null);

  useEffect(() => {
    let left = false;
    ready().then((found) => { if (!left) setQuestions(found); });
    return () => { left = true; };
  }, [ready]);

  if (questions && !questions.length) return <>{children}</>;

  if (!questions) {
    return (
      <View style={[s.screen, s.column]}>
        <Text style={s.title} accessibilityRole="header">{t('clock.out_noted')}</Text>
        <ActivityIndicator size="large" color={colors.primary} accessibilityLabel={t('common.loading')} />
      </View>
    );
  }

  const send = async () => {
    const open = missingAnswer(questions, answers);
    if (open) { setMissing(open.questionText); return; }
    const given = toAnswers(questions, answers);
    setQuestions([]);
    if (given.length) await outbox.answer(entry, given, sentAs).catch(() => undefined);
  };

  return (
    <KeyboardAvoidingView style={s.screen} behavior="padding">
      <ScrollView contentContainerStyle={s.column} keyboardShouldPersistTaps="handled">
        <Text style={s.title} accessibilityRole="header" accessibilityLiveRegion="polite">{t('clock.out_noted')}</Text>
        <SafetyQuestionnaire hint={t('clock.tag_hint')} questions={questions} answers={answers} onAnswersChange={(a) => { setAnswers(a); setMissing(null); }} />
        {!!missing && <Text style={s.problem} accessibilityRole="alert" accessibilityLiveRegion="polite">{t('clock.answer_missing', { question: missing })}</Text>}
        <Button label={t('clock.send_answers')} onPress={send} size="lg" />
        {!questions.some((q) => q.isRequired) && <Button variant="ghost" label={t('decide.later')} onPress={() => setQuestions([])} />}
      </ScrollView>
    </KeyboardAvoidingView>
  );
}

const s = StyleSheet.create({
  screen: { flex: 1, backgroundColor: colors.background },
  column: { flexGrow: 1, justifyContent: 'center', gap: spacing.md, padding: spacing.xl },
  title: { fontSize: 22, fontWeight: '700', color: colors.text, textAlign: 'center' },
  problem: { fontSize: 15, color: colors.danger },
});
