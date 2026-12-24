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

import { underRule } from '@/utils/correction';
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import CorrectDayScreen from '@/app/(tabs)/correct-day';
import { apiClient } from '@/services/api-client';
import { useModeStore } from '@/store/modeStore';
import { useToastStore } from '@/hooks/useToast';
import { formatTime, setDateLocale } from '@/utils/date.utils';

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
// As the rest of the app writes a time in the person's language.
const clock = (h: number, m: number) => formatTime(new Date(2027, 0, 4, h, m)).replace(/\s+/g, ' ');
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
  expect(screen.getByText(`Salida ${clock(15, 30)}, como estaba en el horario`)).toBeTruthy();
  expect(screen.getByText('La marca de entrada se recibió 5 h después de hacerla')).toBeTruthy();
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
  expect(screen.getByText(`Salida: ${clock(15, 30)}`)).toBeTruthy();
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

const full = (o: object = {}) => ({ clockInId: 'a', clockOutId: 'b', locationId: 1, start: '07:02', end: '15:31', breakMinutes: 30, breakAutoDeducted: true, workedMinutes: 479, issue: null, notes: [], ...o });

it('changing to by hand starts from what was recorded, not from the proposal', async () => {
  await show();
  await act(async () => { useModeStore.setState({ mode: 'hand' }); });
  await settle();
  expect(screen.getByText('Salida: sin marca')).toBeTruthy();
  expect(reason().props.value).toBe('');
});

it('shows every shift, recorded beside proposed, with hours, break and the day total, before one tap approves', async () => {
  day.shifts = [full({ clockInId: 'x', clockOutId: 'y', start: '05:00', end: '06:30', breakMinutes: 0 }), day.shifts[0]];
  schedule = [{ scheduleId: 1, personId: 7, startDate: '2027-01-04T07:00:00Z', endDate: '2027-01-04T15:30:00Z', locationId: 1 }];
  await show();
  expect(screen.getByText('Turno 1, Broadway')).toBeTruthy();
  expect(screen.getByText('Turno 2, Broadway')).toBeTruthy();
  expect(screen.getByLabelText(`Entrada: marcado ${clock(5, 0)}, propuesto ${clock(5, 0)}`)).toBeTruthy();
  expect(screen.getByLabelText(`Salida: marcado sin marca, propuesto ${clock(15, 30)}`)).toBeTruthy();
  expect(screen.getByText('Horas: 1 h 30 min. Descanso: 0 min')).toBeTruthy();
  expect(screen.getByText('Horas: 8 h 28 min. Descanso: según la regla de la empresa')).toBeTruthy();
  expect(screen.getByText('Total del día: 9 h 58 min, antes del descanso que falte por quitar')).toBeTruthy();
});

it('says on the card that a shift goes past midnight', async () => {
  day.shifts[0].start = '22:00';
  schedule = [{ scheduleId: 1, personId: 7, startDate: '2027-01-04T22:00:00Z', endDate: '2027-01-05T06:00:00Z', locationId: 1 }];
  await show();
  expect(screen.getByText('Este turno pasa de la medianoche.')).toBeTruthy();
});

it('proposes nothing for who is still working, and says so', async () => {
  day.shifts[0].issue = 'open';
  await show();
  expect(screen.queryByText(/como estaba en el horario/)).toBeNull();
  expect(screen.getByText('Trabajando')).toBeTruthy();
  expect(screen.queryByText(/No hay un horario/)).toBeNull();
});

it('a day changed after its approval can be approved again as it is', async () => {
  mockParams = { ...mockParams, issue: 'changed' };
  day.shifts = [full()];
  await show();
  await press('Aprobar');
  expect(api.put.mock.calls).toEqual([['/api/companies/1/shiftsummaryapprovals', { personId: 7, day: '2027-01-04T00:00:00Z', status: 'approved' }]]);
});

it('by hand too', async () => {
  useModeStore.setState({ mode: 'hand' });
  mockParams = { ...mockParams, issue: 'changed' };
  day.shifts = [full()];
  await show();
  await press('Aprobar');
  expect(api.put).toHaveBeenCalledTimes(1);
});

it.each([['long', /más de 16 horas/], ['overnight', /pasa de la medianoche y el horario no lo tenía/]])(
  'when the server doubts the hours (%s) it takes a second, separate yes', async (code, text) => {
    api.put.mockRejectedValueOnce({ statusCode: 400, code });
    await show();
    await press('Guardar y aprobar');
    expect(screen.getByText(text)).toBeTruthy();
    expect(api.put).toHaveBeenCalledTimes(1);
    expect(mockRouter.navigate).not.toHaveBeenCalled();
    await press('Sí, las horas están bien');
    expect(api.put.mock.calls[1][1]).toMatchObject({ confirmed: true });
    expect(api.put.mock.calls[2][0]).toContain('shiftsummaryapprovals');
  });

it('after saving, the screen holds what the server answered', async () => {
  permissions = ['shift-events.update', 'schedule-shift-summaries.read'];
  api.put.mockResolvedValueOnce({ ...day, version: 'v2', shifts: [full({ end: '15:30' })] });
  await show();
  await press('Guardar');
  expect(screen.getByText(`Salida: ${clock(15, 30)}`)).toBeTruthy();
  await act(async () => { fireEvent.changeText(screen.getByDisplayValue('30'), '15'); });
  fireEvent.changeText(reason(), 'Descanso corto');
  await press('Guardar');
  expect(api.put.mock.calls[1][1].version).toBe('v2');
});

it('a problem belongs to its day, not to the next one opened', async () => {
  api.put.mockRejectedValue({ statusCode: 400, code: 'overlap' });
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  const view = render(<QueryClientProvider client={client}><CorrectDayScreen /></QueryClientProvider>);
  await settle();
  await press('Guardar y aprobar');
  expect(screen.getByRole('alert')).toBeTruthy();
  mockParams = { personId: '7', day: '2027-01-05' };
  day = { ...day, day: '2027-01-05' };
  view.rerender(<QueryClientProvider client={client}><CorrectDayScreen /></QueryClientProvider>);
  await settle();
  expect(screen.queryByRole('alert')).toBeNull();
});

it('cannot save and approve a day with no shifts', async () => {
  useModeStore.setState({ mode: 'hand' });
  await show();
  await press('Quitar este turno');
  expect(screen.getByRole('button', { name: 'Guardar y aprobar' }).props.accessibilityState).toMatchObject({ disabled: true });
});

it('goes back to the list, and asks first when something typed would be lost', async () => {
  useModeStore.setState({ mode: 'hand' });
  await show();
  fireEvent.changeText(reason(), 'Algo');
  await press('Volver');
  expect(mockRouter.navigate).not.toHaveBeenCalled();
  expect(screen.getByText('¿Salir sin guardar?')).toBeTruthy();
  await press('Salir sin guardar');
  expect(mockRouter.navigate).toHaveBeenCalledWith({ pathname: '/(tabs)/approvals', params: { kind: 'hours' } });
  expect(reason().props.value).toBe('');
});

it('says it is reading, and says when it could not', async () => {
  api.get.mockImplementation(async (url: string) => {
    if (url.includes('claims')) return { permissions };
    throw { statusCode: 500 };
  });
  await show();
  expect(screen.getByText('No se pudo leer el día.')).toBeTruthy();
});

it('writes the times of earlier changes as the rest of the screen does', async () => {
  day.corrections = [{ at: '2027-01-05T10:00:00Z', by: 'Marta', reason: 'x', before: 'Broadway 07:00–19:00 (30 min)', after: 'Broadway 07:00–15:30' }];
  useModeStore.setState({ mode: 'hand' });
  await show();
  expect(screen.getByText(new RegExp(`Broadway ${clock(7, 0)}–${clock(19, 0)} \\(30 min\\) → Broadway ${clock(7, 0)}–${clock(15, 30)}`))).toBeTruthy();
});

it('after a save whose approval failed, does not say there was no schedule', async () => {
  api.put.mockImplementation(async (url: string) => {
    if (url.includes('approvals')) throw { statusCode: 409 };
    return { ...day, version: 'v2', shifts: [full({ end: '15:30' })] };
  });
  await show();
  await press('Guardar y aprobar');
  expect(screen.getByRole('alert').props.children).toMatch(/Las horas se guardaron/);
  expect(screen.queryByText(/No hay un horario/)).toBeNull();
});

it.each([['assistant'], ['hand']] as const)('approving as it is reads the day again and stops if it changed (%s)', async (mode) => {
  useModeStore.setState({ mode });
  mockParams = { ...mockParams, issue: 'changed' };
  day.shifts = [full()];
  await show();
  day = { ...day, version: 'v2', shifts: [full({ end: '18:00' })] };
  await press('Aprobar');
  expect(api.put).not.toHaveBeenCalled();
  expect(screen.getByRole('alert').props.children).toMatch(/Alguien cambió este día/);
});

const asked = async () => {
  api.put.mockRejectedValueOnce({ statusCode: 400, code: 'long' });
  await show();
  await press('Guardar y aprobar');
  expect(screen.getByText('Sí, las horas están bien')).toBeTruthy();
};

it('the question takes the place of the buttons, and answering "check again" brings them back', async () => {
  await asked();
  expect(screen.queryByText('Guardar y aprobar')).toBeNull();
  expect(screen.queryByText('Cambiarlo')).toBeNull();
  await press('Volver a revisar');
  expect(screen.getByText('Guardar y aprobar')).toBeTruthy();
});

it('drops the question when the way of working changes, and does not bring it back', async () => {
  await asked();
  await act(async () => { useModeStore.setState({ mode: 'hand' }); });
  await settle();
  expect(screen.queryByText('Sí, las horas están bien')).toBeNull();
  await act(async () => { useModeStore.setState({ mode: 'assistant' }); });
  await settle();
  expect(screen.queryByText('Sí, las horas están bien')).toBeNull();
});

it('drops the question when the day has another version', async () => {
  await asked();
  await act(async () => { client.setQueryData(['timesheet-day', '1', 7, '2027-01-04'], { day: { ...day, version: 'v9' }, proposed: null }); });
  await settle();
  expect(screen.queryByText('Sí, las horas están bien')).toBeNull();
});

it('their own day can be corrected but not approved when somebody else can', async () => {
  day = { ...day, ownApproval: 'another' };
  await show();
  expect(screen.getByText('Son tus horas: las tiene que aprobar otra persona. Puedes corregirlas.')).toBeTruthy();
  expect(screen.queryByText('Guardar y aprobar')).toBeNull();
  await press('Guardar');
  expect(api.put).toHaveBeenCalledTimes(1);
  expect(api.put.mock.calls[0][0]).toBe(URL);
});

it('their own day says the record will show it when nobody else can approve', async () => {
  day = { ...day, ownApproval: 'self' };
  await show();
  expect(screen.getByText('Nadie más puede aprobar tus horas. Quedará registrado que las aprobaste tú.')).toBeTruthy();
  expect(screen.getByText('Guardar y aprobar')).toBeTruthy();
});

it('says why the server refused to approve their own day', async () => {
  api.put.mockImplementation(async (url: string) => {
    if (url.includes('shiftsummaryapprovals')) throw { statusCode: 403, code: 'own_hours' };
    return { ...day, version: 'v2' };
  });
  await show();
  await press('Guardar y aprobar');
  expect(screen.getByText('La hora se guardó. Otra persona tiene que aprobar tus propias horas.')).toBeTruthy();
});

it('reads the hours to approve again once the approval is in, not before', async () => {
  await show();
  const order: string[] = [];
  const again = jest.spyOn(client, 'invalidateQueries').mockImplementation(async (f: any) => { order.push(f.queryKey[0]); });
  api.put.mockImplementation(async (url: string) => { order.push(url.includes('approvals') ? 'approved' : 'saved'); return { ...day, version: 'v2' }; });

  await press('Guardar y aprobar');

  expect(order).toEqual(['saved', 'approved', 'decisions-hours']);
  again.mockRestore();
});

it('reads the hours again too when only the correction got in', async () => {
  await show();
  const again = jest.spyOn(client, 'invalidateQueries');
  api.put.mockImplementation(async (url: string) => { if (url.includes('approvals')) throw { statusCode: 500 }; return { ...day, version: 'v2' }; });
  await press('Guardar y aprobar');
  expect(again).toHaveBeenCalledWith({ queryKey: ['decisions-hours'] });
  again.mockRestore();
});

it('a break the company\'s rule had decided is left to the rule when the day\'s times change', async () => {
  day.shifts = [full({ clockInId: 'x', clockOutId: 'y', start: '00:00', end: '06:30', breakByRule: true }), day.shifts[0]];
  await show();
  expect(screen.getByText('Horas: 6 h 30 min. Descanso: según la regla de la empresa')).toBeTruthy();
});

it('keeps that break while the times are as recorded, and gives it back when they return', () => {
  const loaded = [full({ breakByRule: true }), full({ clockInId: 'c', clockOutId: 'd', breakByRule: false, breakMinutes: 15 })];
  expect(underRule(loaded, loaded)).toEqual(loaded);
  const moved = underRule(loaded, [loaded[0], { ...loaded[1], end: '17:00' }]);
  expect(moved.map((s) => s.breakMinutes)).toEqual([null, 15]);
  expect(underRule(loaded, [moved[0], loaded[1]]).map((s) => s.breakMinutes)).toEqual([30, 15]);
});

it('says which break was typed, also when it is the one already shown', async () => {
  useModeStore.setState({ mode: 'hand' });
  day.shifts = [full({ breakByRule: true })];
  await show();
  await act(async () => { fireEvent.changeText(screen.getByDisplayValue('30'), '30'); });
  fireEvent.changeText(reason(), 'Tomó 30');
  await press('Guardar');
  expect(api.put.mock.calls[0][1].shifts[0]).toMatchObject({ breakMinutes: 30, breakTyped: true });
});

it('keeps a typed break when the times change', () => {
  const loaded = [full({ breakByRule: true })];
  const moved = underRule(loaded, [{ ...loaded[0], end: '17:00', breakTyped: true }]);
  expect(moved[0].breakMinutes).toBe(30);
});

// Pay comes out of these minutes: a decimal mark must never multiply them.
it.each([['7.5', 8], ['1,5', 2], ['45', 45]])('takes %s typed as break minutes as %i', async (typed, minutes) => {
  useModeStore.setState({ mode: 'hand' });
  day.shifts = [full()];
  await show();
  const box = screen.getByPlaceholderText('Según la empresa');
  for (let i = 1; i <= typed.length; i++) await act(async () => { fireEvent.changeText(box, typed.slice(0, i)); });
  expect(box.props.value).toBe(typed);
  fireEvent.changeText(reason(), 'Tomó ese descanso');
  await press('Guardar');
  expect(api.put.mock.calls[0][1].shifts[0]).toMatchObject({ breakMinutes: minutes, breakTyped: true });
  expect(api.put.mock.calls[0][1].shifts[0]).not.toHaveProperty('breakText');
});
