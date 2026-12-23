jest.mock('../kiosk.service', () => ({ kioskService: {} }));

import { checkPin } from '../pinCheck';

const answer = (status?: number, code?: string) => () =>
  Promise.reject(Object.assign(new Error('x'), status ? { response: { status, data: { code } } } : {}));

describe('checkPin', () => {
  it.each([
    ['right', async () => true, true, 'ok'],
    ['right but no key to seal with', async () => true, false, 'no_key'],
    ['wrong', async () => false, true, 'wrong'],
    ['no connection', answer(), true, 'unchecked'],
    ['server down', answer(502), true, 'unchecked'],
    ['no connection and no key to seal with', answer(), false, 'no_key'],
    ['too many tries', answer(429), true, 'too_many'],
    ['tablet switched off', answer(401, 'kiosk_key_refused'), true, 'failed'],
    ['tablet not activated', answer(503, 'kiosk_activation_required'), true, 'failed'],
  ])('%s', async (_name, verify, canSeal, expected) => {
    expect(await checkPin(verify, async () => canSeal)).toBe(expected);
  });

  it('gets the key before asking about the PIN, while the server may still be there', async () => {
    const order: string[] = [];
    await checkPin(
      async () => { order.push('verify'); return true; },
      async () => { order.push('key'); return true; },
    );
    expect(order).toEqual(['key', 'verify']);
  });
});
