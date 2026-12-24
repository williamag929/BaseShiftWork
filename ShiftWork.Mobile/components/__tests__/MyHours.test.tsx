const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => ({}), useFocusEffect: () => {} }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@react-native-async-storage/async-storage', () => {
  const stored = new Map<string, string>();
  return {
    getItem: jest.fn(async (k: string) => stored.get(k) ?? null),
    setItem: jest.fn(async (k: string, v: string) => { stored.set(k, v); }),
    getAllKeys: jest.fn(async () => [...stored.keys()]),
    multiRemove: jest.fn(async (keys: string[]) => keys.forEach((k) => stored.delete(k))),
  };
});
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: '1', personId: 5, name: 'Ana', companies: [] }; return pick ? pick(s) : s; } }));
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn() } }));
jest.mock('@/hooks/useWaitingPunches', () => ({ useWaitingPunches: () => mockWaiting }));
let mockWaiting: { status: string }[] = [];

import AsyncStorage from '@react-native-async-storage/async-storage';
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import MyHoursScreen from '@/app/(tabs)/my-hours';
import { apiClient } from '@/services/api-client';
import { forgetMyHours } from '@/services/my-hours.service';
import { setDateLocale } from '@/utils/date.utils';

const api = apiClient as unknown as { get: jest.Mock };
let client: QueryClient;

const day = (date: string, status: string, worked: number, over: object = {}) =>
  ({ day: date, status, worked, regular: worked, overtime: 0, breakMinutes: worked ? 30 : 0, breakAutoDeducted: !!worked, issue: null, ...over });
const period = (start: string, end: string, days: ReturnType<typeof day>[], totals: Partial<Record<'worked' | 'approved' | 'waiting' | 'regular' | 'overtime', number>>) =>
  ({ start, end, worked: 0, approved: 0, waiting: 0, regular: 0, overtime: 0, days, ...totals });
const soon = () => {
  const today = new Date();
  const iso = (d: number) => new Date(today.getFullYear(), today.getMonth(), today.getDate() + d, 12).toISOString().slice(0, 10);
  return { start: iso(-3), end: iso(3) };
};
const hours = () => {
  const { start, end } = soon();
  return {
    employeeNumber: '00123',
    week: period(start, end, [
      day('2027-01-11', 'approved', 8.5),
      day('2027-01-12', 'waiting', 10, { regular: 8.5, overtime: 1.5 }),
      day('2027-01-13', 'fix', 0, { issue: 'missing-clock-out' }),
      day('2027-01-14', 'not_paid', 8),
      day('2027-01-15', 'working', 0),
    ], { worked: 18.5, approved: 8.5, waiting: 10, regular: 17, overtime: 1.5 }),
    current: period('2027-01-10', '2027-01-23', [day('2027-01-11', 'approved', 8.5)], { worked: 41.25, approved: 41.25, regular: 40, overtime: 1.25 }),
    previous: period('2026-12-27', '2027-01-09', [], {}),
  };
};

const tick = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const settle = async () => { await tick(); await tick(); };
const show = async () => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  render(<QueryClientProvider client={client}><MyHoursScreen /></QueryClientProvider>);
  await settle();
};
const press = async (label: string) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };

beforeEach(async () => {
  jest.clearAllMocks();
  setDateLocale('es');
  mockWaiting = [];
  await forgetMyHours();
  api.get.mockResolvedValue(hours());
});
afterEach(() => client?.clear());

describe('my hours', () => {
  it('asks for one’s own hours only, and shows what counts, what is approved and what waits', async () => {
    await show();

    expect(api.get).toHaveBeenCalledWith('/api/companies/1/my-hours');
    expect(screen.getByLabelText('Trabajadas, ya sin descansos: 18,5')).toBeTruthy();
    expect(screen.getByLabelText('Aprobadas: 8,5')).toBeTruthy();
    expect(screen.getByLabelText('Esperando aprobación: 10')).toBeTruthy();
    expect(screen.getByLabelText('Normales: 17')).toBeTruthy();
    expect(screen.getByLabelText('Extra: 1,5')).toBeTruthy();
  });

  it('says where each day stands, in plain words, with the break taken off', async () => {
    await show();

    ['Aprobado', 'Esperando aprobación', 'Hay algo que corregir', 'No se paga', 'Trabajando ahora']
      .forEach((words) => expect(screen.getAllByText(words).length).toBeGreaterThan(0));
    expect(screen.getByText('Falta la salida')).toBeTruthy();
    expect(screen.getByText('Se descontaron 30 min de descanso. Extra: 1,5 h')).toBeTruthy();
    expect(screen.getByText('Las horas de hoy se suman cuando marques la salida.')).toBeTruthy();
    expect(screen.queryByText(/undefined|NaN|Bea/)).toBeNull();
  });

  it('changes between this week and the two pay periods', async () => {
    await show();

    await press('Este período');
    expect(screen.getByLabelText('Trabajadas, ya sin descansos: 41,25')).toBeTruthy();
    await press('Anterior');
    expect(screen.getByText('No hay horas en estos días.')).toBeTruthy();
  });

  it('says that punches still on the phone are not counted', async () => {
    mockWaiting = [{ status: 'pending' }];
    await show();

    expect(screen.getByText('Tienes marcas sin enviar: todavía no están en estas horas.')).toBeTruthy();
  });

  it('without a connection shows the last known hours and since when', async () => {
    await show();
    client.clear();
    screen.unmount();
    api.get.mockRejectedValue({ statusCode: 0, message: 'Network error' });

    await show();

    expect(screen.getByText(/^Sin conexión\. Lo último que se supo, del /)).toBeTruthy();
    expect(screen.getByLabelText('Trabajadas, ya sin descansos: 18,5')).toBeTruthy();
  });

  it('names the three periods in full to whoever listens to the screen', async () => {
    await show();

    ['Esta semana', 'Este período de pago', 'El período anterior'].forEach((name) => expect(screen.getByLabelText(name)).toBeTruthy());
  });

  it('does not call a failing server a missing connection', async () => {
    await show();
    client.clear();
    screen.unmount();
    api.get.mockRejectedValue({ statusCode: 503, message: 'unavailable' });

    await show();

    expect(screen.getByText(/^No se pudieron actualizar las horas\. Lo último que se supo, del /)).toBeTruthy();
    expect(screen.queryByText(/Sin conexión/)).toBeNull();
    expect(screen.getByLabelText('Trabajadas, ya sin descansos: 18,5')).toBeTruthy();
  });

  it('does not show old hours when the server refuses', async () => {
    await show();
    client.clear();
    screen.unmount();
    api.get.mockRejectedValue({ statusCode: 403, message: 'no' });

    await show();

    expect(screen.getByText('No se pudieron leer tus horas.')).toBeTruthy();
    expect(screen.queryByLabelText('Trabajadas, ya sin descansos: 18,5')).toBeNull();
  });

  it('keeps nothing once the person signs out', async () => {
    await show();
    await forgetMyHours();

    expect((await AsyncStorage.getAllKeys()).filter((k) => k.includes('myHours'))).toEqual([]);
  });
});
