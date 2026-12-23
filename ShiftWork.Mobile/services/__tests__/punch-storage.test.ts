const mockStore = new Map<string, string>();
jest.mock('@react-native-async-storage/async-storage', () => ({
  getItem: jest.fn(async (k: string) => mockStore.get(k) ?? null),
  setItem: jest.fn(async (k: string, v: string) => { mockStore.set(k, v); }),
  removeItem: jest.fn(async (k: string) => { mockStore.delete(k); }),
}));
jest.mock('expo-crypto', () => ({ randomUUID: () => 'uuid' }));
jest.mock('expo-file-system', () => ({ File: jest.fn(), Paths: { document: { uri: 'file:///docs/' } } }));
jest.mock('@/services/db', () => ({ dbService: { upsertShiftEvents: jest.fn() } }));
jest.mock('@/services/kiosk.service', () => ({ kioskService: {} }));
jest.mock('@/services/nfc-punch.service', () => ({ nfcPunchService: {} }));
jest.mock('@/services/phone-punch.service', () => ({ phonePunchService: { punch: jest.fn() } }));
jest.mock('@/services/session', () => ({ hasSession: jest.fn(async () => false), getAccessToken: jest.fn(async () => 'a') }));
jest.mock('@/services/upload.service', () => ({ uploadService: {} }));
jest.mock('@/utils', () => ({}));
jest.mock('@/utils/storage.utils', () => ({}));

const KEY = 'punch_outbox_v1';
const load = () => require('@/services/punch-outbox') as typeof import('@/services/punch-outbox');
const entry = { eventLogId: 'a', companyId: 'co', personId: 1, kind: 'button', eventType: 'clockin', eventDate: '2026-12-23T13:00:00Z', device: 'd', status: 'pending', attempts: 0, nextAttemptAt: 0, photoAttempts: 0 };

beforeEach(() => { jest.resetModules(); mockStore.clear(); });

it('a list that cannot be read is set aside, never written over, and can be shown', async () => {
  mockStore.set(KEY, '[{broken');
  await load().outbox.init();
  jest.resetModules();
  mockStore.set(KEY, '{also broken');
  const second = load();
  await second.outbox.init();
  expect(await second.unreadablePunches()).toEqual(['[{broken', '{also broken']);
});

it('entries that make no sense are set aside and the good ones are still sent', async () => {
  mockStore.set(KEY, JSON.stringify([entry, { nothing: true }]));
  const m = load();
  await m.outbox.init();
  expect(m.outbox.getSnapshot()).toEqual([entry]);
  expect(await m.unreadablePunches()).toEqual(['[{"nothing":true}]']);
});

it('once handed to the office it says so, and can still be sent again', async () => {
  mockStore.set(KEY, 'broken');
  const m = load();
  await m.outbox.init();
  await m.unreadablePunchesShared();
  expect(await m.unreadablePunches()).toEqual(['broken']);
  expect(await m.unreadableIsNew()).toBe(false);
  expect([...mockStore.values()].some((v) => v.includes('broken'))).toBe(true);
});

it('keeps only the name of a photo, and finds it wherever the app lives now', () => {
  const m = load();
  expect(m.photoName('file:///var/OLD/Documents/punch-abc.jpg')).toBe('punch-abc.jpg');
});

it('sends the phone’s clock along, so a wrong one can be told', async () => {
  const m = load();
  const { phonePunchService } = require('@/services/phone-punch.service');
  const { hasSession } = require('@/services/session');
  require('@/utils/storage.utils').getUserData = async () => ({ personId: 1 });
  require('@/utils/storage.utils').getCompanyId = async () => 'co';
  require('@/utils').clearActiveClockInAt = async () => {};
  hasSession.mockResolvedValue(true);
  phonePunchService.punch.mockResolvedValue({ eventLogId: 'a', eventType: 'clockin', eventDate: entry.eventDate });
  mockStore.set(KEY, JSON.stringify([{ ...entry, answers: [{ kioskQuestionId: 1, answerText: 'y' }] }]));
  require('@/services/kiosk.service').kioskService.submitKioskAnswers = async () => {};
  await m.outbox.drain();
  expect(phonePunchService.punch.mock.calls[0][1]).toMatchObject({ sentAt: expect.any(String), answers: [{ kioskQuestionId: 1, answerText: 'y' }] });
});

it('stamps the time of sending once the sign-in is ready, however long that took', async () => {
  jest.useFakeTimers({ now: Date.parse('2026-12-23T14:00:00Z') });
  const m = load();
  const { phonePunchService } = require('@/services/phone-punch.service');
  const session = require('@/services/session');
  require('@/utils/storage.utils').getUserData = async () => ({ personId: 1 });
  require('@/utils/storage.utils').getCompanyId = async () => 'co';
  session.hasSession.mockResolvedValue(true);
  session.getAccessToken.mockImplementation(async () => { jest.setSystemTime(Date.parse('2026-12-23T14:05:00Z')); return 'a'; });
  phonePunchService.punch.mockReset();
  phonePunchService.punch.mockResolvedValue({ eventLogId: 'a', eventType: 'clockin', eventDate: entry.eventDate });
  mockStore.set(KEY, JSON.stringify([entry]));
  await m.outbox.drain();
  expect(phonePunchService.punch.mock.calls[0][1].sentAt).toBe('2026-12-23T14:05:00.000Z');
  jest.useRealTimers();
});
