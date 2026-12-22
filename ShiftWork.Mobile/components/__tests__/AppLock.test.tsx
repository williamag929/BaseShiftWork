let mockPath = '/dashboard';
const mockReplace = jest.fn();
jest.mock('expo-router', () => ({ usePathname: () => mockPath, useRouter: () => ({ replace: mockReplace }) }));
jest.mock('react-native-screens', () => { const { View } = require('react-native'); return { FullWindowOverlay: ({ children }: any) => <View testID="over-everything">{children}</View> }; });
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('@/services/biometricAuth.service', () => ({ biometricAuthService: { isEnabled: jest.fn(), authenticate: jest.fn() } }));
jest.mock('@/components/ui', () => { const { Text } = require('react-native'); return { Button: ({ label, onPress }: any) => <Text onPress={onPress}>{label}</Text> }; });
jest.mock('@/i18n', () => ({ useTranslation: () => ({ t: (k: string) => k }) }));
jest.mock('@/store/authStore', () => { const { create } = require('zustand'); return { useAuthStore: create(() => ({ personId: 1, restored: true, signOut: jest.fn().mockResolvedValue(undefined) })) }; });

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { AppState, Modal, Platform } from 'react-native';
import { AppLock, AWAY_MS } from '@/components/AppLock';
import { biometricAuthService } from '@/services/biometricAuth.service';
import { useAuthStore } from '@/store/authStore';

const enabled = biometricAuthService.isEnabled as jest.Mock, authenticate = biometricAuthService.authenticate as jest.Mock;
let change: (s: string) => void;
const locked = () => screen.queryByText('account.lock.title') !== null;
const open = async () => { render(<AppLock />); await act(async () => {}); };

describe('AppLock', () => {
  beforeEach(() => {
    jest.clearAllMocks();
    mockPath = '/dashboard';
    enabled.mockResolvedValue(true);
    authenticate.mockResolvedValue(false);
    useAuthStore.setState({ personId: 1, restored: true });
    jest.spyOn(AppState, 'addEventListener').mockImplementation((_, f: any) => { change = f; return { remove: jest.fn() } as any; });
  });
  afterEach(() => jest.restoreAllMocks());

  it('asks on opening, and stays closed until the owner answers', async () => {
    await open();
    expect(authenticate).toHaveBeenCalledTimes(1);
    expect(locked()).toBe(true);
    authenticate.mockResolvedValue(true);
    await act(async () => { fireEvent.press(screen.getByText('account.lock.unlock')); });
    expect(locked()).toBe(false);
  });

  it('is not there when it is off, or right after typing the password', async () => {
    enabled.mockResolvedValue(false);
    await open();
    expect(locked()).toBe(false);
    screen.unmount();
    enabled.mockResolvedValue(true);
    useAuthStore.setState({ restored: false });
    await open();
    expect(locked()).toBe(false);
  });

  it('covers the screen while it finds out, and stays closed if it cannot', async () => {
    let answer!: (on: boolean) => void;
    enabled.mockReturnValue(new Promise((r) => { answer = r; }));
    render(<AppLock />);
    expect(screen.getByTestId('lock-cover')).toBeTruthy();
    await act(async () => { answer(false); });
    expect(screen.queryByTestId('lock-cover')).toBeNull();
    screen.unmount();
    enabled.mockRejectedValue(new Error('keychain'));
    await open();
    expect(locked()).toBe(true);
  });

  it('goes above anything open, and the back button does not close it', async () => {
    Platform.OS = 'android';
    await open();
    await act(async () => { screen.UNSAFE_getByType(Modal).props.onRequestClose(); });
    expect(locked()).toBe(true);
    screen.unmount();
    Platform.OS = 'ios';
    await open();
    expect(screen.getByTestId('over-everything')).toBeTruthy();
  });

  it('asks again after five minutes away, not before', async () => {
    authenticate.mockResolvedValue(true);
    await open();
    authenticate.mockResolvedValue(false);
    const start = Date.now();
    const clock = jest.spyOn(Date, 'now').mockReturnValue(start);
    await act(async () => { change('background'); });
    clock.mockReturnValue(start + AWAY_MS - 1);
    await act(async () => { change('active'); });
    expect(locked()).toBe(false);
    await act(async () => { change('background'); });
    clock.mockReturnValue(start + 3 * AWAY_MS);
    await act(async () => { change('active'); });
    expect(locked()).toBe(true);
  });

  it('a tag tap punches without asking, and the rest stays closed', async () => {
    mockPath = '/t/abc';
    await open();
    expect(locked()).toBe(false);
    expect(authenticate).not.toHaveBeenCalled();
    mockPath = '/clock';
    screen.rerender(<AppLock />);
    await act(async () => {});
    expect(locked()).toBe(true);
  });

  it('the password signs out first', async () => {
    await open();
    await act(async () => { fireEvent.press(screen.getByText('account.lock.use_password')); });
    expect(useAuthStore.getState().signOut).toHaveBeenCalled();
    expect(mockReplace).toHaveBeenCalledWith('/(auth)/login');
  });
});
