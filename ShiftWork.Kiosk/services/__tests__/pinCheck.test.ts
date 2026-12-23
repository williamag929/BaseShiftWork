jest.mock('../kiosk.service', () => ({ kioskService: {} }));

import { checkPin } from '../pinCheck';

const answer = (status?: number, code?: string) => () =>
  Promise.reject(Object.assign(new Error('x'), status ? { response: { status, data: { code } } } : {}));

describe('checkPin', () => {
  it.each([
    ['right', async () => true, true, 'ok'],
    ['wrong', async () => false, true, 'wrong'],
    ['no connection', answer(), true, 'unchecked'],
    ['server down', answer(502), true, 'unchecked'],
    ['no connection and no key to seal with', answer(), false, 'failed'],
    ['too many tries', answer(429), true, 'too_many'],
    ['tablet switched off', answer(401, 'kiosk_key_refused'), true, 'failed'],
    ['tablet not activated', answer(503, 'kiosk_activation_required'), true, 'failed'],
  ])('%s', async (_name, verify, canSeal, expected) => {
    expect(await checkPin(verify, canSeal)).toBe(expected);
  });
});
