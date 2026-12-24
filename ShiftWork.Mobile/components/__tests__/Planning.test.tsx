let mockParams: any = {};
const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
const mockBlurs: (() => void)[] = [];
const mockFocus = new Set<any>();
jest.mock('expo-router', () => ({
  useRouter: () => mockRouter, useLocalSearchParams: () => mockParams,
  useFocusEffect: (effect: any) => { require('react').useEffect(() => { mockFocus.add(effect); const blur = effect(); if (blur) mockBlurs.push(blur); }, [effect]); },
}));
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
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn(), put: jest.fn(), patch: jest.fn(), delete: jest.fn() } }));
let mockEvents: any[] = [];
let mockShifts: any[] = [];
jest.mock('@/hooks/queries', () => ({
  useShiftEvents: () => ({ data: mockEvents, isLoading: false }), useCompanyTimeZone: () => null, useLocationNames: () => ({ 9: 'Segunda Obra' }),
}));
jest.mock('@/hooks/useScheduleData', () => ({ useScheduleData: () => ({ isOnline: true, loading: false, error: null, shifts: mockShifts, refresh: jest.fn() }) }));

import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactElement } from 'react';
import { PersonSearch } from '@/components/planning';
import PlanWeekScreen from '@/app/(tabs)/plan-week';
import ShiftEditScreen from '@/app/(tabs)/shift-edit';
import TeamScreen from '@/app/(tabs)/team';
import TodayScreen from '@/app/(tabs)/dashboard';
import { apiClient } from '@/services/api-client';
import { useModeStore } from '@/store/modeStore';
import { useToastStore } from '@/hooks/useToast';
import { localDay, setDateLocale } from '@/utils/date.utils';
import { addDays, startOfWeek } from '@/utils/hours';

// A Sunday, so every day of the week on screen is still to come.
jest.useFakeTimers({
  now: new Date(2027, 2, 7, 9),
  doNotFake: ['setTimeout', 'setInterval', 'clearTimeout', 'clearInterval', 'setImmediate', 'clearImmediate', 'nextTick', 'queueMicrotask', 'requestAnimationFrame', 'cancelAnimationFrame', 'performance', 'hrtime'],
});

const api = apiClient as unknown as Record<'get' | 'post' | 'put' | 'delete', jest.Mock>;
const MANAGER = ['schedules.read', 'schedules.create', 'schedules.update', 'schedules.delete', 'locations.update'];
// The week the screens open: from Thursday on, the next one.
const week = addDays(startOfWeek(new Date()), new Date().getDay() >= 4 ? 7 : 0);
const at = (n: number) => localDay(addDays(week, n));
const shift = (scheduleId: number, personId: number, day: string, status = 'published', locationId = 1) =>
  ({ scheduleId, personId, status, startDate: `${day}T07:00:00Z`, endDate: `${day}T15:00:00Z`, location: { locationId, name: '145 Broome St' } });

let found: any[];
let conflicts: (draft: any) => any[];
let settings: { tellsNew: boolean; tellsChanges: boolean; publishesOnSave: boolean; firstDayOfWeek: string };
let saved: Record<number, any>;
let seats: any[];
let waiting: any[];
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
const press = async (label: string | RegExp) => { await act(async () => { fireEvent.press(screen.getAllByText(label)[0]); }); await settle(); await settle(); };

beforeEach(() => {
  jest.clearAllMocks();
  setDateLocale('es');
  mockParams = {};
  useModeStore.setState({ mode: 'assistant' });
  useToastStore.setState({ toasts: [] });
  found = [shift(1, 10, at(1), 'unpublished'), shift(2, 11, at(1))];
  conflicts = () => [];
  settings = { tellsNew: true, tellsChanges: true, publishesOnSave: false, firstDayOfWeek: 'Sunday' };
  saved = {};
  mockBlurs.length = 0;
  mockFocus.clear();
  seats = [{ locationId: 1, fixedSeats: false }];
  waiting = [];
  api.get.mockImplementation(async (url: string) => {
    if (url.includes('claims')) return { permissions: MANAGER };
    if (url.includes('replacement-requests/waiting')) return waiting;
    if (url.includes('schedules/search')) return found;
    if (url.includes('shift-planning')) return settings;
    if (url.includes('seat-rules')) return seats;
    if (url.includes('locations')) return [{ locationId: 1, name: '145 Broome St', status: 'Active' }];
    if (url.includes('people')) return [{ personId: 10, name: 'Ana Ruiz', status: 'Active' }, { personId: 11, name: 'Ben Ode', status: 'Active' }, { personId: 12, name: 'Cal Diaz', status: 'Active' }];
    const one = url.match(/schedules\/(\d+)$/);
    if (one) {
      const s = found.find((x) => x.scheduleId === Number(one[1]));
      return { ...s, locationId: s.location.locationId, areaId: 3, companyId: '1', name: 'Shift', ...saved[s.scheduleId] };
    }
    throw { statusCode: 404 };
  });
  api.post.mockImplementation(async (url: string, body: any) => {
    if (url.endsWith('shift-checks')) return { ...settings, shifts: body.shifts.map((d: any) => ({ ...d, conflicts: conflicts(d) })) };
    if (url.endsWith('candidates')) return [{ personId: 12, name: 'Cal Diaz', weekHours: 8, workedHere: true, conflicts: [] }];
    return {};
  });
  api.put.mockResolvedValue({});
  api.delete.mockResolvedValue({});
});

describe('publishing a week', () => {
  it('says what stands in the way and who is told before anything is sent', async () => {
    found = [shift(1, 10, at(1), 'unpublished'), shift(3, 12, at(2), 'unpublished')];
    conflicts = (d) => (d.personId === 12 ? [{ code: 'overlap', blocking: true }] : []);
    await show(<TeamScreen />);
    await press(/^Publicar 2/);

    expect(api.put).not.toHaveBeenCalled();
    expect(screen.getByText('A quién se avisa: Ana Ruiz, Cal Diaz')).toBeTruthy();
    expect(screen.getByText(/Tiene otro turno/)).toBeTruthy();
    expect(screen.queryByText(/queda en borrador/)).toBeNull();

    await press('Publicar sin avisar');
    expect(api.put).toHaveBeenCalledTimes(2);
    expect(api.put.mock.calls[0][0]).toBe('/api/companies/1/schedules/1');
    expect(api.put.mock.calls[0][1]).toMatchObject({ status: 'published', areaId: 3 });
    expect(api.put.mock.calls[0][2]).toEqual({ params: { acceptWarnings: true, tell: false } });
  });
});

describe('changing a shift', () => {
  it('asks who to tell before saving a published one', async () => {
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    await press('Buscar reemplazo');
    await press(/Cal Diaz/);
    await press('Revisar y guardar');

    expect(api.put).not.toHaveBeenCalled();
    expect(screen.getByText('A quién se avisa: Ben Ode, Cal Diaz')).toBeTruthy();
    await press('Guardar y avisar');
    expect(api.put.mock.calls[0][1]).toMatchObject({ personId: 12, locationId: 1, areaId: 3, startDate: `${at(1)}T07:00:00Z` });
    expect(api.put.mock.calls[0][2]).toEqual({ params: { acceptWarnings: true, tell: true } });
  });

  it('does not offer to remove a fixed seat of somebody who is away', async () => {
    mockParams = { id: '2' };
    seats = [{ locationId: 1, fixedSeats: true }];
    conflicts = (d) => (d.personId === 11 ? [{ code: 'away', blocking: false }] : []);
    await show(<ShiftEditScreen />);

    expect(screen.queryByText('Quitar turno')).toBeNull();
    expect(screen.getByText('Este puesto se debe cubrir. Da el turno a otra persona.')).toBeTruthy();
    // The assistant looks for somebody without being asked.
    expect(screen.getByText(/Cal Diaz/)).toBeTruthy();
  });

  it('removes a published shift only after saying who is told', async () => {
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    await press('Quitar turno');
    expect(api.delete).not.toHaveBeenCalled();
    await press('Quitar y avisar');
    expect(api.delete).toHaveBeenCalledWith('/api/companies/1/schedules/2', { params: { acceptWarnings: false, tell: true } });
  });

  it('saves a new shift as a draft with the usual hours of the site', async () => {
    mockParams = { day: at(3) };
    await show(<ShiftEditScreen />);
    await press(/Cal Diaz/);
    await press('Guardar');

    const created = api.post.mock.calls.find((c) => c[0] === '/api/companies/1/schedules')!;
    expect(created[1]).toMatchObject({ personId: 12, locationId: 1, startDate: `${at(3)}T07:00:00Z`, endDate: `${at(3)}T15:00:00Z`, status: 'unpublished' });
  });

  it('lists everybody to choose from by hand, and blocks what cannot be saved', async () => {
    useModeStore.setState({ mode: 'hand' });
    mockParams = { day: at(3) };
    conflicts = () => [{ code: 'rest', blocking: true, limit: 8 }];
    await show(<ShiftEditScreen />);
    await press('Ana Ruiz');

    expect(screen.getByText('Menos de 8 h de descanso desde el turno anterior')).toBeTruthy();
    await press('Guardar');
    expect(api.post.mock.calls.some((c) => c[0] === '/api/companies/1/schedules')).toBe(false);
  });
});

describe('copying last week', () => {
  it('leaves out who has something in the way and creates the rest as drafts', async () => {
    found = [shift(1, 10, at(-6)), shift(2, 11, at(-5))];
    conflicts = (d) => (d.personId === 11 ? [{ code: 'away', blocking: false }] : []);
    mockParams = { week: at(0) };
    await show(<PlanWeekScreen />);

    expect(screen.getByText(/Ese día tiene tiempo libre/)).toBeTruthy();
    await press('Crear 1 borrador');
    const created = api.post.mock.calls.filter((c) => c[0] === '/api/companies/1/schedules');
    expect(created.map((c) => [c[1].personId, c[1].startDate])).toEqual([[10, `${at(1)}T07:00:00Z`]]);
  });
});

const writes = () => api.put.mock.calls.map((c) => c[1]);

describe('what the review found', () => {
  it('keeps a choice on its own shift when the proposal changes under it', async () => {
    found = [shift(1, 10, at(-6)), shift(2, 11, at(-5))];
    mockParams = { week: at(0) };
    await show(<PlanWeekScreen />);
    await act(async () => { fireEvent.press(screen.getAllByText('Incluir')[1]); });
    // Somebody else gives Ana a shift that day meanwhile: her line goes, and Ben's stays left out.
    found = [...found, shift(9, 10, at(1))];
    await act(async () => { await client.invalidateQueries({ queryKey: ['plan-history'] }); });
    await settle();

    expect(screen.queryByText('Incluir')).toBeNull();
    expect(screen.getByText('Fuera')).toBeTruthy();
  });

  it('checks a big week in calls the server takes, with a person never split between them', async () => {
    found = Array.from({ length: 300 }, (_, i) => shift(i + 1, 100 + Math.floor(i / 3), at(1 + (i % 3)), 'unpublished'));
    await show(<TeamScreen />);
    await press(/^Publicar 3/);

    const calls = api.post.mock.calls.filter((c) => c[0].endsWith('shift-checks')).map((c) => c[1].shifts);
    expect(Math.max(...calls.map((c) => c.length))).toBeLessThanOrEqual(200);
    expect(screen.getByText('Se publicarán 300 turnos.')).toBeTruthy();
  });

  it('holds back a shift somebody changed after it was reviewed, and says what the button publishes', async () => {
    found = [shift(1, 10, at(1), 'unpublished'), shift(3, 12, at(2), 'unpublished')];
    saved = { 3: { personId: 11 } };
    await show(<TeamScreen />);
    await press(/^Publicar 2/);
    await press('Publicar 2 turnos en 145 Broome St y avisar');

    expect(writes()).toHaveLength(1);
    expect(screen.getByText(/1 cambió después de revisarlo/)).toBeTruthy();
  });

  it('stays and lists the shifts that could not be published, and why', async () => {
    found = [shift(1, 10, at(1), 'unpublished'), shift(3, 12, at(2), 'unpublished')];
    api.put.mockImplementation(async (url: string) => { if (url.endsWith('/3')) throw { statusCode: 409, code: 'seat_must_be_filled' }; });
    await show(<TeamScreen />);
    await press(/^Publicar 2/);
    await press(/^Publicar 2 turnos/);

    expect(screen.getByText('No se pudieron publicar')).toBeTruthy();
    expect(screen.getByText(/Cal Diaz.*Este puesto se debe cubrir/)).toBeTruthy();
  });

  it('stays on the proposal when a shift is not created and does not offer the created one again', async () => {
    found = [shift(1, 10, at(-6)), shift(2, 11, at(-5))];
    mockParams = { week: at(0) };
    api.post.mockImplementation(async (url: string, body: any) => {
      if (url.endsWith('shift-checks')) return { ...settings, shifts: body.shifts.map((d: any) => ({ ...d, conflicts: [] })) };
      if (url.endsWith('schedules') && body.personId === 11) throw { statusCode: 500 };
      return {};
    });
    await show(<PlanWeekScreen />);
    await press('Crear 2 borradores');

    expect(mockRouter.navigate).not.toHaveBeenCalled();
    expect(screen.getByText('No se pudieron crear')).toBeTruthy();
    expect(screen.getByText('Crear 1 borrador')).toBeTruthy();
  });

  it('sends only what the manager changed over what is saved now', async () => {
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    saved = { 2: { endDate: `${at(1)}T18:00:00Z`, description: 'Traer guantes' } };
    await press('Buscar reemplazo');
    await press(/Cal Diaz/);
    await press('Revisar y guardar');
    await press('Guardar y avisar');

    expect(writes()[0]).toMatchObject({ personId: 12, endDate: `${at(1)}T18:00:00Z`, description: 'Traer guantes' });
  });

  it('offers nothing to tell about when the company tells nobody of a removal', async () => {
    settings = { ...settings, tellsChanges: false };
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    await press('Quitar turno');

    expect(screen.queryByText('Quitar y avisar')).toBeNull();
    expect(screen.getByText(/no se avisa a nadie/)).toBeTruthy();
  });

  it('says publish, not save, when saving publishes', async () => {
    settings = { ...settings, publishesOnSave: true };
    mockParams = { day: at(3) };
    await show(<ShiftEditScreen />);
    await press(/Cal Diaz/);
    await press('Revisar y publicar');

    expect(screen.getByText('Publicar y avisar')).toBeTruthy();
  });

  it('starts afresh on the next visit', async () => {
    mockParams = { day: at(3) };
    await show(<ShiftEditScreen />);
    await press(/Cal Diaz/);
    await act(async () => { mockBlurs.forEach((blur) => blur()); });
    await settle();

    expect(screen.queryByText('Cal Diaz', { exact: true })).toBeTruthy();
    fireEvent.press(screen.getByText('Guardar'));
    expect(api.post.mock.calls.some((c) => c[0] === '/api/companies/1/schedules')).toBe(false);
  });

  it('leaves a shift of several days alone', async () => {
    found = [{ ...shift(2, 11, at(1)), endDate: `${at(3)}T15:00:00Z` }];
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);

    expect(screen.getByText('Este turno dura varios días: cámbialo en la web.')).toBeTruthy();
    expect(screen.queryByText('Quitar turno')).toBeNull();
  });

  it('gives an ended shift to who worked it, or voids it, and nothing else', async () => {
    found = [shift(1, 10, at(-3))];
    mockParams = { id: '1' };
    await show(<ShiftEditScreen />);

    expect(screen.getByText('Este turno ya terminó. Puedes dárselo a quien lo trabajó o anularlo.')).toBeTruthy();
    expect(screen.queryByText('Quitar turno')).toBeNull();
    expect(screen.queryByText('Obra')).toBeNull();
    await press('Anular turno');
    await press('Anular sin avisar');
    expect(api.post).toHaveBeenCalledWith('/api/companies/1/schedules/1/void', {}, { params: { tell: false } });
    expect(api.delete).not.toHaveBeenCalled();
  });

  it('removes a draft of a past week', async () => {
    found = [shift(1, 10, at(-6), 'unpublished')];
    await show(<TeamScreen />);
    await act(async () => { fireEvent.press(screen.getByLabelText('Semana anterior')); });
    await settle();
    await press(/^lun/i);
    await press('Ana Ruiz');
    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(tabs)/shift-edit', params: { id: 1 } });
    expect(screen.queryByText(/^Publicar/)).toBeNull();
    expect(screen.queryByText('Añadir turno')).toBeNull();

    mockParams = { id: '1' };
    await show(<ShiftEditScreen />);
    await press('Quitar turno');
    await press('Quitar');
    expect(api.delete).toHaveBeenCalledWith('/api/companies/1/schedules/1', { params: { acceptWarnings: false, tell: true } });
  });

  it('offers a shift for the rest of one that is under way', async () => {
    jest.setSystemTime(new Date(2027, 2, 8, 11, 2));
    found = [shift(2, 11, '2027-03-08')];
    seats = [{ locationId: 1, fixedSeats: true }];
    conflicts = (d) => (d.personId === 11 ? [{ code: 'away', blocking: false }] : []);
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    expect(screen.getByText(/cambia la hora final/)).toBeTruthy();
    expect(screen.queryByText(/Este puesto se debe cubrir/)).toBeNull();
    await press('Añadir un turno para el resto');

    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(tabs)/shift-edit', params: { day: '2027-03-08', site: 1, from: '11:00', to: '15:00' } });
    mockParams = { day: '2027-03-08', site: '1', from: '11:00', to: '15:00' };
    await show(<ShiftEditScreen />);
    expect(screen.getByText('Desde: 11:00 a. m.')).toBeTruthy();
    expect(screen.getByText('Hasta: 3:00 p. m.')).toBeTruthy();
    jest.setSystemTime(new Date(2027, 2, 7, 9));
  });

  it('says so when a shift starts and ends at the same time', async () => {
    useModeStore.setState({ mode: 'hand' });
    mockParams = { day: at(3), from: '07:00', to: '07:00' };
    await show(<ShiftEditScreen />);
    await press('Ana Ruiz');

    expect(screen.getByText('El turno empieza y termina a la misma hora.')).toBeTruthy();
    await press('Guardar');
    expect(api.post.mock.calls.some((c) => c[0] === '/api/companies/1/schedules')).toBe(false);
  });

  it('says publish, and nothing about waiting, where saving publishes and nobody is told', async () => {
    settings = { ...settings, publishesOnSave: true, tellsNew: false };
    found = [shift(1, 10, at(-6))];
    mockParams = { week: at(0) };
    await show(<PlanWeekScreen />);

    expect(screen.getByText('Publicar 1 turno en 145 Broome St')).toBeTruthy();
    expect(screen.queryByText(/hasta que publiques/)).toBeNull();
  });

  it('shows a published shift of somebody who cannot come as needing somebody', async () => {
    conflicts = (d) => (d.personId === 11 ? [{ code: 'away', blocking: false }] : []);
    await show(<TeamScreen />);

    expect(screen.getByText('Falta quien cubra: Ben Ode')).toBeTruthy();
  });

  it('takes the week from the company', async () => {
    settings = { ...settings, firstDayOfWeek: 'Monday' };
    await show(<TeamScreen />);

    // Sunday the 7th: the last day of a week that starts on Monday, so the next one is prepared.
    expect(screen.getByText(/lun 8 mar/)).toBeTruthy();
  });

  it('writes hours the way the language does', async () => {
    api.post.mockImplementation(async (url: string, body: any) =>
      url.endsWith('candidates') ? [{ personId: 12, name: 'Cal Diaz', weekHours: 37.5, workedHere: false, conflicts: [] }]
        : { ...settings, shifts: body.shifts.map((d: any) => ({ ...d, conflicts: [] })) });
    mockParams = { day: at(3) };
    await show(<ShiftEditScreen />);

    expect(screen.getByText('37,5 h esa semana')).toBeTruthy();
    expect(screen.getByText('Desde: 7:00 a. m.')).toBeTruthy();
  });

  it('finds by hand somebody who is not among those proposed', async () => {
    mockParams = { day: at(3) };
    await show(<ShiftEditScreen />);
    await act(async () => { fireEvent.changeText(screen.getByLabelText('Buscar a otra persona'), 'ben'); });
    await press('Ben Ode');
    await press('Guardar');

    expect(api.post.mock.calls.find((c) => c[0] === '/api/companies/1/schedules')![1]).toMatchObject({ personId: 11 });
  });

  it('asks before changing the seat rule of a whole site', async () => {
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    await act(async () => { fireEvent.press(screen.getByLabelText('Cambiar la regla de puestos de 145 Broome St')); });
    expect(api.put).not.toHaveBeenCalled();
    await press('Sí, puestos fijos');

    expect(api.put).toHaveBeenCalledWith('/api/companies/1/seat-rules/1', { fixedSeats: true });
  });

  it('creates once however many times the button is pressed', async () => {
    found = [shift(1, 10, at(-6))];
    mockParams = { week: at(0) };
    await show(<PlanWeekScreen />);
    const button = screen.getByText('Crear 1 borrador');
    await act(async () => { fireEvent.press(button); fireEvent.press(button); });
    await settle();
    await settle();

    expect(api.post.mock.calls.filter((c) => c[0] === '/api/companies/1/schedules')).toHaveLength(1);
  });
});

describe('the assistant on Today', () => {
  const away = (d: any) => (d.personId === 11 ? [{ code: 'away', blocking: false }] : []);

  it('proposes who covers a shift, says why and who is told, and waits for the tap', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    await show(<TodayScreen />);

    expect(screen.getByText(/^Cubrir a Ben Ode/)).toBeTruthy();
    expect(screen.getByText('Ese día tiene tiempo libre o está de baja')).toBeTruthy();
    expect(screen.getByText('Propongo a Cal Diaz: ya trabajó aquí · 8 h esa semana')).toBeTruthy();
    expect(screen.getByText('A quién se avisa: Ben Ode, Cal Diaz')).toBeTruthy();
    expect(api.put).not.toHaveBeenCalled();

    await press('Dar el turno a Cal Diaz y avisar');
    expect(api.put.mock.calls[0][0]).toBe('/api/companies/1/schedules/2');
    expect(api.put.mock.calls[0][1]).toMatchObject({ personId: 12, status: 'published' });
    expect(api.put.mock.calls[0][2]).toEqual({ params: { acceptWarnings: false, tell: true } });
  });

  it('says on the card who was asked and keeps the proposal one tap', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    const get = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => {
      if (url.includes('claims')) return { permissions: [...MANAGER, 'replacement-requests.read', 'replacement-requests.create', 'replacement-requests.update'] };
      if (url.includes('replacement-requests/shift/2')) return { requestId: 9, status: 'Open', offers: [{ personId: 10, name: 'Ana Ruiz', answer: 'declined' }] };
      return get(url);
    });
    await show(<TodayScreen />);
    expect(screen.getByText('Ana Ruiz: No puede')).toBeTruthy();
    expect(screen.getByText('Dar el turno a Cal Diaz y avisar')).toBeTruthy();
    await press('Ver respuestas');
    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(tabs)/shift-edit', params: { id: 2 } });
  });

  it('says on the card why a yes needs the manager', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    const get = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => {
      if (url.includes('claims')) return { permissions: [...MANAGER, 'replacement-requests.read'] };
      if (url.includes('replacement-requests/shift/2')) return { requestId: 9, status: 'Open', offers: [{ personId: 12, name: 'Cal Diaz', answer: 'asked', why: [{ code: 'weekly_max', blocking: false, hours: 45.5, limit: 40 }] }] };
      return get(url);
    });
    await show(<TodayScreen />);
    expect(screen.getByText(/Cal Diaz: Dijo que sí: falta tu confirmación · .*45,5/)).toBeTruthy();
  });

  it('does not propose somebody who already said no', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    const get = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => {
      if (url.includes('claims')) return { permissions: [...MANAGER, 'replacement-requests.read'] };
      if (url.includes('replacement-requests/shift/2')) return { requestId: 9, status: 'Open', offers: [{ personId: 12, name: 'Cal Diaz', answer: 'declined' }] };
      return get(url);
    });
    await show(<TodayScreen />);
    expect(screen.getByText('Cal Diaz: No puede')).toBeTruthy();
    expect(screen.queryByText('Dar el turno a Cal Diaz y avisar')).toBeNull();
  });

  it('does not mark as proposed, on the shift, somebody who already said no', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    const get = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => {
      if (url.includes('claims')) return { permissions: [...MANAGER, 'replacement-requests.read'] };
      if (url.includes('replacement-requests/shift/2')) return { requestId: 9, status: 'Open', offers: [{ personId: 12, name: 'Cal Diaz', answer: 'declined' }] };
      return get(url);
    });
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    expect(screen.getByText('No puede')).toBeTruthy();
    expect(screen.queryByText('Propuesta')).toBeNull();
  });

  it('can give the shift without telling, or leave the choice to the person', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    await show(<TodayScreen />);
    await press('Elegir a otra persona');
    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(tabs)/shift-edit', params: { id: 2 } });

    await press('Dar sin avisar');
    expect(api.put.mock.calls[0][2]).toEqual({ params: { acceptWarnings: false, tell: false } });
  });

  it('changes nothing when the shift is no longer the one on the card', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    await show(<TodayScreen />);
    saved[2] = { personId: 10 };

    await press('Dar el turno a Cal Diaz y avisar');
    expect(api.put).not.toHaveBeenCalled();
    expect(useToastStore.getState().toasts.map((x) => x.message)).toContain('El turno cambió. No se guardó nada: míralo otra vez.');
  });

  it('prepares next week from this one, late in the week, and only opens it to be reviewed', async () => {
    jest.setSystemTime(new Date(2027, 2, 11, 9));
    found = [shift(1, 10, at(1)), shift(2, 11, at(2))];
    conflicts = (d) => (d.start > at(7) ? away(d) : []);
    await show(<TodayScreen />);

    expect(screen.getByText(/^Puedo preparar la próxima semana: 2 turnos/)).toBeTruthy();
    expect(screen.getByText('Con algo en medio: Ben Ode')).toBeTruthy();
    await press('Revisar la semana');
    expect(mockRouter.navigate).toHaveBeenCalledWith({ pathname: '/(tabs)/plan-week', params: { week: at(7) } });
    expect(api.post.mock.calls.some((c) => c[0] === '/api/companies/1/schedules')).toBe(false);
    jest.setSystemTime(new Date(2027, 2, 7, 9));
  });

  it('proposes nothing by hand', async () => {
    useModeStore.setState({ mode: 'hand' });
    found = [shift(2, 11, at(1))];
    conflicts = away;
    await show(<TodayScreen />);
    expect(screen.queryByText(/^Cubrir a/)).toBeNull();
    expect(api.post).not.toHaveBeenCalled();
  });

  it('proposes a replacement in the week, taken only when the person says so', async () => {
    found = [shift(2, 11, at(-6))];
    conflicts = away;
    mockParams = { week: at(0) };
    await show(<PlanWeekScreen />);

    expect(screen.getByText('Propongo a Cal Diaz: ya trabajó aquí · 8 h esa semana')).toBeTruthy();
    expect(screen.queryByText(/· Cal Diaz$/)).toBeNull();
    await press('Poner a Cal Diaz');
    expect(screen.getByText(/· Cal Diaz$/)).toBeTruthy();
    await press('Crear 1 borrador');
    const created = api.post.mock.calls.filter((c) => c[0] === '/api/companies/1/schedules');
    expect(created.map((c) => c[1].personId)).toEqual([12]);
  });

  describe('when the role is limited to some sites', () => {
    // Their own shifts elsewhere are readable, and the server refuses a check or a plan that names that site.
    const limitTo = (...siteIds: number[]) => {
      const real = api.get.getMockImplementation()!;
      api.get.mockImplementation(async (url: string) => (url.includes('users/me/sites') ? { limited: true, siteIds, askNames: [] } : real(url)));
    };
    const asked = () => api.post.mock.calls.filter((c) => c[0].endsWith('shift-checks')).flatMap((c) => c[1].shifts.map((d: any) => d.locationId));
    const away = (d: any) => (d.personId === 11 || d.personId === 5 ? [{ code: 'away', blocking: false }] : []);

    it('proposes cover only at their sites', async () => {
      limitTo(1);
      found = [shift(2, 11, at(1)), shift(3, 5, at(2), 'published', 2)];
      conflicts = away;
      await show(<TodayScreen />);

      expect(screen.getByText(/^Cubrir a Ben Ode/)).toBeTruthy();
      expect(screen.getByText('1 decisión te espera')).toBeTruthy();
      expect(asked()).not.toContain(2);
    });

    it('prepares next week only from their sites', async () => {
      jest.setSystemTime(new Date(2027, 2, 11, 9));
      limitTo(1);
      // Their own shift already next week, elsewhere, does not count as that week being done.
      found = [shift(1, 10, at(1)), shift(2, 5, at(2), 'published', 2), shift(3, 5, at(8), 'published', 2)];
      conflicts = () => [];
      await show(<TodayScreen />);

      expect(screen.getByText(/^Puedo preparar la próxima semana: 1 turno/)).toBeTruthy();
      expect(asked()).not.toContain(2);
      jest.setSystemTime(new Date(2027, 2, 7, 9));
    });

    it('says where somebody new comes from when the search finds nobody', async () => {
      limitTo(1);
      await show(<PersonSearch people={[{ personId: 11, name: 'Ben Ode' }]} onPick={jest.fn()} />);
      await act(async () => { fireEvent.changeText(screen.getByLabelText('Buscar a otra persona'), 'zoe'); });

      await waitFor(() => expect(screen.getByText(/Pide a la oficina que le ponga su primer turno aquí\./)).toBeTruthy());
    });

    it('copies only their sites into the proposed week', async () => {
      limitTo(1);
      found = [shift(1, 10, at(-6)), shift(2, 5, at(-5), 'published', 2)];
      conflicts = () => [];
      mockParams = { week: at(0) };
      await show(<PlanWeekScreen />);

      expect(screen.getByText('Crear 1 borrador')).toBeTruthy();
      expect(asked()).not.toContain(2);
    });
  });

  const posts = (end: string) => api.post.mock.calls.filter((c) => c[0].endsWith(end)).length;
  const cal = { personId: 12, name: 'Cal Diaz', weekHours: 8, workedHere: true, conflicts: [] };
  const toasts = () => useToastStore.getState().toasts.map((x) => x.message);
  const answer = (end: string, make: (body: any) => any) => {
    const real = api.post.getMockImplementation()!;
    api.post.mockImplementation(async (url: string, body: any) => (url.endsWith(end) ? make(body) : real(url, body)));
  };
  const thursday = () => jest.setSystemTime(new Date(2027, 2, 11, 9));
  afterEach(() => jest.setSystemTime(new Date(2027, 2, 7, 9)));

  it('checks the proposed person again before saving, says why it stopped and proposes the next one', async () => {
    found = [shift(2, 11, at(1))];
    let taken = false;
    conflicts = (d) => (d.personId === 11 || (taken && d.personId === 12) ? [{ code: 'away', blocking: false }] : []);
    answer('candidates', () => (taken ? [{ ...cal, personId: 13, name: 'Dee Paz' }] : [cal]));
    await show(<TodayScreen />);
    taken = true;

    await press('Dar el turno a Cal Diaz y avisar');
    expect(api.put).not.toHaveBeenCalled();
    expect(toasts()).toEqual(['Cal Diaz ya no puede: Ese día tiene tiempo libre o está de baja. No se guardó nada.']);
    expect(screen.getByText(/^Propongo a Dee Paz/)).toBeTruthy();
  });

  it.each(['void', 'unpublished'])('says it changed when the shift is %s meanwhile', async (status) => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    await show(<TodayScreen />);
    saved[2] = { status };

    await press('Dar el turno a Cal Diaz y avisar');
    expect(api.put).not.toHaveBeenCalled();
    expect(toasts()).toEqual(['El turno cambió. No se guardó nada: míralo otra vez.']);
  });

  it('shows the fourth uncovered shift too, and looks for people only for the card on screen', async () => {
    found = [4, 2, 1, 3].map((n) => shift(n, 11, at(n)));
    conflicts = away;
    await show(<TodayScreen />);
    expect(posts('candidates')).toBe(1);
    expect(screen.getByText('4 decisiones te esperan')).toBeTruthy();
    for (let i = 0; i < 3; i++) await press('Ahora no');
    expect(screen.getByText(new RegExp(`^Cubrir a Ben Ode`))).toBeTruthy();
    expect(screen.getByText('Propongo a Cal Diaz: ya trabajó aquí · 8 h esa semana')).toBeTruthy();
    expect(posts('candidates')).toBe(4);
  });

  it('checks cover once per visit, and again only when the shifts changed', async () => {
    found = [shift(2, 11, at(1))];
    conflicts = away;
    await show(<TodayScreen />);
    expect(posts('shift-checks')).toBe(1);

    // What a push or another write does.
    await act(async () => { await client.invalidateQueries(); });
    await settle();
    expect([posts('shift-checks'), posts('candidates')]).toEqual([1, 1]);

    found = [shift(2, 11, at(2))];
    await act(async () => { await client.invalidateQueries(); });
    await settle(); await settle();
    expect(posts('shift-checks')).toBe(2);

    await act(async () => { mockFocus.forEach((focus) => focus()); });
    await settle(); await settle();
    expect(posts('shift-checks')).toBe(3);
  });

  it('counts "already started" with the clock of the site', async () => {
    found = [{ ...shift(2, 11, localDay()), startDate: `${localDay()}T12:00:00Z` }];
    conflicts = away;
    const real = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => (url.includes('locations')
      ? [{ locationId: 1, name: '145 Broome St', status: 'Active', timeZone: 'Pacific/Kiritimati' }] : real(url)));
    await show(<TodayScreen />);
    expect(screen.queryByText(/^Cubrir a/)).toBeNull();
  });

  it('shows no week card when the company\'s week could not be read', async () => {
    thursday();
    found = [shift(1, 10, at(1))];
    const real = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => { if (url.includes('shift-planning')) throw { statusCode: 500 }; return real(url); });
    await show(<TodayScreen />);
    expect(screen.queryByText(/^Puedo preparar/)).toBeNull();
    expect(screen.getByText('No pude leer todo. Tira hacia abajo para intentarlo otra vez.')).toBeTruthy();
  });

  it('says so when the shifts could not be read, also beside other cards', async () => {
    const real = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => { if (url.includes('schedules/search')) throw { statusCode: 500 }; return real(url); });
    await show(<TodayScreen />);
    expect(screen.getByText('No pude leer todo. Tira hacia abajo para intentarlo otra vez.')).toBeTruthy();
  });

  it('does not bring back a week the company does not work', async () => {
    thursday();
    const storage = require('@react-native-async-storage/async-storage');
    const kept = new Map<string, string>();
    storage.getItem.mockImplementation(async (key: string) => kept.get(key) ?? null);
    storage.setItem.mockImplementation(async (key: string, value: string) => { kept.set(key, value); });
    found = [shift(1, 10, at(1))];
    await show(<TodayScreen />);
    await press('No trabajamos esa semana');
    expect(screen.queryByText(/^Puedo preparar/)).toBeNull();

    screen.unmount();
    await show(<TodayScreen />);
    expect(screen.queryByText(/^Puedo preparar/)).toBeNull();
    storage.getItem.mockResolvedValue(null);
  });

  it('asks for people only for the first held lines of a week', async () => {
    found = [-6, -5, -4, -3, -2].map((n, i) => shift(i + 1, 11, at(n)));
    conflicts = away;
    mockParams = { week: at(0) };
    await show(<PlanWeekScreen />);
    expect(posts('candidates')).toBe(3);
    expect(screen.getAllByText('Buscar reemplazo').length).toBe(5);
  });

  const dee = { ...cal, personId: 13, name: 'Dee Paz', weekHours: 0 };
  /** Two held lines of Ben, and what the check of the whole proposal says once somebody has two of them. */
  const twoHeld = (people: any[], together: (draft: any, all: any[]) => any[] = () => []) => {
    found = [shift(1, 11, at(-5)), shift(2, 11, at(-2))];
    conflicts = away;
    const real = api.post.getMockImplementation()!;
    api.post.mockImplementation(async (url: string, body: any) => {
      if (url.endsWith('candidates')) return people;
      const out: any = await real(url, body);
      if (url.endsWith('shift-checks')) {
        out.shifts = out.shifts.map((c: any, i: number) => ({ ...c, conflicts: [...c.conflicts, ...together(body.shifts[i], body.shifts)] }));
      }
      return out;
    });
    mockParams = { week: at(0) };
  };
  const overtime = (d: any, all: any[]) => (d.personId === 12 && all.filter((x) => x.personId === 12).length > 1
    ? [{ code: 'overtime', blocking: false, hours: 24, limit: 20 }] : []);
  const suggestions = () => screen.queryAllByText(/^Propongo a/).map((x) => [x.props.children].flat().join(''));
  const NOBODY = 'Nadie está libre sin problemas ese día.';

  it('adds the hours already given in the proposal to the next suggestion', async () => {
    twoHeld([cal]);
    await show(<PlanWeekScreen />);
    await settle();
    expect(suggestions()).toEqual([expect.stringMatching(/Cal Diaz.* 8 h/), expect.stringMatching(/Cal Diaz.* 16 h/)]);
  });

  it('takes the next free person when the whole proposal gives one a conflict', async () => {
    twoHeld([cal, dee], overtime);
    await show(<PlanWeekScreen />);
    await settle(); await settle();
    expect(suggestions()).toEqual([expect.stringMatching(/Cal Diaz/), expect.stringMatching(/Dee Paz/)]);
    expect(screen.queryByText(NOBODY)).toBeNull();
  });

  it('says nobody is free rather than suggest overtime, which can still be chosen by hand', async () => {
    twoHeld([cal], overtime);
    await show(<PlanWeekScreen />);
    await settle(); await settle();
    expect(suggestions()).toEqual([expect.stringMatching(/Cal Diaz/)]);
    expect(screen.getAllByText(NOBODY)).toHaveLength(1);

    await act(async () => { fireEvent.press(screen.getAllByText('Buscar reemplazo')[1]); });
    await settle(); await settle();
    expect(screen.getByText(/24 h esa semana: las horas extra empiezan en 20/)).toBeTruthy();
  });

  it('drops a suggestion that breaks another line of that person, and tries each only once', async () => {
    // Only the line Cal already has is flagged, as with a short rest before it.
    twoHeld([cal], (d, all) => (d.personId === 12 && d.start.startsWith(at(3))
      && all.filter((x) => x.personId === 12).length > 1 ? [{ code: 'rest', blocking: false, hours: 8, limit: 10 }] : []));
    found = [shift(1, 11, at(-5)), shift(3, 12, at(-4))];
    await show(<PlanWeekScreen />);
    await settle(); await settle(); await settle();
    expect(suggestions()).toEqual([]);
    expect(screen.getByText(NOBODY)).toBeTruthy();
    expect(posts('shift-checks')).toBeLessThanOrEqual(4);
  });
});

describe('a yes that waits for the manager', () => {
  const yes = (more: object = {}) => ({
    shiftId: 2, requestId: 9, personId: 12, name: 'Cal Diaz', start: `${at(1)}T07:00:00Z`, end: `${at(1)}T15:00:00Z`, isRest: false,
    locationName: '145 Broome St', holderName: 'Ben Ode', version: 'v1', why: [{ code: 'weekly_max', blocking: false, hours: 45.5, limit: 40 }], ...more,
  });
  const accepts = () => api.post.mock.calls.filter((c) => c[0].endsWith('/accept'));

  it('is a card on Today, with who, which shift, whose and why', async () => {
    waiting = [yes()];
    await show(<TodayScreen />);
    expect(screen.getByText(/^Cal Diaz dijo que sí:/)).toBeTruthy();
    expect(screen.getByText(/145 Broome St, 7:00 a. m. a 3:00 p. m./)).toBeTruthy();
    expect(screen.getByText('Es el turno de Ben Ode')).toBeTruthy();
    expect(screen.getByText(/45,5 h esa semana/)).toBeTruthy();
    expect(screen.getByText('Confirmar')).toBeTruthy();
    expect(screen.queryByText('Nada te espera')).toBeNull();
    await press('Ver turno');
    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(tabs)/shift-edit', params: { id: 2 } });
  });

  it('is confirmed with what was shown, and leaves the list', async () => {
    waiting = [yes()];
    api.post.mockImplementation(async (url: string, body: any) => {
      if (url.endsWith('shift-checks')) return { ...settings, shifts: body.shifts.map((d: any) => ({ ...d, conflicts: [] })) };
      waiting = [];
      return {};
    });
    await show(<TodayScreen />);
    await press('Confirmar');
    expect(accepts()).toEqual([['/api/companies/1/replacement-requests/9/accept', { personId: 12, acceptWarnings: true, version: 'v1' }]]);
    expect(useToastStore.getState().toasts.map((x) => x.message)).toEqual(['Cal Diaz tiene el turno.']);
    expect(screen.queryByText(/dijo que sí/)).toBeNull();
    expect(screen.getByText('Nada te espera')).toBeTruthy();
  });

  it.each([
    ['the shift changed', { version: 'v2' }],
    ['another rule stands in the way', { why: [{ code: 'away', blocking: false }] }],
  ])('is not confirmed unseen when %s since it was read', async (_, change) => {
    waiting = [yes()];
    await show(<TodayScreen />);
    waiting = [yes(change)];
    await press('Confirmar');
    expect(accepts()).toEqual([]);
    expect(useToastStore.getState().toasts.map((x) => x.message)).toEqual(['El turno cambió. No se guardó nada: míralo otra vez.']);
  });

  it('is not also a card to cover the same shift', async () => {
    waiting = [yes()];
    conflicts = (d) => (d.personId === 11 ? [{ code: 'away', blocking: false }] : []);
    await show(<TodayScreen />);
    expect(screen.getByText('Confirmar')).toBeTruthy();
    expect(screen.queryByText(/^Cubrir a/)).toBeNull();
    expect(screen.getByText('1 decisión te espera')).toBeTruthy();
  });

  it('is a row by hand that opens the soonest shift', async () => {
    useModeStore.setState({ mode: 'hand' });
    waiting = [yes(), yes({ shiftId: 3, requestId: 10, personId: 10, name: 'Ana Ruiz' })];
    await show(<TodayScreen />);
    expect(screen.getByText('2')).toBeTruthy();
    await press('Turnos por confirmar');
    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(tabs)/shift-edit', params: { id: 2 } });
  });

  it('says by hand that nothing is pending only when it could be read', async () => {
    useModeStore.setState({ mode: 'hand' });
    await show(<TodayScreen />);
    expect(screen.getByText('Turnos por confirmar')).toBeTruthy();
    expect(screen.getByText('Nada pendiente')).toBeTruthy();
  });

  it.each(['assistant', 'hand'] as const)('does not say nothing waits when it cannot be read (%s)', async (mode) => {
    useModeStore.setState({ mode });
    const get = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => {
      if (url.includes('replacement-requests/waiting')) throw { statusCode: 500 };
      // Read, so that the only thing that could not be is what waits.
      if (url.includes('safety') || url.includes('bulletin')) return [];
      return get(url);
    });
    await show(<TodayScreen />);
    expect(screen.queryByText('Nada te espera')).toBeNull();
    expect(screen.queryByText('Nada pendiente')).toBeNull();
    expect(screen.getByText(mode === 'hand' ? 'No se pudo leer' : 'Tus decisiones no cargaron')).toBeTruthy();
  });

  it('is not asked for by somebody who cannot confirm it', async () => {
    useModeStore.setState({ mode: 'hand' });
    const get = api.get.getMockImplementation()!;
    api.get.mockImplementation(async (url: string) => (url.includes('claims') ? { permissions: ['schedules.read', 'timeoff-requests.approve', 'timeoff-requests.read'] } : get(url)));
    await show(<TodayScreen />);
    expect(screen.queryByText('Turnos por confirmar')).toBeNull();
    expect(api.get.mock.calls.filter((c) => c[0].includes('replacement-requests/waiting'))).toEqual([]);
  });
});
