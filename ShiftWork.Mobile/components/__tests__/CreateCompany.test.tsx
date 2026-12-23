const mockRouter = { canGoBack: jest.fn(() => true), back: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@/components/ui', () => { const { Text } = require('react-native'); return { Button: ({ label, onPress, disabled }: any) => <Text onPress={disabled ? () => {} : onPress}>{label}</Text> }; });
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/services/account.service', () => ({ accountService: { signUp: jest.fn(), resendVerification: jest.fn() } }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import CreateCompanyScreen from '@/app/(auth)/create-company';
import { accountService } from '@/services/account.service';

const api = accountService as unknown as Record<'signUp' | 'resendVerification', jest.Mock>;
const type = (label: string, value: string) => fireEvent.changeText(screen.getByLabelText(label), value);
const press = async (label: string) => act(async () => { fireEvent.press(screen.getByText(label)); });
const fill = () => {
  render(<CreateCompanyScreen />);
  type('Tu nombre', ' Olga Ruiz ');
  type('Tu correo', 'olga@obra.com');
  type('Nombre de la empresa', 'Techos Olga');
};

beforeEach(() => { jest.clearAllMocks(); api.signUp.mockResolvedValue(undefined); api.resendVerification.mockResolvedValue(undefined); });

it('says what it will do before anything is sent', () => {
  fill();
  screen.getByText(/Te enviamos un enlace a olga@obra.com/);
  screen.getByText(/Loqzen crea Techos Olga con 14 días de prueba/);
  screen.getByText(/segundo paso/);
  expect(api.signUp).not.toHaveBeenCalled();
});

it('asks for what is missing and sends nothing', async () => {
  render(<CreateCompanyScreen />);
  await press('Envíame el enlace');
  screen.getByText('Escribe tu nombre.');
  expect(api.signUp).not.toHaveBeenCalled();
});

it('creates the company with the own email, this phone\'s zone and an employee record', async () => {
  fill();
  await press('Envíame el enlace');
  expect(api.signUp).toHaveBeenCalledWith({
    email: 'olga@obra.com', displayName: 'Olga Ruiz', companyName: 'Techos Olga', companyEmail: 'olga@obra.com',
    timeZone: Intl.DateTimeFormat().resolvedOptions().timeZone, language: 'es', ownerIsEmployee: true,
  });
  screen.getByText('Revisa tu correo');
  await press('Ya elegí mi contraseña: entrar');
  expect(mockRouter.back).toHaveBeenCalled();
});

it('takes another company email', async () => {
  fill();
  await press('Usar otro correo para la empresa');
  type('Correo de la empresa', 'info@techos.com');
  await press('Envíame el enlace');
  expect(api.signUp).toHaveBeenCalledWith(expect.objectContaining({ companyEmail: 'info@techos.com' }));
});

it('waits before sending the link again', async () => {
  jest.useFakeTimers();
  fill();
  await press('Envíame el enlace');
  await press('Enviarlo otra vez en 60 s');
  expect(api.resendVerification).not.toHaveBeenCalled();
  for (let i = 0; i < 60; i++) act(() => { jest.advanceTimersByTime(1000); });
  await press('Enviarlo otra vez');
  expect(api.resendVerification).toHaveBeenCalledWith('olga@obra.com');
  jest.useRealTimers();
});

it('keeps what was typed when there is no signal', async () => {
  api.signUp.mockRejectedValue({ statusCode: 0 });
  fill();
  await press('Envíame el enlace');
  expect(screen.queryByText('Revisa tu correo')).toBeNull();
  expect(screen.getByLabelText('Tu nombre').props.value).toBe(' Olga Ruiz ');
});
