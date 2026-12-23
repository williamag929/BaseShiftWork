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

import { AccessibilityInfo } from 'react-native';
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import CreateCompanyScreen from '@/app/(auth)/create-company';
import { accountService } from '@/services/account.service';

const api = accountService as unknown as Record<'signUp' | 'resendVerification', jest.Mock>;
const type = (label: string, value: string) => fireEvent.changeText(screen.getByLabelText(label), value);
const press = async (label: string) => act(async () => { fireEvent.press(screen.getByText(label)); });
const pass = (seconds: number) => { for (let i = 0; i < seconds; i++) act(() => { jest.advanceTimersByTime(1000); }); };
const fill = () => {
  render(<CreateCompanyScreen />);
  type('Tu nombre', ' Olga Ruiz ');
  type('Tu correo', 'olga@obra.com');
  type('Nombre de la empresa', 'Techos Olga');
};

const phoneZone = (timeZone: string | undefined) => {
  const real = Intl.DateTimeFormat.prototype.resolvedOptions;
  jest.spyOn(Intl.DateTimeFormat.prototype, 'resolvedOptions').mockImplementation(function (this: Intl.DateTimeFormat) {
    return { ...real.call(this), timeZone: timeZone as string };
  });
};

beforeEach(() => { jest.clearAllMocks(); api.signUp.mockResolvedValue(undefined); api.resendVerification.mockResolvedValue(undefined); });
afterEach(() => { jest.restoreAllMocks(); jest.useRealTimers(); });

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

it('waits as long as the server does before sending the link again', async () => {
  jest.useFakeTimers();
  fill();
  await press('Envíame el enlace');
  screen.getByText(/10 minutos después del anterior/);
  await press('Enviarlo otra vez en 10:00');
  pass(61);
  await press('Enviarlo otra vez en 8:59');
  expect(api.resendVerification).not.toHaveBeenCalled();
  pass(540);
  await press('Enviarlo otra vez');
  expect(api.resendVerification).toHaveBeenCalledWith('olga@obra.com');
});

it('lets only the email change after the link was sent, because the first details stand', async () => {
  fill();
  await press('Envíame el enlace');
  await press('Usar otro correo');
  screen.getByText(/quedan como los enviaste/);
  screen.getByText('Tu nombre: Olga Ruiz');
  screen.getByText('Nombre de la empresa: Techos Olga');
  expect(screen.queryByLabelText('Tu nombre')).toBeNull();
  expect(screen.queryByLabelText('Nombre de la empresa')).toBeNull();
  expect(screen.queryByText('Cambiar')).toBeNull();

  await press('Envíame el enlace');
  screen.getByText('Revisa tu correo');
  expect(api.signUp).toHaveBeenCalledTimes(1);

  await press('Usar otro correo');
  type('Tu correo', 'olga@techos.com');
  await press('Envíame el enlace');
  expect(api.signUp).toHaveBeenLastCalledWith(expect.objectContaining({ email: 'olga@techos.com', displayName: 'Olga Ruiz', companyName: 'Techos Olga' }));
});

it('names the time zone and lets it be changed', async () => {
  phoneZone('America/Bogota');
  fill();
  screen.getByText(/^Hora de Bogotá, ahora \d/);
  await press('Cambiar');
  type('Busca tu ciudad o país', 'nueva york');
  await press('Nueva York');
  screen.getByText(/^Hora de Nueva York, ahora \d/);
  await press('Envíame el enlace');
  expect(api.signUp).toHaveBeenCalledWith(expect.objectContaining({ timeZone: 'America/New_York' }));
});

it('asks for the time zone when the phone does not say it, and never assumes UTC', async () => {
  phoneZone(undefined);
  fill();
  screen.getByText(/No pudimos leer la zona horaria/);
  await press('Envíame el enlace');
  screen.getByText('Elige la zona horaria de la empresa.');
  expect(api.signUp).not.toHaveBeenCalled();
  await press('Elegir zona horaria');
  await press('Bogotá');
  await press('Envíame el enlace');
  expect(api.signUp).toHaveBeenCalledWith(expect.objectContaining({ timeZone: 'America/Bogota' }));
});

it('says which week and overtime the company starts with', () => {
  fill();
  screen.getByText(/La semana empieza el domingo.*después de 40 h.*en la web/);
});

it('shows an error next to the button and reads it aloud', async () => {
  const announce = jest.spyOn(AccessibilityInfo, 'announceForAccessibility').mockImplementation(() => {});
  api.signUp.mockRejectedValue({ statusCode: 0 });
  fill();
  await press('Envíame el enlace');
  const shown = JSON.stringify(screen.toJSON());
  const alert = screen.getByRole('alert');
  const message = alert.props.children as string;
  expect(shown.indexOf(message)).toBeGreaterThan(shown.indexOf('Al tocar el botón'));
  expect(shown.indexOf(message)).toBeLessThan(shown.indexOf('Envíame el enlace'));
  expect(announce).toHaveBeenCalledWith(message);
});

it('keeps what was typed when there is no signal', async () => {
  api.signUp.mockRejectedValue({ statusCode: 0 });
  fill();
  await press('Envíame el enlace');
  expect(screen.queryByText('Revisa tu correo')).toBeNull();
  expect(screen.getByLabelText('Tu nombre').props.value).toBe(' Olga Ruiz ');
});
