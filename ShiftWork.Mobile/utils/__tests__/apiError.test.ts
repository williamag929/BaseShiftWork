import { apiError, knownError } from '@/utils/apiError';

const t = (key: string, vars?: Record<string, unknown>) => (vars ? `${key} ${JSON.stringify(vars)}` : key);

describe('what a person is told when the server did not do it', () => {
  it('says the reason the server named, with its number', () => {
    expect(apiError(t, { statusCode: 400, problems: 'min_rest:8' }, 'x.failed')).toBe('problem.min_rest {"value":"8"}');
  });

  it('says each named reason once, one per line', () => {
    expect(apiError(t, { statusCode: 400, problems: 'overlap,person_time_off,overlap' }, 'x.failed')).toBe('problem.overlap\nproblem.person_time_off');
  });

  it('keeps the sentence of the screen for a reason it does not know, and never shows the server’s English', () => {
    expect(apiError(t, { statusCode: 400, problems: '?', message: 'Boom at line 3' }, 'x.failed')).toBe('x.failed');
    expect(knownError(t, { statusCode: 500, message: 'Boom' })).toBeNull();
  });

  it('knows the punch codes and a lost connection', () => {
    expect(knownError(t, { code: 'NFC_REQUIRED' })).toBe('punch.refused_nfc');
    expect(apiError(t, { statusCode: 0 }, 'x.failed')).toBe('errors.network');
  });
});
