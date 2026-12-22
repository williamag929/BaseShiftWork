let mockParams: any = { ticket: 'T' };
const mockRouter = { canGoBack: jest.fn(() => true), back: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => { const Stack: any = () => null; Stack.Screen = () => null; return { useRouter: () => mockRouter, useLocalSearchParams: () => mockParams, Stack }; });
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('expo-screen-capture', () => ({ usePreventScreenCapture: jest.fn() }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@/components/ui', () => { const { Text } = require('react-native'); return { Button: ({ label, onPress }: any) => <Text onPress={onPress}>{label}</Text> }; });
jest.mock('@/hooks/useToast', () => { const toast = { success: jest.fn(), error: jest.fn() }; return { useToast: () => toast }; });
jest.mock('@/i18n', () => ({ useTranslation: () => ({ t: (k: string) => k, locale: 'es' }) }));
jest.mock('@/store/authStore', () => ({ useAuthStore: { getState: () => ({ enter: jest.fn().mockResolvedValue([]), signOut: jest.fn().mockResolvedValue(undefined) }) } }));
jest.mock('@/services/account.service', () => ({ accountService: { me: jest.fn(), changePassword: jest.fn(), startSecondStep: jest.fn(), confirmSecondStep: jest.fn(), disableSecondStep: jest.fn(), devices: jest.fn(), endDevice: jest.fn(), signInCode: jest.fn(), resendVerification: jest.fn(), forgotPassword: jest.fn() } }));

import { BackHandler } from 'react-native';
import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactElement } from 'react';
import AccountScreen from '@/app/account/index';
import ChangePasswordScreen from '@/app/account/password';
import DevicesScreen from '@/app/account/devices';
import SecondStepScreen from '@/app/account/second-step';
import CodeScreen from '@/app/(auth)/code';
import ForgotPasswordScreen from '@/app/(auth)/forgot-password';
import { accountService } from '@/services/account.service';

const api = accountService as unknown as Record<string, jest.Mock>;
let client: QueryClient;
const show = async (screenElement: ReactElement) => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  render(<QueryClientProvider client={client}>{screenElement}</QueryClientProvider>);
  await act(async () => { await new Promise((r) => setTimeout(r, 30)); });
};
const type = (label: string, value: string) => fireEvent.changeText(screen.getByLabelText(label), value);
const press = async (label: string) => act(async () => { fireEvent.press(screen.getByText(label)); });
const me = (o = {}) => ({ email: 'ana@x.com', emailVerified: true, secondStepOn: false, companies: [], ...o });

beforeEach(() => { jest.clearAllMocks(); Object.values(api).forEach((f) => f.mockResolvedValue(undefined)); api.me.mockResolvedValue(me()); });
afterEach(() => client.clear());

it('an email that is not confirmed can get its link again', async () => {
  api.me.mockResolvedValue(me({ emailVerified: false }));
  await show(<AccountScreen />);
  await press('account.security.resend');
  expect(api.resendVerification).toHaveBeenCalledWith('ana@x.com');
  expect(screen.getByText('account.security.resent')).toBeTruthy();
});

it('changing the password checks it here first, and shows what the server refused', async () => {
  await show(<ChangePasswordScreen />);
  type('account.password.current', 'old-one'); type('account.password.new', 'tejas rojas 2027'); type('account.password.repeat', 'other');
  await press('account.password.submit');
  expect(screen.getByText('account.error.mismatch')).toBeTruthy();
  expect(api.changePassword).not.toHaveBeenCalled();
  type('account.password.repeat', 'tejas rojas 2027');
  api.changePassword.mockRejectedValueOnce({ statusCode: 403, code: 'wrong_password' });
  await press('account.password.submit');
  expect(screen.getByText('account.error.wrong_password')).toBeTruthy();
  await press('account.password.submit');
  expect(mockRouter.back).toHaveBeenCalled();
});

it('turning on the second step shows the codes until the person says they are saved', async () => {
  const backButton = jest.spyOn(BackHandler, 'addEventListener') as jest.Mock;
  api.startSecondStep.mockResolvedValue({ secret: 'ABCDEFGH', uri: 'otpauth://x' });
  api.confirmSecondStep.mockResolvedValue({ codes: ['code-1', 'code-2'] });
  await show(<SecondStepScreen />);
  type('account.second_step.password', 'tejas rojas 2027');
  await press('account.second_step.start');
  expect(screen.getByText('ABCD EFGH')).toBeTruthy();
  type('account.second_step.code', '123456');
  await press('account.second_step.confirm');
  expect(screen.getByText('code-2')).toBeTruthy();
  expect(backButton.mock.calls.at(-1)[1]()).toBe(true);
  expect(mockRouter.back).not.toHaveBeenCalled();
  await press('account.second_step.codes_saved');
  await waitFor(() => expect(mockRouter.back).toHaveBeenCalled());
});

it('turning it off takes the password and a code', async () => {
  api.me.mockResolvedValue(me({ secondStepOn: true }));
  await show(<SecondStepScreen />);
  type('account.second_step.password', 'tejas rojas 2027'); type('account.second_step.code', 'ABCDE-FGHIJ');
  await press('account.second_step.turn_off');
  expect(api.disableSecondStep).toHaveBeenCalledWith('tejas rojas 2027', 'ABCDE-FGHIJ');
});

it('signs out of the other devices and never of this one', async () => {
  const device = (sessionId: string, current: boolean) => ({ sessionId, client: 'phone', device: sessionId, createdAt: '2026-12-22T01:00:00', lastUsedAt: '2026-12-22T01:00:00', current });
  api.devices.mockResolvedValue([device('this', true), device('lost', false), device('old', false)]);
  await show(<DevicesScreen />);
  await press('account.devices.others');
  expect(api.endDevice.mock.calls.map((c) => c[0])).toEqual(['lost', 'old']);
});

it('a code that took too long goes back to the password', async () => {
  api.signInCode.mockRejectedValue({ statusCode: 401, code: 'ticket_expired' });
  await show(<CodeScreen />);
  type('account.code.label', '123456');
  await press('account.code.submit');
  expect(api.signInCode).toHaveBeenCalledWith('T', '123456');
  await press('account.forgot.back');
  expect(mockRouter.replace).toHaveBeenCalledWith('/(auth)/login');
});

it('asking for a link says the same whoever asks', async () => {
  await show(<ForgotPasswordScreen />);
  type('auth.login.email_label', 'not-an-email');
  await press('account.forgot.submit');
  expect(api.forgotPassword).not.toHaveBeenCalled();
  type('auth.login.email_label', 'nobody@x.com');
  await press('account.forgot.submit');
  expect(screen.getByText('account.forgot.sent')).toBeTruthy();
});

it('opened from a link with nothing behind, both screens lead to signing in', async () => {
  mockRouter.canGoBack.mockReturnValue(false);
  await show(<ForgotPasswordScreen />);
  await press('account.forgot.back');
  expect(mockRouter.replace).toHaveBeenCalledWith('/(auth)/login');
  screen.unmount();
  mockRouter.replace.mockClear();
  mockParams = {};
  await show(<CodeScreen />);
  await press('account.forgot.back');
  expect(mockRouter.replace).toHaveBeenCalledWith('/(auth)/login');
  mockParams = { ticket: 'T' };
});

describe('when the server requires the second step', () => {
  beforeEach(() => { mockParams = { required: '1' }; });
  afterEach(() => { mockParams = { ticket: 'T' }; });

  it('says why, offers a way out, and asks again for what was refused', async () => {
    api.me.mockResolvedValue(me({ companies: [{}, {}] }));
    api.startSecondStep.mockResolvedValue({ secret: 'ABCDEFGH', uri: 'otpauth://x' });
    api.confirmSecondStep.mockResolvedValue({ codes: ['code-1'] });
    await show(<SecondStepScreen />);
    expect(screen.getByText(/account\.second_step\.admins/)).toBeTruthy();
    expect(screen.getByText('account.company.change')).toBeTruthy();
    const again = jest.spyOn(client, 'invalidateQueries');
    type('account.second_step.password', 'x');
    await press('account.second_step.start');
    type('account.second_step.code', '123456');
    await press('account.second_step.confirm');
    await press('account.second_step.codes_saved');
    expect(again).toHaveBeenCalledWith(undefined);
    await waitFor(() => expect(mockRouter.back).toHaveBeenCalled());
  });

  it('signs out from here', async () => {
    await show(<SecondStepScreen />);
    await press('profile.sign_out');
    expect(mockRouter.replace).toHaveBeenCalledWith('/(auth)/login');
  });

  it('first confirms the email', async () => {
    api.me.mockResolvedValue(me({ emailVerified: false }));
    await show(<SecondStepScreen />);
    expect(screen.queryByLabelText('account.second_step.password')).toBeNull();
    await press('account.security.resend');
    expect(api.resendVerification).toHaveBeenCalledWith('ana@x.com');
    api.me.mockResolvedValue(me());
    await press('account.second_step.confirmed');
    await waitFor(() => expect(screen.getByLabelText('account.second_step.password')).toBeTruthy());
  });
});
