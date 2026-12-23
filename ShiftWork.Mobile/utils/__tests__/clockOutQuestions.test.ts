import { missingAnswer, toAnswers } from '../clockOutQuestions';

const q = (questionId: number, questionType = 'text', isRequired = true, options?: string[]) =>
  ({ questionId, questionType, isRequired, options, questionText: `Q${questionId}`, isActive: true }) as any;

it('names the first required question left empty, spaces included', () => {
  expect(missingAnswer([q(1, 'yes_no', false), q(2), q(3, 'yes_no')], { 2: '   ' })?.questionId).toBe(2);
  expect(missingAnswer([q(2)], { 2: 'ok' })).toBeUndefined();
});

it('never waits for a choice question that offers nothing to choose', () => {
  expect(missingAnswer([q(1, 'multiple_choice'), q(2, 'multiple_choice', true, [])], {})).toBeUndefined();
  expect(missingAnswer([q(3, 'multiple_choice', true, ['A', 'B'])], {})?.questionId).toBe(3);
});

it('sends only what was answered, to these questions, within the length the server keeps', () => {
  expect(toAnswers([q(1), q(2), q(3)], { 1: ' ok ', 2: '  ', 3: 'x'.repeat(600), 9: 'old' })).toEqual([
    { kioskQuestionId: 1, answerText: 'ok' }, { kioskQuestionId: 3, answerText: 'x'.repeat(500) },
  ]);
});
