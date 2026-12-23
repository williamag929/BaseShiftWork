let mockParams: any = {};
const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => mockParams }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@react-native-async-storage/async-storage', () => ({ getItem: jest.fn().mockResolvedValue(null), setItem: jest.fn().mockResolvedValue(undefined) }));
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: '1', personId: 5, name: 'Ana', companies: [] }; return pick ? pick(s) : s; } }));
jest.mock('@/components/screens/today/ClockPanel', () => ({ ClockPanel: () => { const { Text } = require('react-native'); return <Text>RELOJ</Text>; } }));
jest.mock('@/services/notification.service', () => ({ notificationService: { addNotificationReceivedListener: () => ({ remove: jest.fn() }) } }));
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn(), put: jest.fn(), patch: jest.fn() } }));
jest.mock('@react-native-community/datetimepicker', () => 'DateTimePicker');

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import CorrectDayScreen from '@/app/(tabs)/correct-day';
import { apiClient } from '@/services/api-client';
import { useModeStore } from '@/store/modeStore';
import { useToastStore } from '@/hooks/useToast';
import { setDateLocale } from '@/utils/date.utils';

const api = apiClient as unknown as Record<'get' | 'put', jest.Mock>;
const FULL = ['shift-events.update', 'schedule-shift-summaries.read', 'shift-summary-approvals.update'];
let permissions: string[];
let day: any;
let schedule: any[];
let client: QueryClient;
const tick = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
// Until the screen stops asking: one read leads to the next, and a slow machine takes longer than one wait.
const settle = async () => {
  for (let quiet = 0, tries = 0; quiet < 2 && tries < 60; tries++) {
    await tick();
    quiet = client.isFetching() || client.isMutating() ? 0 : quiet + 1;
  }
};
const show = async () => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  render(<QueryClientProvider client={client}><CorrectDayScreen /></QueryClientProvider>);
  await settle();
};
const press = async (label: string | RegExp) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };
const reason = () => screen.getByLabelText('¿Por qué la cambias?');

beforeEach(() => {
  jest.clearAllMocks();
  setDateLocale('es');
  mockParams = { personId: '7', day: '2027-01-04' };
  useModeStore.setState({ mode: 'assistant' });
  useToastStore.setState({ toasts: [] });
  permissions = FULL;
  day = {
    personId: 7, personName: 'Luis Vega', day: '2027-01-04', version: 'v1', corrections: [],
    shifts: [{ clockInId: 'a', clockOutId: null, locationId: 1, start: '07:02', end: null, breakMinutes: null, breakAutoDeducted: false, workedMinutes: 0, issue: 'missing-clock-out', notes: [{ punch: 'clockin', clockCorrectedMinutes: null, arrivedLateHours: 5 }] }],
  };
  schedule = [{ scheduleId: 1, personId: 7, startDate: '2027-01-04T07:00:00Z', endDate: '2027-01-04T15:30:00Z', locationId: 1 }];
  api.get.mockImplementation(async (url: string) => {
    if (url.includes('claims')) return { permissions };
    if (url.includes('timesheet-days')) return day;
    if (url.includes('schedules/search')) return schedule;
    if (url.includes('locations')) return [{ locationId: 1, name: 'Broadway' }, { locationId: 2, name: 'Broome' }];
    throw { statusCode: 404 };
  });
  api.put.mockImplementation(async () => ({ ...day, version: 'v2' }));
});
afterEach(() => client?.clear());

const URL = '/api/companies/1/timesheet-days/7/2027-01-04';
const sent = (end: string) => ({ clockInId: 'a', clockOutId: null, locationId: 1, start: '07:02', end, breakMinutes: null });

it('the assistant proposes the scheduled clock-out, and the person saves and approves it', async () => {
  await show();
  expect(screen.getByText('Luis Vega')).toBeTruthy();
  expect(screen.getByText('Salida 3:30 PM, como estaba en el horario')).toBeTruthy();
  expect(screen.getByText('Entrada: llegó 5 h más tarde')).toBeTruthy();
  expect(api.put).not.toHaveBeenCalled();

  await press('Guardar y aprobar');

  expect(api.put.mock.calls[0]).toEqual([URL, { version: 'v1', reason: 'No marcó la salida. Se usó la hora del horario.', shifts: [sent('15:30')] }]);
  expect(api.put.mock.calls[1]).toEqual(['/api/companies/1/shiftsummaryapprovals', { personId: 7, day: '2027-01-04T00:00:00Z', status: 'approved' }]);
  expect(mockRouter.navigate).toHaveBeenCalledWith({ pathname: '/(tabs)/approvals', params: { kind: 'hours' } });
});

it('by hand nothing is filled in, and it needs a time, a change and a reason', async () => {
  useModeStore.setState({ mode: 'hand' });
  await show();
  expect(screen.queryByText(/como estaba en el horario/)).toBeNull();
  await press('Guardar');
  expect(api.put).not.toHaveBeenCalled();

  await press('Salida: sin marca');
  await act(async () => { fireEvent(screen.UNSAFE_getByType('DateTimePicker' as any), 'onChange', { type: 'set' }, new Date(2027, 0, 4, 16, 0)); });
  await press('Guardar');
  expect(api.put).not.toHaveBeenCalled(); // no reason yet

  fireEvent.changeText(reason(), 'Me lo dijo el capataz');
  await press('Guardar');
  expect(api.put).toHaveBeenCalledTimes(1);
  expect(api.put.mock.calls[0][1]).toEqual({ version: 'v1', reason: 'Me lo dijo el capataz', shifts: [sent('16:00')] });
});

it('lets the person change what was proposed', async () => {
  await show();
  await press('Cambiarlo');
  expect(screen.getByText('Salida: 3:30 PM')).toBeTruthy();
  expect(reason().props.value).toBe('No marcó la salida. Se usó la hora del horario.');
});

it('without a schedule it says so and leaves it to the person', async () => {
  schedule = [];
  await show();
  expect(screen.getByText('No hay un horario del que proponer. Pon las horas.')).toBeTruthy();
  expect(screen.getByText('Salida: sin marca')).toBeTruthy();
});

it('keeps what was typed and says why the server refused', async () => {
  api.put.mockRejectedValue({ statusCode: 400, code: 'overlap' });
  await show();
  await press('Guardar y aprobar');
  expect(screen.getByRole('alert').props.children).toBe('Dos turnos se cruzan. Revisa este día, el anterior y el siguiente.');
  expect(api.put).toHaveBeenCalledTimes(1);
  expect(mockRouter.navigate).not.toHaveBeenCalled();
});

it('reads the day again when somebody else changed it', async () => {
  api.put.mockRejectedValue({ statusCode: 409, code: 'changed' });
  await show();
  const reads = () => api.get.mock.calls.filter(([url]) => String(url).includes('timesheet-days')).length;
  await press('Guardar y aprobar');
  expect(screen.getByRole('alert').props.children).toMatch(/Alguien cambió este día/);
  expect(reads()).toBe(2);
});

it('says the times were saved when only the approval failed', async () => {
  api.put.mockImplementation(async (url: string) => {
    if (url.includes('approvals')) throw { statusCode: 409 };
    return { ...day, version: 'v2' };
  });
  await show();
  await press('Guardar y aprobar');
  expect(screen.getByRole('alert').props.children).toMatch(/Las horas se guardaron/);
});

it('only saves for somebody who cannot approve', async () => {
  permissions = ['shift-events.update', 'schedule-shift-summaries.read'];
  await show();
  expect(screen.queryByText('Guardar y aprobar')).toBeNull();
  await press('Guardar');
  expect(api.put).toHaveBeenCalledTimes(1);
});

it('is not offered to somebody who cannot correct', async () => {
  permissions = ['schedule-shift-summaries.read'];
  await show();
  expect(screen.getByText('No tienes permiso para corregir horas.')).toBeTruthy();
  expect(api.get.mock.calls.some(([url]) => String(url).includes('timesheet-days'))).toBe(false);
});
