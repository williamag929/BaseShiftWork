import { useState, useCallback } from 'react';
import {
  View,
  Text,
  TextInput,
  Pressable,
  StyleSheet,
  ScrollView,
  ActivityIndicator,
} from 'react-native';
import { useRouter } from 'expo-router';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useQuery } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';

import * as Haptics from 'expo-haptics';
import { kioskService } from '@/services/kiosk.service';
import { useSessionStore } from '@/store/sessionStore';
import { useDeviceStore } from '@/store/deviceStore';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import { usePunchNavigator } from '@/hooks/usePunchNavigator';
import { missingAnswer } from '@/services/punchFlow';
import { CONTROL_BORDER, PLACEHOLDER } from '@/services/look';
import type { KioskAnswer } from '@/types';

export default function QuestionsScreen() {
  const router = useRouter();
  const { t } = useTranslation();
  const employee = useSessionStore((s) => s.employee);
  const clockType = useSessionStore((s) => s.clockType);
  const setSessionAnswers = useSessionStore((s) => s.setAnswers);
  const resetSession = useSessionStore((s) => s.reset);
  const { companyId } = useDeviceStore();
  const goNext = usePunchNavigator();

  const [answers, setAnswers] = useState<Record<number, string>>({});
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const { data: questions = [], isLoading } = useQuery({
    queryKey: ['kiosk-questions', companyId],
    queryFn: () => kioskService.getQuestions(companyId),
    staleTime: 5 * 60_000,
  });

  const handleAnswer = useCallback((questionId: number, value: string) => {
    setAnswers((prev) => ({ ...prev, [questionId]: value }));
  }, []);

  const handleSubmit = useCallback(async () => {
    if (!employee || !clockType) return;

    const missing = missingAnswer(questions, answers);
    if (missing) {
      setError(t('kiosk_app.please_answer', { question: missing.questionText }));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
      return;
    }

    setSubmitting(true);
    setError('');
    try {
      const answerList: KioskAnswer[] = questions
        .filter((q) => answers[q.questionId]?.trim())
        .map((q) => ({
          kioskQuestionId: q.questionId,
          answerText: answers[q.questionId],
        }));

      // The punch is recorded (and later sent) by the navigator, with these answers.
      setSessionAnswers(answerList);
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
      await goNext('questions');
    } catch {
      setError(t('kiosk_app.submit_failed'));
      await Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
    } finally {
      setSubmitting(false);
    }
  }, [employee, clockType, questions, answers, setSessionAnswers, goNext, t]);

  if (isLoading) {
    return <View style={styles.center}><ActivityIndicator color={colors.primary} size="large" /></View>;
  }

  return (
    <SafeAreaView style={styles.safe} edges={['bottom', 'left', 'right']}>
      <ScrollView contentContainerStyle={styles.scroll} keyboardShouldPersistTaps="handled">
        <Text style={styles.heading}>{t('kiosk_app.questions_heading')}</Text>

        {questions.map((q, i) => (
          <View
            key={q.questionId}
            style={styles.questionCard}
          >
            <Text style={styles.questionText}>
              {q.questionText}
              {q.isRequired && <Text style={styles.required}> *</Text>}
            </Text>

            {q.questionType === 'yes_no' && (
              <View style={styles.yesNoRow}>
                {/* Stored answer value stays 'Yes'/'No' for the API; only the label is translated */}
                {([['Yes', t('kiosk_app.yes')], ['No', t('kiosk_app.no')]] as const).map(([opt, label]) => (
                  <Pressable
                    key={opt}
                    style={({ pressed }) => [
                      styles.yesNoBtn,
                      answers[q.questionId] === opt && styles.yesNoBtnSelected,
                      pressed && { opacity: 0.8 },
                    ]}
                    onPress={() => handleAnswer(q.questionId, opt)}
                    accessibilityRole="radio"
                    accessibilityState={{ checked: answers[q.questionId] === opt }}
                  >
                    {answers[q.questionId] === opt && (
                      <Ionicons name="checkmark" size={24} color={colors.textOnPrimary} />
                    )}
                    <Text
                      style={[
                        styles.yesNoText,
                        answers[q.questionId] === opt && styles.yesNoTextSelected,
                      ]}
                    >
                      {label}
                    </Text>
                  </Pressable>
                ))}
              </View>
            )}

            {q.questionType === 'multiple_choice' && (
              <View style={styles.choicesCol}>
                {(q.options ?? []).map((opt) => (
                  <Pressable
                    key={opt}
                    style={({ pressed }) => [
                      styles.choiceRow,
                      answers[q.questionId] === opt && styles.choiceRowSelected,
                      pressed && { opacity: 0.8 },
                    ]}
                    onPress={() => handleAnswer(q.questionId, opt)}
                    accessibilityRole="radio"
                    accessibilityState={{ checked: answers[q.questionId] === opt }}
                  >
                    {answers[q.questionId] === opt && (
                      <Ionicons name="checkmark" size={24} color={colors.textOnPrimary} />
                    )}
                    <Text
                      style={[
                        styles.choiceText,
                        answers[q.questionId] === opt && styles.choiceTextSelected,
                      ]}
                    >
                      {opt}
                    </Text>
                  </Pressable>
                ))}
              </View>
            )}

            {q.questionType === 'text' && (
              <TextInput
                style={styles.textInput}
                placeholder={t('kiosk_app.answer_placeholder')}
                placeholderTextColor={PLACEHOLDER}
                value={answers[q.questionId] ?? ''}
                onChangeText={(v) => handleAnswer(q.questionId, v)}
                multiline
                maxLength={500}
                numberOfLines={3}
              />
            )}
          </View>
        ))}

        {error !== '' && <Text style={styles.errorMsg} accessibilityLiveRegion="polite">{error}</Text>}

        <Pressable
          style={({ pressed }) => [styles.submitBtn, pressed && { opacity: 0.85 }]}
          onPress={handleSubmit}
          disabled={submitting}
          accessibilityRole="button"
        >
          {submitting ? (
            <ActivityIndicator color={colors.textOnPrimary} />
          ) : (
            <Text style={styles.submitText}>{clockType === 'ClockIn' ? t('kiosk_app.submit_clock_in') : t('kiosk_app.submit_clock_out')}</Text>
          )}
        </Pressable>

        <Pressable style={styles.cancelLink} accessibilityRole="button" onPress={() => {
          resetSession();
          router.dismissTo('/(kiosk)');
        }}>
          <Text style={styles.cancelText}>{t('kiosk_app.cancel')}</Text>
        </Pressable>
      </ScrollView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  center: { flex: 1, justifyContent: 'center', alignItems: 'center', backgroundColor: colors.background },
  scroll: { padding: spacing.lg, gap: spacing.lg, maxWidth: 800, alignSelf: 'center', width: '100%' },
  heading: { ...typography.h2, color: colors.text, marginBottom: spacing.sm },
  questionCard: {
    backgroundColor: colors.surface,
    borderRadius: radius.xl,
    borderWidth: 0.5,
    borderColor: colors.glassBorder,
    padding: spacing.xl,
    gap: spacing.md,
    ...shadow.card,
  },
  questionText: { ...typography.title, color: colors.text },
  required: { color: colors.warning },
  yesNoRow: { flexDirection: 'row', gap: spacing.md },
  yesNoBtn: { flex: 1, flexDirection: 'row', gap: spacing.sm, minHeight: 64, justifyContent: 'center', borderRadius: radius.xl, borderWidth: 1.5, borderColor: CONTROL_BORDER, alignItems: 'center', backgroundColor: colors.surfaceElevated },
  yesNoBtnSelected: { borderColor: colors.primary, backgroundColor: colors.primary },
  yesNoText: { ...typography.title, color: colors.text },
  yesNoTextSelected: { color: colors.textOnPrimary, fontWeight: '700' as const },
  choicesCol: { gap: spacing.sm },
  choiceRow: { flexDirection: 'row', alignItems: 'center', gap: spacing.sm, minHeight: 56, padding: spacing.md, borderRadius: radius.lg, borderWidth: 1, borderColor: CONTROL_BORDER, backgroundColor: colors.surfaceElevated },
  choiceRowSelected: { borderColor: colors.primary, backgroundColor: colors.primary },
  choiceText: { ...typography.body, color: colors.text, flexShrink: 1 },
  choiceTextSelected: { color: colors.textOnPrimary, fontWeight: '700' as const },
  textInput: {
    backgroundColor: colors.surfaceElevated,
    borderRadius: radius.lg,
    borderWidth: 1,
    borderColor: CONTROL_BORDER,
    padding: spacing.md,
    color: colors.text,
    ...typography.body,
    textAlignVertical: 'top',
    minHeight: 90,
  },
  errorMsg: { ...typography.body, color: colors.danger, textAlign: 'center' },
  submitBtn: { minHeight: 64, justifyContent: 'center', backgroundColor: colors.primary, borderRadius: radius.full, paddingHorizontal: spacing.lg, alignItems: 'center', marginTop: spacing.md },
  submitText: { ...typography.title, color: colors.textOnPrimary, textAlign: 'center' },
  cancelLink: { alignSelf: 'center', minHeight: 56, minWidth: 200, alignItems: 'center', justifyContent: 'center' },
  cancelText: { ...typography.title, color: colors.textSecondary },
});
