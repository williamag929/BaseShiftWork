const mockStore = new Map<string, string>();
jest.mock('@react-native-async-storage/async-storage', () => ({
  __esModule: true,
  default: {
    getItem: jest.fn(async (k: string) => mockStore.get(k) ?? null),
    setItem: jest.fn(async (k: string, v: string) => { mockStore.set(k, v); }),
    removeItem: jest.fn(async (k: string) => { mockStore.delete(k); }),
  },
}));
jest.mock('@/store/deviceStore', () => ({ useDeviceStore: { getState: () => ({ companyId: 'A', deviceKey: 'k-1' }) } }));
jest.mock('expo-device', () => ({ modelName: 'Pixel 8', deviceName: "Ana's phone", osVersion: '14' }));

import { flushReports, installErrorReporting, reportError, setReportScreen } from '../error-reporter';

const sent = () => (global.fetch as jest.Mock).mock.calls.map(([, init]) => JSON.parse(init.body));
const answer = (status: number) => Promise.resolve({ status, ok: status < 300 });
const settle = () => new Promise((r) => setTimeout(r, 20));

beforeAll(() => installErrorReporting(true));
beforeEach(async () => {
  mockStore.clear();
  global.fetch = jest.fn(() => answer(202)) as any;
});

it('sends a scrubbed report without anything that says who', async () => {
  setReportScreen('/(kiosk)/clock');
  await reportError(new Error('no user ana@x.com'), true);
  await flushReports();
  expect(sent()[0]).toMatchObject({ app: 'kiosk', deviceModel: 'Pixel 8', osVersion: '14', screen: '/(kiosk)/clock', message: 'Error: no user [email]', fatal: true, companyId: 'A' });
  expect(JSON.stringify(sent()[0])).not.toContain("Ana's");
  // The key only shows which company the tablet belongs to, and never goes in the text.
  expect((global.fetch as jest.Mock).mock.calls[0][1].headers['X-Kiosk-Key']).toBe('k-1');
  expect(JSON.stringify(sent()[0])).not.toContain('k-1');
});

it.each([
  [{ message: 'Network error.', statusCode: 0 }],
  [{ message: 'Refused', statusCode: 409 }],
  [new TypeError('Network request failed')],
  [Object.assign(new Error('Request failed'), { isAxiosError: true, response: { status: 404 } })],
  [Object.assign(new Error('Aborted'), { name: 'AbortError' })],
])('leaves out what is expected: %p', async (error) => {
  await reportError(error, false);
  await flushReports();
  expect(global.fetch).not.toHaveBeenCalled();
});

it('keeps the report while it cannot be sent, and sends it later once', async () => {
  global.fetch = jest.fn(() => Promise.reject(new TypeError('Network request failed'))) as any;
  await reportError(new Error('boom'), false);
  await flushReports();
  global.fetch = jest.fn(() => answer(202)) as any;
  await flushReports();
  await flushReports();
  expect(sent()).toHaveLength(1);
});

it('keeps only a few, and drops one the server will never take', async () => {
  global.fetch = jest.fn(() => answer(503)) as any;
  for (let i = 0; i < 30; i++) await reportError(new Error(`boom ${'x'.repeat(i)}`), false);
  global.fetch = jest.fn(() => answer(400)) as any;
  await flushReports();
  expect(sent()).toHaveLength(20);
  await flushReports();
  expect(sent()).toHaveLength(20);
});

it('never throws, whatever fails while reporting', async () => {
  const storage = require('@react-native-async-storage/async-storage').default;
  storage.setItem.mockRejectedValueOnce(new Error('disk full'));
  await expect(reportError(new Error('boom'), false)).resolves.toBeUndefined();
});

it('passes a global error on to the handler that was there', async () => {
  const before = jest.fn();
  const utils = (global as any).ErrorUtils;
  const own = utils.getGlobalHandler();
  utils.setGlobalHandler(before);
  installErrorReporting(true, true);
  const error = new Error('global');
  utils.getGlobalHandler()(error, true);
  await settle();
  expect(before).toHaveBeenCalledWith(error, true);
  expect(sent()[0]).toMatchObject({ message: 'Error: global', fatal: true });
  utils.setGlobalHandler(own);
});
