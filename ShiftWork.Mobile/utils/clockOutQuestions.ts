import type { KioskQuestionDto } from '@/types/api';
import type { PunchAnswer } from '@/services/punch-outbox.service';

export type QuestionAnswers = Record<number, string>;

/** What the server keeps of an answer. */
export const MAX_ANSWER = 500;

/** The first required question still to answer. A choice question stored without choices can't be answered. */
export const missingAnswer = (questions: KioskQuestionDto[], answers: QuestionAnswers) =>
  questions.find((q) => q.isRequired && (q.questionType !== 'multiple_choice' || !!q.options?.length) && !answers[q.questionId]?.trim());

export const toAnswers = (questions: KioskQuestionDto[], answers: QuestionAnswers): PunchAnswer[] =>
  questions.flatMap((q) => {
    const answerText = (answers[q.questionId] ?? '').trim().slice(0, MAX_ANSWER);
    return answerText ? [{ kioskQuestionId: q.questionId, answerText }] : [];
  });
