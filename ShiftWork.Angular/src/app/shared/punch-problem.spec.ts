import { punchProblem } from './punch-problem';

describe('punchProblem', () => {
  const answer = (status: number, code?: string) => ({ status, error: code ? { code } : { message: 'x' } });

  it('says the reason the server gave', () => {
    expect(punchProblem(answer(403, 'other_person'), 'f')).toBe('You can only record your own times.');
    expect(punchProblem(answer(403, 'punch_refused'), 'f')).toBe('It was not accepted. The office has it.');
    expect(punchProblem(answer(403, 'NFC_REQUIRED'), 'f')).toBe('This site requires tapping its NFC tag to clock in or out.');
    expect(punchProblem(answer(400, 'EVENT_DATE_INVALID'), 'f')).toBe('Its time is not accepted. The office has it.');
    expect(punchProblem(answer(429, 'punch_try_later'), 'f')).toBe('Too many at once. Wait a minute and try again.');
    expect(punchProblem(answer(409), 'f')).toBe('That is already recorded, or does not match the current status.');
  });

  it('keeps the screen\'s own words for anything else', () => {
    expect(punchProblem(answer(500), 'Could not save')).toBe('Could not save');
    expect(punchProblem(undefined, 'Could not save')).toBe('Could not save');
  });
});
