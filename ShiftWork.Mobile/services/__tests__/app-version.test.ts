jest.mock('expo-constants', () => ({ __esModule: true, default: { expoConfig: { version: '1.4.0' } } }));

import { checkAppVersion, compareVersions } from '../app-version';

const answer = (body: unknown, status = 200) => { global.fetch = jest.fn(async () => ({ ok: status < 300, json: async () => body })) as any; };

it.each([['1.10.0', '1.9.0', 1], ['1.2', '1.2.0', 0], ['1.0.0', '1.0.1', -1], ['2', '10', -1]])('compares %s with %s by numbers', (a, b, result) =>
  expect(compareVersions(a, b)).toBe(result));

it.each([
  [{ minimum: '1.5.0', latest: '1.6.0', storeUrl: 'https://store' }, 'required'],
  [{ minimum: '1.4.0', latest: '1.6.0' }, 'update'],
  [{ minimum: null, latest: '1.4.0' }, 'ok'],
  [{ minimum: null, latest: null }, 'ok'],
  [{ minimum: 'soon', latest: '1.x' }, 'ok'],
  ['<html>sign in to the wifi</html>', 'ok'],
])('reads %p as %s', async (body, state) => {
  answer(body);
  expect((await checkAppVersion()).state).toBe(state);
});

it('works as always when the server cannot be reached or fails', async () => {
  global.fetch = jest.fn(() => Promise.reject(new TypeError('Network request failed'))) as any;
  expect((await checkAppVersion()).state).toBe('ok');
  answer({ minimum: '9.0.0' }, 500);
  expect((await checkAppVersion()).state).toBe('ok');
});

it('asks for this app and platform', async () => {
  answer({});
  await checkAppVersion();
  expect((global.fetch as jest.Mock).mock.calls[0][0]).toMatch(/\/api\/app-versions\?app=mobile&platform=(ios|android)$/);
});

it('asks the server, not a copy it kept', async () => {
  answer({});
  await checkAppVersion();
  expect(global.fetch).toHaveBeenCalledWith(expect.any(String), expect.objectContaining({ cache: 'no-store', headers: expect.objectContaining({ 'Cache-Control': 'no-cache' }) }));
});
