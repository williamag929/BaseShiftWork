let mockParams: any = {};
const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => mockParams, useFocusEffect: () => {} }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
const mockStored: Record<string, string> = {};
jest.mock('@react-native-async-storage/async-storage', () => ({
  getItem: jest.fn(async (k: string) => mockStored[k] ?? null),
  setItem: jest.fn(async (k: string, v: string) => { mockStored[k] = v; }),
}));
jest.mock('@react-native-community/datetimepicker', () => () => null);
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: '1', personId: 5, name: 'Ana', companies: [] }; return pick ? pick(s) : s; } }));
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn(), put: jest.fn(), patch: jest.fn(), delete: jest.fn() } }));
let mockShifts: any[] = [];
let mockClock: any = {};
jest.mock('@/hooks/queries', () => ({
  ...jest.requireActual('@/hooks/queries'),
  useCompanyTimeZone: () => null, useLocationNames: () => ({}), useLocationDetails: () => ({ data: null }),
}));
jest.mock('@/hooks/useScheduleData', () => ({ useScheduleData: () => ({ isOnline: true, loading: false, error: null, shifts: mockShifts, refresh: jest.fn() }) }));
jest.mock('@/hooks/useClockAction', () => ({ useClockAction: () => mockClock }));
jest.mock('@/hooks/useNfcAvailability', () => ({ useNfcAvailability: () => 'unsupported' }));
jest.mock('@/services/nfc.service', () => ({ nfcService: {} }));
jest.mock('@/components/PhotoCapture', () => () => null);
jest.mock('@/components/screens/today/WaitingPunches', () => ({ WaitingPunches: () => null }));
jest.mock('@/components/screens/clock/NfcClockPanel', () => ({ NfcClockPanel: () => null }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactElement } from 'react';
import { Alert } from 'react-native';
import ApprovalsScreen from '@/app/(tabs)/approvals';
import ScheduleScreen from '@/app/(tabs)/schedule';
import ShiftScreen from '@/app/(tabs)/shift';
import TimeOffRequestScreen from '@/app/(tabs)/time-off-request';
import { ClockPanel } from '@/components/screens/today/ClockPanel';
import { useToastStore } from '@/hooks/useToast';
import { apiClient } from '@/services/api-client';
import { formatDay, formatTime, localDay, setDateLocale } from '@/utils/date.utils';
import { addDays, startOfWeek } from '@/utils/hours';

const api = apiClient as unknown as Record<'get' | 'post' | 'put' | 'patch' | 'delete', jest.Mock>;
let answers: Record<string, any>;
let client: QueryClient;
const tick = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const settle = async () => {
  for (let quiet = 0, tries = 0; quiet < 2 && tries < 60; tries++) {
    await tick();
    quiet = client.isFetching() || client.isMutating() ? 0 : quiet + 1;
  }
};
const show = async (el: ReactElement) => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  render(<QueryClientProvider client={client}>{el}</QueryClientProvider>);
  await settle();
};
/** As the app writes a time: the spaces inside differ from one version of the language data to another. */
const clock = (h: number) => formatTime(new Date(2027, 0, 4, h, 0));
const press = async (label: string | RegExp) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };
/** A day of this week, counted from its first one. */
const date = (days: number) => addDays(startOfWeek(new Date()), days);
const at = (days: number) => localDay(date(days));
const shift = (scheduleId: number, days: number, from = '07', to = '15') => ({ scheduleId, locationId: 4, locationName: `Obra ${scheduleId}`, status: 'published', startDate: `${at(days)}T${from}:00:00Z`, endDate: `${at(days)}T${to}:00:00Z` });
const leave = (first: number, last = first, more: object = {}) => ({ timeOffRequestId: 30 + first, personId: 5, type: 'PTO', status: 'Approved', isPartialDay: false, startDate: `${at(first)}T00:00:00Z`, endDate: `${at(last)}T00:00:00Z`, ...more });

beforeEach(() => {
  jest.clearAllMocks();
  Object.keys(mockStored).forEach((k) => delete mockStored[k]);
  setDateLocale('es');
  mockParams = {}; mockShifts = [];
  mockClock = { todayShift: null, events: [], isClockedIn: false, elapsedSeconds: 0, loading: false, initializing: false, shiftLoading: false, shiftFailed: false, setCameraOpen: jest.fn(), handleClock: jest.fn() };
  useToastStore.setState({ toasts: [] });
  answers = { claims: { permissions: [] }, 'pto/balance': { balance: 40 }, 'timeoff-requests': [] };
  api.get.mockImplementation(async (url: string) => {
    const key = Object.keys(answers).find((k) => url.includes(k));
    if (!key || answers[key] instanceof Error) throw answers[key!] ?? { statusCode: 404, message: 'none' };
    return answers[key];
  });
  api.delete.mockResolvedValue(undefined);
});
afterEach(() => client?.clear());

describe('the schedule with approved time off', () => {
  it('shows a covered shift as time off and does not count its hours', async () => {
    mockShifts = [shift(11, 1), shift(12, 2)];
    answers['timeoff-requests'] = [leave(2), leave(1, 1, { status: 'Pending' })];
    await show(<ScheduleScreen />);
    expect(screen.getByText('8 horas confirmadas esta semana')).toBeTruthy();
    expect(screen.getByText('Obra 11')).toBeTruthy();
    expect(screen.queryByText('Obra 12')).toBeNull();
    expect(screen.getAllByText('Tiempo libre')).toHaveLength(1);
  });

  it('lists the days off that have no shift, weekends too, in order of date', async () => {
    mockShifts = [shift(11, 3)];
    answers['timeoff-requests'] = [leave(5, 6, { type: 'Vacation' }), leave(1)];
    await show(<ScheduleScreen />);
    const rows = screen.getAllByText(/^(Obra 11|Tiempo libre)$/).map((x) => x.props.children);
    expect(rows).toEqual(['Tiempo libre', 'Obra 11', 'Tiempo libre', 'Tiempo libre']);
    expect(screen.queryByText('Sin turnos esta semana.')).toBeNull();
  });

  it('keeps the shift when only some hours are off, and says which', async () => {
    mockShifts = [shift(11, 2)];
    answers['timeoff-requests'] = [leave(2, 2, { isPartialDay: true, partialStartTime: '07:00:00', partialEndTime: '10:00:00' })];
    await show(<ScheduleScreen />);
    expect(screen.getByText('5 horas confirmadas esta semana')).toBeTruthy();
    expect(screen.getByText('Obra 11')).toBeTruthy();
    expect(screen.getByText(/^Libre de 7:00.* a 10:00/)).toBeTruthy();
  });

  it('reads a day asked for from a phone in the evening as that day', async () => {
    mockShifts = [shift(11, 2), shift(12, 3)];
    const evening = new Date(date(2).getFullYear(), date(2).getMonth(), date(2).getDate(), 21, 30).toISOString();
    answers['timeoff-requests'] = [leave(2, 2, { startDate: evening, endDate: evening })];
    await show(<ScheduleScreen />);
    expect(screen.queryByText('Obra 11')).toBeNull();
    expect(screen.getByText('Obra 12')).toBeTruthy();
  });

  it('knows the days off without a connection, from the copy of the phone', async () => {
    mockShifts = [shift(11, 2)];
    answers['timeoff-requests'] = [leave(2, 2, { reason: 'Médico' })];
    await show(<ScheduleScreen />);
    expect(JSON.stringify(mockStored)).not.toContain('Médico');
    screen.unmount();
    client.clear();
    answers['timeoff-requests'] = new Error('no signal');
    await show(<ScheduleScreen />);
    expect(screen.getByText('Tiempo libre')).toBeTruthy();
  });

  it('the shift says it is time off and does not offer "I can\'t go"', async () => {
    const s = shift(11, 6);
    mockParams = { id: '11', start: s.startDate, end: s.endDate, site: 'Obra 11', siteId: '' };
    answers['timeoff-requests'] = [leave(6)];
    await show(<ShiftScreen />);
    expect(screen.getByText(/Tienes este turno libre/)).toBeTruthy();
    expect(screen.queryByText('No puedo ir este día')).toBeNull();
  });
});

describe('midnight and noon in Spanish', () => {
  it('are twelve, never "0:00"', () => {
    expect([clock(0), clock(12)].map((x) => x.split(':')[0])).toEqual(['12', '12']);
  });
});

describe('a night shift that runs into a day off', () => {
  const night = () => ({ ...shift(11, 1), startDate: `${at(1)}T22:00:00Z`, endDate: `${at(2)}T06:00:00Z` });

  it('says which part is off, and counts only the rest', async () => {
    mockShifts = [night()];
    answers['timeoff-requests'] = [leave(2)];
    await show(<ScheduleScreen />);
    expect(screen.getByText('Obra 11')).toBeTruthy();
    expect(screen.getByText(`Libre de ${clock(0)} a ${clock(6)}`)).toBeTruthy();
    expect(screen.getByText('2 horas confirmadas esta semana')).toBeTruthy();
  });

  it('can still be told "I can\'t go"', async () => {
    const s = { ...night(), startDate: `${at(6)}T22:00:00Z`, endDate: `${at(7)}T06:00:00Z` };
    mockParams = { id: '11', start: s.startDate, end: s.endDate, site: 'Obra 11', siteId: '' };
    answers['timeoff-requests'] = [leave(7)];
    await show(<ShiftScreen />);
    expect(screen.getByText(`Libre de ${clock(0)} a ${clock(6)}`)).toBeTruthy();
    expect(screen.getByText('No puedo ir este día')).toBeTruthy();
  });
});

describe('today on a day off', () => {
  const today = new Date().getDay();

  it('says so instead of when the shift started, and the clock stays', async () => {
    mockClock.todayShift = shift(11, today, '00', '23');
    answers['timeoff-requests'] = [leave(today)];
    await show(<ClockPanel />);
    expect(screen.getByText('Hoy tienes libre')).toBeTruthy();
    expect(screen.queryByText(/Tu turno empezó|Empiezas|^Hasta/)).toBeNull();
    expect(screen.getByRole('button', { name: /entrada/i })).toBeTruthy();
  });

  it('keeps the site and the end of the shift for who came in anyway', async () => {
    mockClock.todayShift = shift(11, today, '00', '23');
    mockClock.isClockedIn = true;
    answers['timeoff-requests'] = [leave(today)];
    await show(<ClockPanel />);
    expect(screen.getByText('Obra 11')).toBeTruthy();
    expect(screen.getByText(/^Hasta las/)).toBeTruthy();
  });

  it('says the hours off beside a shift that stays', async () => {
    mockClock.todayShift = shift(11, today, '00', '23');
    answers['timeoff-requests'] = [leave(today, today, { isPartialDay: true, partialStartTime: '13:00:00', partialEndTime: '15:00:00' })];
    await show(<ClockPanel />);
    expect(screen.queryByText('Hoy tienes libre')).toBeNull();
    expect(screen.getByText(/^Libre de 1:00/)).toBeTruthy();
  });
});

describe('cancelling a request', () => {
  it('is offered on the pending ones and asks first', async () => {
    const ask = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
    const later = `${localDay(addDays(new Date(), 10))}T00:00:00Z`;
    answers['timeoff-requests'] = [
      { timeOffRequestId: 7, personId: 5, type: 'PTO', status: 'Pending', startDate: later, endDate: later },
    ];
    await show(<TimeOffRequestScreen />);
    await press('Cancelar pedido');
    expect(api.delete).not.toHaveBeenCalled();
    const yes = ask.mock.calls[0][2]!.find((b) => b.style === 'destructive')!;
    await act(async () => { yes.onPress!(); });
    await settle();
    expect(api.delete).toHaveBeenCalledWith('/api/companies/1/timeoff-requests/7');
  });

  it('is sent once, however many times it is tapped', async () => {
    const ask = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
    const later = `${localDay(addDays(new Date(), 10))}T00:00:00Z`;
    answers['timeoff-requests'] = [{ timeOffRequestId: 7, personId: 5, type: 'PTO', status: 'Pending', startDate: later, endDate: later }];
    api.delete.mockReturnValue(new Promise(() => {}));
    await show(<TimeOffRequestScreen />);
    await press('Cancelar pedido');
    const yes = ask.mock.calls[0][2]!.find((b) => b.style === 'destructive')!;
    await act(async () => { yes.onPress!(); yes.onPress!(); });
    expect(api.delete).toHaveBeenCalledTimes(1);
  });
});

describe('a manager and time off', () => {
  const MANAGER = ['timeoff-requests.approve', 'timeoff-requests.read'];
  const asked = { timeOffRequestId: 3, personId: 7, personName: 'Luis', type: 'PTO', status: 'Pending', startDate: '2027-01-11T00:00:00Z', endDate: '2027-01-12T00:00:00Z', hoursRequested: 16 };

  it.each([[40, 'Le quedan 40 horas; quedaría en 24'], [8, 'Le quedan 8 horas; quedaría en -8']])('sees the balance before approving (%s)', async (balance, words) => {
    mockParams = { kind: 'time_off' };
    answers.claims = { permissions: MANAGER };
    answers['timeoff-requests'] = [{ ...asked, ptoBalanceNow: balance }];
    await show(<ApprovalsScreen />);
    expect(await screen.findByText(words, {}, { timeout: 4000 })).toBeTruthy();
    expect(screen.getByText('Aprobar')).toBeTruthy();
  });

  it('undoes an approval after confirming, and is told whose the shift is now', async () => {
    const ask = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
    mockParams = { kind: 'time_off' };
    answers.claims = { permissions: MANAGER };
    const approved = { ...asked, status: 'Approved' };
    answers['timeoff-requests'] = [approved, { ...approved, timeOffRequestId: 4, personId: 5, personName: 'Ana' }];
    api.post.mockResolvedValue({ givenAway: [{ start: '2027-01-11T07:00:00Z', personName: 'Bea Rojas' }] });
    await show(<ApprovalsScreen />);
    expect(screen.getByText('Aprobados próximos')).toBeTruthy();
    expect(screen.queryByText(/^Ana/)).toBeNull();
    await press('Deshacer aprobación');
    expect(api.post).not.toHaveBeenCalled();
    const yes = ask.mock.calls[0][2]!.find((b) => b.style === 'destructive')!;
    await act(async () => { yes.onPress!(); });
    await settle();
    expect(api.post).toHaveBeenCalledWith('/api/companies/1/timeoff-requests/3/undo', {});
    expect(useToastStore.getState().toasts.map((x) => x.message).join(' ')).toContain(`Su turno del ${formatDay(new Date(2027, 0, 11))} ya es de Bea Rojas`);
  });

  const over = () => {
    const past = `${localDay(addDays(new Date(), -3))}T00:00:00Z`;
    mockParams = { kind: 'time_off' };
    answers.claims = { permissions: MANAGER };
    answers['timeoff-requests'] = [{ ...asked, status: 'Approved', startDate: past, endDate: past }];
    api.post.mockResolvedValue({ givenAway: [] });
    return jest.spyOn(Alert, 'alert').mockImplementation(() => {});
  };
  const WARNING = 'Esos días ya pasaron. Deshazlo solo si la persona sí trabajó.';

  it('is warned in other words once the days are over, and says so to the server', async () => {
    const ask = over();
    await show(<ApprovalsScreen />);
    await press('Deshacer aprobación');
    expect(ask.mock.calls[0][1]).toBe(WARNING);
    await act(async () => { ask.mock.calls[0][2]!.find((b) => b.style === 'destructive')!.onPress!(); });
    await settle();
    expect(api.post).toHaveBeenCalledWith('/api/companies/1/timeoff-requests/3/undo', { confirm: true });
  });

  it('asks again when the server says the days are over', async () => {
    const ask = jest.spyOn(Alert, 'alert').mockImplementation(() => {});
    mockParams = { kind: 'time_off' };
    answers.claims = { permissions: MANAGER };
    answers['timeoff-requests'] = [{ ...asked, status: 'Approved' }];
    api.post.mockRejectedValueOnce({ statusCode: 409, code: 'days_over' }).mockResolvedValue({ givenAway: [] });
    await show(<ApprovalsScreen />);
    await press('Deshacer aprobación');
    const yes = () => ask.mock.calls[ask.mock.calls.length - 1][2]!.find((b) => b.style === 'destructive')!;
    await act(async () => { yes().onPress!(); });
    await settle();
    expect(ask.mock.calls[1][1]).toBe(WARNING);
    await act(async () => { yes().onPress!(); });
    await settle();
    expect(api.post).toHaveBeenLastCalledWith('/api/companies/1/timeoff-requests/3/undo', { confirm: true });
  });

  it('sends one undo, however many times it is tapped', async () => {
    const ask = over();
    api.post.mockReturnValue(new Promise(() => {}));
    await show(<ApprovalsScreen />);
    await press('Deshacer aprobación');
    const yes = ask.mock.calls[0][2]!.find((b) => b.style === 'destructive')!;
    await act(async () => { yes.onPress!(); yes.onPress!(); });
    expect(api.post).toHaveBeenCalledTimes(1);
  });
});
