jest.mock('expo-constants', () => ({ __esModule: true, default: { expoConfig: { version: '1.9.0' } } }));

import { checkAppVersion, compareVersions } from '../app-version';

const answers = (body: unknown, ok = true) => { global.fetch = jest.fn(async () => ({ ok, json: async () => body })) as any; };

it('compares by numbers, not by text', () => {
  expect(compareVersions('1.9.0', '1.10')).toBe(-1);
  expect(compareVersions('2.0', '2.0.0')).toBe(0);
});

it.each([
  [{ minimum: '1.10' }, 'required'],
  [{ minimum: '1.0', latest: '1.9.1' }, 'update'],
  [{ minimum: '1.9', latest: '1.9.0' }, 'ok'],
  [{ minimum: 'soon', latest: null }, 'ok'],
  ['<html>', 'ok'],
])('reads %p as %s', async (body, state) => {
  answers(body);
  expect((await checkAppVersion()).state).toBe(state);
  expect((global.fetch as jest.Mock).mock.calls[0][0]).toContain('/api/app-versions?app=kiosk&platform=');
});

it('changes nothing when the server cannot be asked', async () => {
  answers({ minimum: '9' }, false);
  expect((await checkAppVersion()).state).toBe('ok');
  global.fetch = jest.fn(async () => { throw new Error('offline'); }) as any;
  expect((await checkAppVersion()).state).toBe('ok');
});
