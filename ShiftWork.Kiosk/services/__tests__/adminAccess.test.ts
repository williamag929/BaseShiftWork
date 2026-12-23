import { openAdmin, tabletRefusal } from '../adminAccess';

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
    ['key switched off', fails(401, { code: 'kiosk_key_refused' }), 'key_refused'],
    ['company now requires activation', fails(503, { code: 'kiosk_activation_required' }), 'not_activated'],
  ])('%s', async (_name, send, expected) => {
    expect(await openAdmin(send)).toBe(expected);
  });
});

describe('tabletRefusal', () => {
  const error = (status: number, code?: string) => ({ response: { status, data: { code } } });

  it('tells a refused key and a required activation apart from other failures', () => {
    expect(tabletRefusal(error(401, 'kiosk_key_refused'))).toBe('key_refused');
    expect(tabletRefusal(error(503, 'kiosk_activation_required'))).toBe('not_activated');
    expect(tabletRefusal(error(500))).toBeNull();
    expect(tabletRefusal(new Error('offline'))).toBeNull();
  });
});
