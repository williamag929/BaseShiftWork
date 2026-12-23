import { View, StyleSheet, TextInput, Pressable } from 'react-native';
import { Text } from '@/components/ui/Text';
import { Ionicons } from '@expo/vector-icons';
import Animated, { FadeInDown } from 'react-native-reanimated';
import * as Haptics from 'expo-haptics';
import { colors, radius, spacing } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import type { KioskQuestionDto } from '@/types/api';

import { MAX_ANSWER, type QuestionAnswers } from '@/utils/clockOutQuestions';

export type { QuestionAnswers };

interface SafetyQuestionnaireProps {
  questions: KioskQuestionDto[];
  answers: QuestionAnswers;
  onAnswersChange: (answers: QuestionAnswers) => void;
  /** Under the title; by default, that answering is what clocks out. */
  hint?: string;
}

export function SafetyQuestionnaire({
  questions,
  answers,
  onAnswersChange,
  hint,
}: SafetyQuestionnaireProps) {
  const { t } = useTranslation();
  const setAnswer = (questionId: number, value: string) => {
    onAnswersChange({ ...answers, [questionId]: value });
    Haptics.selectionAsync();
  };

  return (
    <View style={styles.card}>
      {/* Header */}
      <View style={styles.header}>
        <View style={styles.iconWrap}>
          <Ionicons name="shield-checkmark" size={20} color={colors.warning} />
        </View>
        <View>
          <Text style={styles.title}>{t('clock.safety_title')}</Text>
          <Text style={styles.subtitle}>{hint ?? t('clock.safety_hint')}</Text>
        </View>
      </View>

      {/* Interactive questions */}
      {questions.length > 0 && (
        <View style={styles.questionsContainer}>
          {questions.map((q, index) => (
            <Animated.View
              key={q.questionId}
              entering={FadeInDown.delay(index * 60).duration(300)}
              style={styles.questionBlock}
            >
              <Text style={styles.questionText} accessibilityLabel={q.isRequired ? `${q.questionText} ${t('clock.required')}` : undefined}>
                {q.questionText}
                {q.isRequired && <Text style={styles.required}> *</Text>}
              </Text>

              {q.questionType === 'yes_no' && (
                <View style={styles.yesNoRow}>
                  {(['Yes', 'No'] as const).map((option) => {
                    const selected = answers[q.questionId] === option;
                    return (
                      <Pressable
                        key={option}
                        style={[styles.yesNoBtn, selected && styles.yesNoBtnSelected]}
                        onPress={() => setAnswer(q.questionId, option)}
                        accessibilityRole="button"
                        accessibilityLabel={`${q.questionText} ${t(option === 'Yes' ? 'common.yes' : 'common.no')}`}
                        accessibilityState={{ selected }}
                      >
                        <Text style={[styles.yesNoBtnText, selected && styles.yesNoBtnTextSelected]}>
                          {t(option === 'Yes' ? 'common.yes' : 'common.no')}
                        </Text>
                      </Pressable>
                    );
                  })}
                </View>
              )}

              {q.questionType === 'multiple_choice' && (
                <View style={styles.optionsList}>
                  {(q.options ?? []).map((option) => {
                    const selected = answers[q.questionId] === option;
                    return (
                      <Pressable
                        key={option}
                        style={[styles.optionBtn, selected && styles.optionBtnSelected]}
                        onPress={() => setAnswer(q.questionId, option)}
                        accessibilityRole="button"
                        accessibilityLabel={`${q.questionText} ${option}`}
                        accessibilityState={{ selected }}
                      >
                        <View style={[styles.optionDot, selected && styles.optionDotSelected]} />
                        <Text style={[styles.optionText, selected && styles.optionTextSelected]}>
                          {option}
                        </Text>
                      </Pressable>
                    );
                  })}
                </View>
              )}

              {q.questionType === 'text' && (
                <TextInput
                  style={styles.textInput}
                  value={answers[q.questionId] ?? ''}
                  onChangeText={(val) => setAnswer(q.questionId, val)}
                  placeholder={t('clock.answer_placeholder')}
                  placeholderTextColor={colors.muted}
                  multiline
                  maxLength={MAX_ANSWER}
                  accessibilityLabel={q.questionText}
                  numberOfLines={2}
                />
              )}
            </Animated.View>
          ))}
        </View>
      )}

    </View>
  );
}

const styles = StyleSheet.create({
  card: {
    backgroundColor: colors.surface,
    borderRadius: radius.xl, padding: 16,
    borderLeftWidth: 3, borderLeftColor: colors.warning,
    shadowColor: colors.text, shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.06, shadowRadius: 4, elevation: 2,
  },
  header: { flexDirection: 'row', alignItems: 'center', gap: 10, marginBottom: 12 },
  iconWrap: {
    width: 40, height: 40, borderRadius: 12,
    backgroundColor: colors.warningLight,
    alignItems: 'center', justifyContent: 'center',
  },
  title: { fontSize: 15, fontWeight: '700', color: colors.text },
  subtitle: { fontSize: 12, color: colors.muted, marginTop: 1 },

  questionsContainer: { marginTop: 16, gap: 16 },
  questionBlock: { gap: 8 },
  questionText: { fontSize: 14, fontWeight: '600', color: colors.text, lineHeight: 20 },
  required: { color: colors.danger },

  // Yes / No
  yesNoRow: { flexDirection: 'row', gap: 8 },
  yesNoBtn: {
    flex: 1, minHeight: 48, paddingVertical: 10, borderRadius: radius.lg,
    borderWidth: 1.5, borderColor: colors.border,
    alignItems: 'center', backgroundColor: colors.background,
  },
  yesNoBtnSelected: { borderColor: colors.primary, backgroundColor: colors.primary + '18' },
  yesNoBtnText: { fontSize: 14, fontWeight: '600', color: colors.muted },
  yesNoBtnTextSelected: { color: colors.primary },

  // Multiple choice
  optionsList: { gap: 6 },
  optionBtn: {
    flexDirection: 'row', alignItems: 'center', gap: 10,
    minHeight: 48, paddingVertical: 10, paddingHorizontal: 12,
    borderRadius: radius.lg, borderWidth: 1.5, borderColor: colors.border,
    backgroundColor: colors.background,
  },
  optionBtnSelected: { borderColor: colors.primary, backgroundColor: colors.primary + '18' },
  optionDot: {
    width: 16, height: 16, borderRadius: 8,
    borderWidth: 2, borderColor: colors.border,
  },
  optionDotSelected: { borderColor: colors.primary, backgroundColor: colors.primary },
  optionText: { fontSize: 14, color: colors.muted },
  optionTextSelected: { color: colors.text, fontWeight: '500' },

  // Free text
  textInput: {
    borderWidth: 1.5, borderColor: colors.border, borderRadius: radius.lg,
    paddingHorizontal: 12, paddingVertical: 8,
    fontSize: 14, color: colors.text, backgroundColor: colors.background,
    minHeight: 60, textAlignVertical: 'top',
  },

});
