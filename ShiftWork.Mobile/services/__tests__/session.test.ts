const store: Record<string, string> = {};
jest.mock('expo-secure-store', () => ({
  AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY: 1,
  getItemAsync: jest.fn(async (k: string) => store[k] ?? null),
  setItemAsync: jest.fn(async (k: string, v: string) => { store[k] = v; }),
  deleteItemAsync: jest.fn(async (k: string) => { delete store[k]; }),
}));
jest.mock('axios', () => ({ __esModule: true, default: { post: jest.fn() } }));

import axios from 'axios';
import * as SecureStore from 'expo-secure-store';
import * as session from '../session';

const post = axios.post as jest.Mock;
const tokens = (n: number): session.SessionTokens => ({ accessToken: `access-${n}`, renewalToken: `renewal-${n}`, accessExpiresAt: '', sessionExpiresAt: '' });
const later = (minutes: number) => jest.spyOn(Date, 'now').mockReturnValue(1_800_000_000_000 + minutes * 60_000);

describe('session', () => {
  beforeEach(async () => {
    Object.keys(store).forEach((k) => delete store[k]);
    post.mockReset();
    later(0);
    await session.save(tokens(1));
  });
  afterEach(() => jest.restoreAllMocks());

  it('uses the token while it is fresh, and renews it before it ends', async () => {
    expect(await session.getAccessToken()).toBe('access-1');
    expect(post).not.toHaveBeenCalled();
    later(14);
    post.mockResolvedValue({ data: tokens(2) });
    expect(await session.getAccessToken()).toBe('access-2');
    expect(post.mock.calls[0][1]).toEqual({ renewalToken: 'renewal-1' });
  });

  it('ten callers share one renewal', async () => {
    later(20);
    post.mockImplementation(() => new Promise((r) => setTimeout(() => r({ data: tokens(2) }), 5)));
    const all = await Promise.all(Array.from({ length: 10 }, () => session.getAccessToken()));
    expect(new Set(all)).toEqual(new Set(['access-2']));
    expect(post).toHaveBeenCalledTimes(1);
  });

  it.each([['no signal', new Error('Network Error')], ['a failing server', { response: { status: 500 } }], ['too many requests', { response: { status: 429 } }]])(
    'keeps the session with %s', async (_, error) => {
      post.mockRejectedValue(error);
      expect(await session.renew()).toBe('offline');
      expect(await session.isAccountSession()).toBe(true);
      post.mockResolvedValue({ data: tokens(2) });
      expect(await session.renew()).toBe('renewed');
      expect(post.mock.calls[1][1]).toEqual({ renewalToken: 'renewal-1' });
    });

  it.each([['a page', '<html>Wi-Fi sign in</html>'], ['nothing', ''], ['half an answer', { accessToken: 'a' }]])('keeps the session when the answer is %s', async (_, data) => {
    post.mockResolvedValue({ data });
    expect(await session.renew()).toBe('offline');
    expect(await session.currentToken()).toBe('access-1');
  });

  it('waits before asking a slow server again, and not when there was just no signal', async () => {
    later(20);
    post.mockImplementation(async () => { later(20.5); throw new Error('timeout'); });
    expect(await session.renew()).toBe('offline');
    expect(await session.renew()).toBe('offline');
    expect(await session.getAccessToken()).toBe('access-1');
    expect(post).toHaveBeenCalledTimes(1);
    later(21.1);
    post.mockRejectedValue(new Error('Network Error'));
    await session.renew();
    await session.renew();
    expect(post).toHaveBeenCalledTimes(3);
  });

  it('keeps the tokens on this phone only, never in a backup', () => {
    expect((SecureStore.setItemAsync as jest.Mock).mock.calls[0][2]).toEqual({ keychainAccessible: SecureStore.AFTER_FIRST_UNLOCK_THIS_DEVICE_ONLY });
  });

  it('says it ended only when the server refuses it', async () => {
    post.mockRejectedValue({ response: { status: 401 } });
    expect(await session.renew()).toBe('ended');
  });

  it('does not bring back a session closed while it was renewing', async () => {
    let answer!: (v: unknown) => void;
    post.mockReturnValue(new Promise((r) => { answer = r; }));
    const renewing = session.renew();
    await new Promise((r) => setTimeout(r));
    await session.clear();
    answer({ data: tokens(2) });
    expect(await renewing).toBe('ended');
    expect(await session.hasSession()).toBe(false);
  });

  it('uses the older token as it is, and forgets it after signing in again', async () => {
    await session.clear();
    store.auth_token = 'thirty-days';
    later(60 * 24 * 10);
    expect(await session.getAccessToken()).toBe('thirty-days');
    expect(await session.hasSession()).toBe(true);
    expect(await session.isAccountSession()).toBe(false);
    expect(post).not.toHaveBeenCalled();
    await session.save(tokens(3));
    expect(store.auth_token).toBeUndefined();
  });
});
