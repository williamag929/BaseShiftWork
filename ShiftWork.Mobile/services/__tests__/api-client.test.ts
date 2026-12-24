jest.mock('../wipe', () => ({ wipeDevice: jest.fn(async () => {}) }));
jest.mock('../deletion-sent', () => ({ deletionSent: jest.fn(async () => null) }));
jest.mock('expo-router', () => ({ router: { replace: jest.fn(), push: jest.fn() } }));
jest.mock('@/store/authStore', () => { const forget = jest.fn().mockResolvedValue(undefined); return { useAuthStore: { getState: () => ({ forget }) } }; });
jest.mock('../session', () => ({ currentToken: jest.fn(), getAccessToken: jest.fn(), isAccountSession: jest.fn(), renew: jest.fn() }));

import { router } from 'expo-router';
import { useAuthStore } from '@/store/authStore';
import { apiClient } from '../api-client';
import { secondStepClosed } from '../second-step-gate';
import * as session from '../session';
import { deletionSent } from '../deletion-sent';
import { wipeDevice } from '../wipe';

const { currentToken, getAccessToken, isAccountSession, renew } = session as jest.Mocked<typeof session>;
const forget = useAuthStore.getState().forget as jest.Mock;
const sent: { url: string; auth: string | undefined }[] = [];
let answer: (url: string, auth?: string) => { status: number; data?: unknown; headers?: Record<string, string> } | 'no-signal';

(apiClient as any).client.defaults.adapter = async (config: any) => {
  const auth = config.headers.Authorization as string | undefined;
  sent.push({ url: config.url, auth });
  const a = answer(config.url, auth);
  if (a === 'no-signal') throw Object.assign(new Error('Network Error'), { config, request: {} });
  const response = { status: a.status, data: a.data ?? {}, headers: a.headers ?? {}, config, statusText: '' };
  if (a.status >= 400) throw Object.assign(new Error('x'), { config, response, request: {} });
  return response;
};

describe('apiClient', () => {
  let current: string | null;
  beforeEach(() => {
    jest.clearAllMocks();
    sent.length = 0;
    current = 'old';
    getAccessToken.mockImplementation(async () => current);
    currentToken.mockImplementation(async () => current);
    isAccountSession.mockResolvedValue(true);
    renew.mockImplementation(async () => { current = 'new'; return 'renewed'; });
    answer = (_, auth) => (auth === 'Bearer new' ? { status: 200, data: 'ok' } : { status: 401 });
  });

  it('an Admin without second step is asked for it once, however many requests fail, and again later', async () => {
    answer = () => ({ status: 403, data: { code: 'second_step_required' } });
    const all = await Promise.allSettled([apiClient.get('/api/a'), apiClient.get('/api/b'), apiClient.post('/api/c')]);
    expect(all.map((r: any) => r.reason.code)).toEqual(Array(3).fill('second_step_required'));
    expect(router.push).toHaveBeenCalledTimes(1);
    expect(router.push).toHaveBeenCalledWith('/account/second-step?required=1');
    secondStepClosed();
    await apiClient.get('/api/a').catch(() => {});
    expect(router.push).toHaveBeenCalledTimes(2);
    secondStepClosed();
    answer = () => ({ status: 403 });
    await apiClient.get('/api/a').catch(() => {});
    expect(router.push).toHaveBeenCalledTimes(2);
  });

  it('hands on the codes the server names its reasons with', async () => {
    answer = () => ({ status: 400, headers: { 'x-problem-codes': 'min_rest:8' } });
    await expect(apiClient.get('/api/a')).rejects.toMatchObject({ problems: 'min_rest:8' });
  });

  it('renews and repeats a refused request once', async () => {
    await expect(apiClient.post('/api/x', { a: 1 })).resolves.toBe('ok');
    expect(sent.map((s) => s.auth)).toEqual(['Bearer old', 'Bearer new']);
    expect(forget).not.toHaveBeenCalled();
  });

  it('a second refusal is about that route: it neither repeats again nor signs anybody out', async () => {
    answer = () => ({ status: 401 });
    await expect(apiClient.get('/api/x')).rejects.toMatchObject({ statusCode: 401 });
    expect(sent).toHaveLength(2);
    expect(forget).not.toHaveBeenCalled();
  });

  it('signs out when the server ended the session', async () => {
    renew.mockResolvedValue('ended');
    await expect(Promise.all([apiClient.get('/api/x'), apiClient.get('/api/y')])).rejects.toMatchObject({ statusCode: 401 });
    expect(forget).toHaveBeenCalledTimes(1);
    expect(router.replace).toHaveBeenCalledWith('/(auth)/login');
  });

  it('without signal nobody is signed out and nothing is repeated', async () => {
    renew.mockResolvedValue('offline');
    await expect(apiClient.get('/api/x')).rejects.toMatchObject({ statusCode: 0 });
    answer = () => 'no-signal';
    sent.length = 0;
    await expect(apiClient.post('/api/punch')).rejects.toMatchObject({ statusCode: 0 });
    expect(sent).toHaveLength(1);
    expect(renew).toHaveBeenCalledTimes(1);
    expect(forget).not.toHaveBeenCalled();
  });

  it.each(['/api/auth/sign-in', '/api/auth/sign-in/code', '/api/auth/password/forgot', '/api/auth/email/resend'])('%s sends no token and a 401 is its answer', async (url) => {
    answer = () => ({ status: 401, data: { code: 'ticket_expired' } });
    await expect(apiClient.post(url)).rejects.toMatchObject({ statusCode: 401, code: 'ticket_expired' });
    expect(sent).toEqual([{ url, auth: undefined }]);
    expect(renew).not.toHaveBeenCalled();
  });

  it('an older token that ended signs out, without trying to renew it', async () => {
    isAccountSession.mockResolvedValue(false);
    await expect(apiClient.get('/api/x')).rejects.toMatchObject({ statusCode: 401 });
    expect(renew).not.toHaveBeenCalled();
    expect(forget).toHaveBeenCalledTimes(1);
  });

  it('wipes the phone when the session ends after a deletion whose answer was lost', async () => {
    (deletionSent as jest.Mock).mockResolvedValueOnce([{ companyId: 'A', personId: 3 }]);
    renew.mockResolvedValue('ended');
    answer = () => ({ status: 401 });
    await apiClient.get('/api/gone').catch(() => {});
    expect(wipeDevice).toHaveBeenCalledWith([{ companyId: 'A', personId: 3 }], { keepPending: true });
    expect(router.replace).toHaveBeenCalledWith('/(auth)/login');
  });
});
