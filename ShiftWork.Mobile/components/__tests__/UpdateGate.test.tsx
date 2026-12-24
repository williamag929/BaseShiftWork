let mockPunches: any[] = [];
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('react-native-screens', () => ({ FullWindowOverlay: ({ children }: any) => children }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@/components/ui', () => { const { Text } = require('react-native'); return { Button: ({ label, onPress }: any) => <Text onPress={onPress}>{label}</Text> }; });
jest.mock('@/i18n', () => ({ useTranslation: () => ({ t: (k: string, v?: any) => (v?.count ? `${k} ${v.count}` : k) }) }));
jest.mock('@/services/punch-outbox', () => ({ outbox: { subscribe: () => () => {}, getSnapshot: () => mockPunches } }));
jest.mock('@/services/app-version', () => ({ checkAppVersion: jest.fn() }));

import { AppState, Linking } from 'react-native';
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { UpdateGate } from '@/components/UpdateGate';
import { checkAppVersion } from '@/services/app-version';

const check = checkAppVersion as jest.Mock;
const wait = () => act(async () => { await new Promise((r) => setTimeout(r, 10)); });
let change: (state: string) => void;

beforeEach(() => {
  jest.clearAllMocks();
  mockPunches = [];
  jest.spyOn(AppState, 'addEventListener').mockImplementation((_: any, listener: any) => { change = listener; return { remove: jest.fn() } as any; });
  jest.spyOn(Linking, 'openURL').mockResolvedValue(true);
});
afterEach(() => jest.restoreAllMocks());

it('shows nothing while the version is fine', async () => {
  check.mockResolvedValue({ state: 'ok' });
  render(<UpdateGate />);
  await wait();
  expect(screen.queryByText('update.title')).toBeNull();
  expect(screen.queryByText('update.available')).toBeNull();
});

it('a newer one is a small notice that can be closed', async () => {
  check.mockResolvedValue({ state: 'update', latest: '2.0.0', storeUrl: 'https://store' });
  render(<UpdateGate />);
  await wait();
  fireEvent.press(screen.getByLabelText('update.dismiss'));
  expect(screen.queryByText('update.available')).toBeNull();
});

it('below the lowest one covers the app, opens the store and says punches are still going', async () => {
  mockPunches = [{ status: 'pending' }, { status: 'pending' }, { status: 'failed' }];
  check.mockResolvedValue({ state: 'required', storeUrl: 'https://store' });
  render(<UpdateGate />);
  await wait();
  expect(screen.getByText('update.title')).toBeTruthy();
  expect(screen.getByText('update.waiting 2')).toBeTruthy();
  fireEvent.press(screen.getByText('update.button'));
  expect(Linking.openURL).toHaveBeenCalledWith('https://store');
});

it('asks again on return only after some hours', async () => {
  const now = jest.spyOn(Date, 'now').mockReturnValue(1_000_000);
  check.mockResolvedValue({ state: 'ok' });
  render(<UpdateGate />);
  await wait();
  await act(async () => change('active'));
  expect(check).toHaveBeenCalledTimes(1);
  now.mockReturnValue(1_000_000 + 7 * 3_600_000);
  await act(async () => change('active'));
  expect(check).toHaveBeenCalledTimes(2);
});
