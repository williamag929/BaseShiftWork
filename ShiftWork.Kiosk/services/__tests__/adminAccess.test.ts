import { openAdmin } from '../adminAccess';

const answers = (verified: boolean, reason: string | null = null) => async () => ({ verified, reason });
const fails = (status?: number, data?: unknown) => () =>
  Promise.reject(Object.assign(new Error('x'), status ? { response: { status, data } } : {}));

describe('openAdmin', () => {
  it.each([
    ['right password', answers(true), 'ok'],
    ['wrong password', answers(false, 'wrong'), 'wrong'],
    ['no password set for the company', answers(false, 'not_set'), 'not_set'],
    ['too many tries', fails(429, { reason: 'too_many' }), 'too_many'],
    ['tablet without a key', fails(403, { code: 'kiosk_admin_needs_activation' }), 'not_activated'],
    ['no connection', fails(), 'no_connection'],
    ['server error', fails(502), 'failed'],
  ])('%s', async (_name, send, expected) => {
    expect(await openAdmin(send)).toBe(expected);
  });
});
