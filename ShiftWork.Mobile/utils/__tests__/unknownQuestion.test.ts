import { answerable, missingAnswer } from '../clockOutQuestions';

const odd = { questionId: 1, questionText: 'Sign here', questionType: 'signature', isRequired: true } as any;

it('a question this app cannot show is never asked for', () => {
  expect(answerable(odd)).toBe(false);
  expect(missingAnswer([odd], {})).toBeUndefined();
});
