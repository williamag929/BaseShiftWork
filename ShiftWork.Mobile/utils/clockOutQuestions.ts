import type { KioskQuestionDto } from '@/types/api';
import type { PunchAnswer } from '@/services/punch-outbox.service';

export type QuestionAnswers = Record<number, string>;

/** What the server keeps of an answer. */
export const MAX_ANSWER = 500;

/** A kind of question this app can't show, or a choice stored without choices, is not asked. */
export const answerable = (q: KioskQuestionDto) =>
  q.questionType === 'yes_no' || q.questionType === 'text' || (q.questionType === 'multiple_choice' && !!q.options?.length);

/** The first required question still to answer. */
export const missingAnswer = (questions: KioskQuestionDto[], answers: QuestionAnswers) =>
  questions.find((q) => q.isRequired && answerable(q) && !answers[q.questionId]?.trim());

export const toAnswers = (questions: KioskQuestionDto[], answers: QuestionAnswers): PunchAnswer[] =>
  questions.flatMap((q) => {
    const answerText = (answers[q.questionId] ?? '').trim().slice(0, MAX_ANSWER);
    return answerText ? [{ kioskQuestionId: q.questionId, answerText }] : [];
  });
