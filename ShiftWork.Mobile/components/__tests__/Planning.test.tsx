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
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn(), put: jest.fn(), patch: jest.fn(), delete: jest.fn() } }));
let mockEvents: any[] = [];
let mockShifts: any[] = [];
jest.mock('@/hooks/queries', () => ({
  useShiftEvents: () => ({ data: mockEvents, isLoading: false }), useCompanyTimeZone: () => null, useLocationNames: () => ({ 9: 'Segunda Obra' }),
}));
jest.mock('@/hooks/useScheduleData', () => ({ useScheduleData: () => ({ isOnline: true, loading: false, error: null, shifts: mockShifts, refresh: jest.fn() }) }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactElement } from 'react';
import PlanWeekScreen from '@/app/(tabs)/plan-week';
import ShiftEditScreen from '@/app/(tabs)/shift-edit';
import TeamScreen from '@/app/(tabs)/team';
import { apiClient } from '@/services/api-client';
import { useModeStore } from '@/store/modeStore';
import { useToastStore } from '@/hooks/useToast';
import { localDay, setDateLocale } from '@/utils/date.utils';
import { addDays, startOfWeek } from '@/utils/hours';

const api = apiClient as unknown as Record<'get' | 'post' | 'put' | 'delete', jest.Mock>;
const MANAGER = ['schedules.read', 'schedules.create', 'schedules.update', 'schedules.delete', 'locations.update'];
// The week the screens open: from Thursday on, the next one.
const week = addDays(startOfWeek(new Date()), new Date().getDay() >= 4 ? 7 : 0);
const at = (n: number) => localDay(addDays(week, n));
const shift = (scheduleId: number, personId: number, day: string, status = 'published', locationId = 1) =>
  ({ scheduleId, personId, status, startDate: `${day}T07:00:00Z`, endDate: `${day}T15:00:00Z`, location: { locationId, name: '145 Broome St' } });

let found: any[];
let conflicts: (draft: any) => any[];
let settings: { tellsPeople: boolean; publishesOnSave: boolean };
let seats: any[];
let client: QueryClient;
const settle = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const show = async (el: ReactElement) => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity }, mutations: { gcTime: Infinity } } });
  render(<QueryClientProvider client={client}>{el}</QueryClientProvider>);
  await settle();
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
  settings = { tellsPeople: true, publishesOnSave: false };
  seats = [{ locationId: 1, fixedSeats: false }];
  api.get.mockImplementation(async (url: string) => {
    if (url.includes('claims')) return { permissions: MANAGER };
    if (url.includes('schedules/search')) return found;
    if (url.includes('seat-rules')) return seats;
    if (url.includes('locations')) return [{ locationId: 1, name: '145 Broome St', status: 'Active' }];
    if (url.includes('people')) return [{ personId: 10, name: 'Ana Ruiz', status: 'Active' }, { personId: 11, name: 'Ben Ode', status: 'Active' }, { personId: 12, name: 'Cal Diaz', status: 'Active' }];
    const one = url.match(/schedules\/(\d+)$/);
    if (one) {
      const s = found.find((x) => x.scheduleId === Number(one[1]));
      return { ...s, locationId: s.location.locationId, areaId: 3, companyId: '1', name: 'Shift' };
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
    expect(screen.getByText('A quién se avisa: Ana Ruiz')).toBeTruthy();
    expect(screen.getByText(/Tiene otro turno/)).toBeTruthy();
    expect(screen.getByText('1 queda en borrador hasta que se arregle.')).toBeTruthy();

    await press('Publicar sin avisar');
    expect(api.put).toHaveBeenCalledTimes(1);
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

    expect(screen.getByText(/Ese día tiene permiso/)).toBeTruthy();
    await press('Crear 1 borrador');
    const created = api.post.mock.calls.filter((c) => c[0] === '/api/companies/1/schedules');
    expect(created.map((c) => [c[1].personId, c[1].startDate])).toEqual([[10, `${at(1)}T07:00:00Z`]]);
  });
});
