let mockParams: any = {};
const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => mockParams, useFocusEffect: () => {} }));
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
let mockEvents: any[] = [];
let mockShifts: any[] = [];
jest.mock('@/hooks/queries', () => ({
  useShiftEvents: () => ({ data: mockEvents, isLoading: false }), useCompanyTimeZone: () => null, useLocationNames: () => ({ 9: 'Segunda Obra' }),
}));
jest.mock('@/hooks/useScheduleData', () => ({ useScheduleData: () => ({ isOnline: true, loading: false, error: null, shifts: mockShifts, refresh: jest.fn() }) }));

import { act, fireEvent, render, screen, waitFor } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactElement } from 'react';
import ApprovalsScreen from '@/app/(tabs)/approvals';
import AskScreen from '@/app/(tabs)/ask';
import TodayScreen from '@/app/(tabs)/dashboard';
import ScheduleScreen from '@/app/(tabs)/schedule';
import TeamScreen from '@/app/(tabs)/team';
import { apiClient } from '@/services/api-client';
import { useModeStore } from '@/store/modeStore';
import { useToastStore } from '@/hooks/useToast';
import { localDay, setDateLocale } from '@/utils/date.utils';
import { addDays, startOfWeek } from '@/utils/hours';

const api = apiClient as unknown as Record<'get' | 'post' | 'put' | 'patch', jest.Mock>;
const MANAGER = ['timeoff-requests.approve', 'timeoff-requests.read', 'shift-summary-approvals.update', 'schedule-shift-summaries.read', 'schedules.update'];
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
const press = async (label: string | RegExp) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };

const myWeek = (worked: number) => {
  const period = { start: localDay(addDays(new Date(), -3)), end: localDay(addDays(new Date(), 3)), worked, approved: 8.5, waiting: worked - 8.5, regular: worked, overtime: 0, days: [] };
  return { employeeNumber: null, week: period, current: period, previous: period };
};

beforeEach(() => {
  jest.clearAllMocks();
  setDateLocale('es');
  mockParams = {}; mockEvents = []; mockShifts = [];
  useModeStore.setState({ mode: 'assistant' });
  useToastStore.setState({ toasts: [] });
  answers = { claims: { permissions: [] }, 'bulletins/unread': [], 'safety/pending': [], 'pto/balance': { balance: 40 } };
  api.get.mockImplementation(async (url: string) => {
    const key = Object.keys(answers).find((k) => url.includes(k));
    if (!key || answers[key] instanceof Error) throw answers[key!] ?? { statusCode: 404, message: 'none' };
    return answers[key];
  });
});
afterEach(() => client?.clear());

describe('today', () => {
  it('shows an employee the clock, the talk to sign, the new bulletin and the ask box', async () => {
    answers['safety/pending'] = [{ safetyContentId: 's1', title: 'Trabajo en techos', durationMinutes: 2 }];
    answers['bulletins/unread'] = [{ bulletinId: 'b1', title: 'El ascensor no funciona' }];
    mockEvents = [{ eventLogId: '1', eventType: 'clockin', eventDate: new Date().toISOString(), geofenceStatus: 'Inside' }];
    await show(<TodayScreen />);
    ['RELOJ', 'Firma la charla de seguridad', 'Trabajo en techos. Toma 2 min.', 'Boletín nuevo', 'El ascensor no funciona', 'Tu día', 'Estabas en la obra', '¿Qué necesitas?'].forEach((x) => expect(screen.getByText(x)).toBeTruthy());
    await press('Leer y firmar');
    expect(mockRouter.push).toHaveBeenCalledWith('/safety/s1');
  });

  it('by hand it lists everything, and says when something could not be read', async () => {
    answers['bulletins/unread'] = new Error('down');
    useModeStore.setState({ mode: 'hand' });
    await show(<TodayScreen />);
    expect(screen.getByText('Nada por firmar')).toBeTruthy();
    expect(await screen.findByText('No se pudo leer', {}, { timeout: 4000 })).toBeTruthy(); // after one more try
    expect(screen.queryByText('Todo leído')).toBeNull();
    expect(screen.getByText('40 horas disponibles')).toBeTruthy();
    expect(screen.queryByText('Pedidos de tiempo libre')).toBeNull();
  });

  it.each([
    ['people.update', 'Personas', 'Sitios', '/people'],
    ['locations.create', 'Sitios', 'Personas', '/sites'],
  ])('by hand, %s opens its own list and not the other', async (permission, shown, hidden, path) => {
    answers.claims = { permissions: [permission] };
    useModeStore.setState({ mode: 'hand' });
    await show(<TodayScreen />);
    expect(screen.queryByText(hidden)).toBeNull();
    await press(shown);
    expect(mockRouter.push).toHaveBeenCalledWith(path);
  });

  it('by hand, the company is not listed for who can only read it', async () => {
    useModeStore.setState({ mode: 'hand' });
    answers.claims = { permissions: ['people.read', 'locations.read'] };
    await show(<TodayScreen />);
    expect(screen.queryByText('Tu empresa')).toBeNull();
  });

  it('by hand, the company comes after what is for the person', async () => {
    useModeStore.setState({ mode: 'hand' });
    answers.claims = { permissions: ['people.create', 'locations.create'] };
    await show(<TodayScreen />);
    const texts = screen.getAllByText(/^(Tu empresa|Boletines)$/).map((x) => x.props.children);
    expect(texts).toEqual(['Boletines', 'Tu empresa']);
  });

  it('gives a manager one decision at a time and sends the answer', async () => {
    answers.claims = { permissions: MANAGER };
    answers['timeoff-requests'] = [
      { timeOffRequestId: 3, personId: 7, personName: 'Luis', type: 'PTO', startDate: '2027-01-11T00:00:00Z', endDate: '2027-01-11T00:00:00Z', hoursRequested: 8, status: 'Pending' },
      { timeOffRequestId: 4, personId: 5, personName: 'Ana', type: 'PTO', startDate: '2027-01-12T00:00:00Z', endDate: '2027-01-12T00:00:00Z', status: 'Pending' },
    ];
    answers['schedules/search'] = [{ scheduleId: 1, personId: 7, startDate: '2027-01-11T07:00:00Z', location: { locationId: 1, name: 'A' } }];
    answers.scheduleshiftsummaries = [
      { day: '2027-01-04T00:00:00Z', personId: 7, personName: 'Luis', totalHours: 8, status: 'shifted' },
      { day: '2027-01-04T00:00:00Z', personId: 8, personName: 'Rosa', totalHours: 7.5, status: 'shifted', issue: 'missing-clock-out' },
    ];
    await show(<TodayScreen />);
    // Wait for what is on the screen, not for a time: a busy machine takes longer to read.
    const shown = (text: string | RegExp) => waitFor(() => expect(screen.getByText(text)).toBeTruthy(), { timeout: 5000 });
    await shown('2 decisiones te esperan'); // their own request is not one of them
    expect(screen.getByText(/^Luis pide tiempo libre, lun 11 ene/)).toBeTruthy();
    expect(screen.getByText('Tiene 1 turno esos días. Habría que cubrirlo.')).toBeTruthy();
    expect(screen.getByText(/1 día tiene algo raro/)).toBeTruthy();
    await press('Rechazar');
    expect(api.patch).toHaveBeenCalledWith('/api/companies/1/timeoff-requests/3/approve', { approved: false });
    await shown('Ahora no');
    await press('Ahora no');
    await shown(/Aprobar las horas de 1 persona/);
    await press('Aprobar');
    await waitFor(() => expect(api.put).toHaveBeenCalled());
    expect(api.put).toHaveBeenCalledWith('/api/companies/1/shiftsummaryapprovals', { personId: 7, day: '2027-01-04T00:00:00Z', status: 'approved' });
  });

  it('does not tell a manager that nothing is waiting when the list did not load', async () => {
    answers.claims = { permissions: MANAGER };
    await show(<TodayScreen />);
    expect(screen.getByText('Tus decisiones no cargaron')).toBeTruthy();
    expect(screen.queryByText('Nada te espera')).toBeNull();
  });
});

describe('days with something unusual', () => {
  const odd = [{ day: '2027-01-04T00:00:00Z', personId: 8, personName: 'Rosa', totalHours: 7.5, status: 'shifted', issue: 'missing-clock-out' }];

  it('are listed by name for somebody who can correct them, and open', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: [...MANAGER, 'shift-events.update'] };
    answers.scheduleshiftsummaries = odd;
    await show(<ApprovalsScreen />);
    expect(screen.getByText('Falta la salida')).toBeTruthy();
    await press(/^Rosa, lun 4 ene/);
    expect(mockRouter.navigate).toHaveBeenCalledWith({ pathname: '/(tabs)/correct-day', params: { personId: '8', day: '2027-01-04', issue: 'missing-clock-out' } });
  });

  it('are not "nothing needs you" on the first screen', async () => {
    answers.claims = { permissions: [...MANAGER, 'shift-events.update'] };
    answers.scheduleshiftsummaries = odd;
    answers['timeoff-requests'] = [];
    await show(<TodayScreen />);
    expect(screen.getByText('1 decisión te espera')).toBeTruthy();
    expect(screen.queryByText('Nada te espera')).toBeNull();
  });

  it('the title counts them together with what waits for a decision', async () => {
    answers.claims = { permissions: [...MANAGER, 'shift-events.update'] };
    answers.scheduleshiftsummaries = [...odd, { day: '2027-01-04T00:00:00Z', personId: 9, personName: 'Marco', totalHours: 8, status: 'shifted', issue: null }];
    answers['timeoff-requests'] = [];
    await show(<TodayScreen />);
    expect(screen.getByText('2 decisiones te esperan')).toBeTruthy();
  });

  it('stay a count for somebody who cannot', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: MANAGER };
    answers.scheduleshiftsummaries = odd;
    await show(<ApprovalsScreen />);
    expect(screen.getByText(/1 día tiene algo raro/)).toBeTruthy();
    expect(screen.queryByText(/^Rosa/)).toBeNull();
  });
});

describe('who may correct without being a manager', () => {
  const foreman = ['shift-events.update', 'schedule-shift-summaries.read'];
  const rows = [
    { day: '2027-01-04T00:00:00Z', personId: 8, personName: 'Rosa', totalHours: 7.5, status: 'shifted', issue: 'missing-clock-out' },
    { day: '2027-01-04T00:00:00Z', personId: 9, personName: 'Marco', totalHours: 0, status: 'shifted', issue: 'open' },
  ];

  it.each(['assistant', 'hand'] as const)('sees the days to correct on the first screen (%s)', async (mode) => {
    useModeStore.setState({ mode });
    answers.claims = { permissions: foreman };
    answers.scheduleshiftsummaries = rows;
    await show(<TodayScreen />);
    if (mode === 'assistant') expect(screen.getByText(/^Rosa, lun 4 ene/)).toBeTruthy();
    else expect(screen.getByText('Horas por aprobar')).toBeTruthy();
    expect(screen.queryByText(/^Marco/)).toBeNull();
  });

  it('is told who is still working, apart from the days with something wrong', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: foreman };
    answers.scheduleshiftsummaries = rows;
    await show(<ApprovalsScreen />);
    expect(screen.getByText(/^Trabajando: Marco, lun 4 ene/)).toBeTruthy();
    expect(screen.queryByText(/^Marco, lun/)).toBeNull();
  });
});

describe('answers that did not arrive', () => {
  it('by hand, a manager is not told that nothing is pending', async () => {
    answers.claims = { permissions: MANAGER };
    answers['timeoff-requests'] = { then: undefined };
    api.get.mockImplementation(async (url: string) => {
      if (url.includes('claims')) return answers.claims;
      throw { statusCode: 500, message: 'An error occurred' };
    });
    useModeStore.setState({ mode: 'hand' });
    await show(<TodayScreen />);
    expect(screen.queryByText('Nada pendiente')).toBeNull();
    expect(screen.getAllByText('No se pudo leer').length).toBeGreaterThanOrEqual(2);
  });

  it('refuses hours that changed after they were shown', async () => {
    answers.claims = { permissions: ['shift-summary-approvals.update', 'schedule-shift-summaries.read'] };
    const row = { day: '2027-01-04T00:00:00Z', personId: 7, personName: 'Luis', totalHours: 8, status: 'shifted' };
    answers.scheduleshiftsummaries = [row];
    await show(<TodayScreen />);
    answers.scheduleshiftsummaries = [{ ...row, totalHours: 11 }];
    await press('Aprobar');
    expect(api.put).not.toHaveBeenCalled();
    expect(useToastStore.getState().toasts[0].message).toMatch(/cambiaron/);
  });
});

describe('ask', () => {
  it('prepares time off and sends it only when the person says so', async () => {
    mockParams = { q: 'vacaciones del 18 al 19 de enero' };
    await show(<AskScreen />);
    expect(screen.getByText(/^Vacaciones, \S+ 18 ene.* al \S+ 19 ene/)).toBeTruthy();
    expect(screen.getByText('Nada se envía hasta que lo apruebas.')).toBeTruthy();
    expect(api.post).not.toHaveBeenCalled();
    await press('Enviar pedido');
    expect(api.post).toHaveBeenCalledTimes(1);
    expect(api.post.mock.calls[0][1]).toMatchObject({ personId: 5, type: 'Vacation', startDate: expect.stringMatching(/-01-18T00:00:00Z$/), endDate: expect.stringMatching(/-01-19T00:00:00Z$/) });
    expect(mockRouter.navigate).toHaveBeenCalledWith('/(tabs)/dashboard');
  });

  it('keeps the draft on screen when it was not sent', async () => {
    api.post.mockRejectedValueOnce({ statusCode: 500, message: 'An error occurred' });
    mockParams = { q: 'Necesito el lunes libre' };
    await show(<AskScreen />);
    await press('Enviar pedido');
    expect(screen.getByText('Enviar pedido')).toBeTruthy();
    expect(useToastStore.getState().toasts[0]).toMatchObject({ type: 'error', message: 'El pedido no se envió. Intenta otra vez.' });
  });

  it('answers hours with the number the server counted, after breaks', async () => {
    answers['my-hours'] = myWeek(17.5);
    mockParams = { q: '¿Cuántas horas llevo?' };
    await show(<AskScreen />);
    expect(screen.getByText('17,5 horas esta semana')).toBeTruthy();
    expect(screen.getByText('Ya sin descansos. Aprobadas: 8,5. Esperando: 9.')).toBeTruthy();
    await press('Ver mis horas');
    expect(mockRouter.navigate).toHaveBeenCalledWith('/(tabs)/my-hours');
  });

  it('asks which day instead of choosing one', async () => {
    mockParams = { q: 'quiero un día libre' };
    await show(<AskScreen />);
    expect(screen.getByText('¿Qué día?')).toBeTruthy();
    expect(screen.queryByText('Enviar pedido')).toBeNull();
  });
});

describe('schedule', () => {
  it('says next to the planned hours the hours worked this week, the same as everywhere', async () => {
    answers['my-hours'] = myWeek(17.5);
    await show(<ScheduleScreen />);
    await press('Trabajadas esta semana: 17,5 h');
    expect(mockRouter.navigate).toHaveBeenCalledWith('/(tabs)/my-hours');
  });

  const at = (days: number) => `${localDay(addDays(startOfWeek(new Date()), days))}`;
  it('says where each shift is, hides drafts, and never shows a number nobody knows', async () => {
    mockShifts = [
      { scheduleId: 11, locationId: 4, locationName: '1633 Broadway', status: 'published', startDate: `${at(2)}T07:00:00Z`, endDate: `${at(2)}T15:00:00Z` },
      { scheduleId: 12, locationId: 9, status: 'Published', startDate: `${at(8)}T07:00:00Z`, endDate: `${at(8)}T15:00:00Z` },
      { scheduleId: 13, locationId: 4, locationName: 'Borrador secreto', status: 'unpublished', startDate: `${at(3)}T07:00:00Z`, endDate: `${at(3)}T15:00:00Z` },
    ];
    await show(<ScheduleScreen />);
    expect(screen.getByText('8 horas confirmadas esta semana')).toBeTruthy();
    expect(screen.getByText('Segunda Obra')).toBeTruthy();
    expect(screen.queryByText('Borrador secreto')).toBeNull();
    expect(screen.queryByText(/undefined|#/)).toBeNull();
    await press('1633 Broadway');
    expect(mockRouter.navigate).toHaveBeenCalledWith({ pathname: '/(tabs)/shift', params: expect.objectContaining({ id: '11', siteId: '4', site: '1633 Broadway' }) });
  });
});

describe('team', () => {
  it('publishes every draft of the week and says how many were not', async () => {
    answers.claims = { permissions: MANAGER };
    const day = localDay(addDays(startOfWeek(new Date()), new Date().getDay() >= 4 ? 8 : 1));
    const found = (scheduleId: number, status: string) => ({ scheduleId, personId: scheduleId, status, startDate: `${day}T07:00:00Z`, endDate: `${day}T15:00:00Z`, location: { locationId: 1, name: '145 Broome St' } });
    answers['schedules/search'] = [found(1, 'unpublished'), found(2, 'unpublished'), found(3, 'published')];
    answers['schedules/1'] = { scheduleId: 1, status: 'unpublished' };
    answers['schedules/2'] = { scheduleId: 2, status: 'unpublished' };
    api.put.mockResolvedValueOnce({}).mockRejectedValueOnce({ message: 'conflict' });
    api.post.mockResolvedValue({ tellsNew: true, tellsChanges: true, publishesOnSave: false, shifts: [1, 2].map((scheduleId) => ({ scheduleId, personId: scheduleId, start: `${day}T07:00:00Z`, conflicts: [] })) });
    await show(<TeamScreen />);
    expect(screen.getByText('3 personas')).toBeTruthy();
    await press('Publicar 1 día');
    await press(/^Publicar 2 turnos.*y avisar$|^Publicar y avisar$/);
    expect(api.put).toHaveBeenCalledTimes(2);
    expect(screen.getByText('No se pudieron publicar')).toBeTruthy();
  });
});

describe('access limited to some sites', () => {
  const noSites = { limited: true, siteIds: [], askNames: ['Marta', 'Luis'] };

  it('tells somebody who runs a crew, and has no site, why nobody shows and who can fix it', async () => {
    answers.claims = { permissions: MANAGER };
    answers['users/me/sites'] = noSites;
    await show(<TodayScreen />);
    expect(screen.getByText('Aún no tienes sitios asignados')).toBeTruthy();
    expect(screen.getByText(/Pídele a Marta, Luis que te asigne tus sitios\./)).toBeTruthy();
    expect(screen.getByText('RELOJ')).toBeTruthy();
  });

  it('by hand, does not offer what only somebody with every site may do', async () => {
    useModeStore.setState({ mode: 'hand' });
    answers.claims = { permissions: ['people.create', 'people.update', 'locations.create', 'locations.update'] };
    answers['users/me/sites'] = { ...noSites, siteIds: [9] };
    await show(<TodayScreen />);
    expect(screen.queryByText('Personas')).toBeNull();
    expect(screen.getByText('Sitios')).toBeTruthy(); // the tags of their own sites
  });

  it('says nothing to an employee, who only has their own to see', async () => {
    answers['users/me/sites'] = noSites;
    await show(<TodayScreen />);
    expect(screen.queryByText('Aún no tienes sitios asignados')).toBeNull();
  });

  it('says nothing once there is a site', async () => {
    answers.claims = { permissions: MANAGER };
    answers['users/me/sites'] = { ...noSites, siteIds: [9] };
    await show(<TodayScreen />);
    expect(screen.queryByText('Aún no tienes sitios asignados')).toBeNull();
  });
});

describe('hours of the person deciding', () => {
  // The signed-in person is 5.
  const own = (ownApproval: string) => ({ day: '2027-01-04T00:00:00Z', personId: 5, personName: 'Ana', totalHours: 8, status: 'shifted', ownApproval });
  const luis = { day: '2027-01-04T00:00:00Z', personId: 7, personName: 'Luis', totalHours: 6, status: 'shifted' };
  const approver = ['shift-summary-approvals.update', 'schedule-shift-summaries.read'];

  it('says who approves a day worked at two sites, and offers nothing on it', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: approver };
    answers.scheduleshiftsummaries = [{ ...luis, needsBothSites: true }, { ...luis, personId: 8, personName: 'Mar', issue: 'missing-clock-out', needsBothSites: true }];
    await show(<ApprovalsScreen />);
    expect(screen.getByText(/^Luis, .*Trabajó en dos sitios: lo aprueba quien ve los dos\.$/)).toBeTruthy();
    expect(screen.getByText(/^Mar, .*Trabajó en dos sitios/)).toBeTruthy();
    expect(screen.queryByText('Aprobar')).toBeNull();
    expect(screen.queryByText(/Falta|Corregir/)).toBeNull();
  });

  it('are left out of the approval and counted when somebody else can approve them', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: approver };
    answers.scheduleshiftsummaries = [own('another'), luis];
    await show(<ApprovalsScreen />);
    expect(screen.getByText('1 día tuyo lo tiene que aprobar otra persona.')).toBeTruthy();
    await press('Aprobar');
    await waitFor(() => expect(api.put).toHaveBeenCalled());
    expect(api.put.mock.calls.map((c) => c[1].personId)).toEqual([7]);
  });

  it('can be approved when nobody else can, and the card says it will show', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: approver };
    answers.scheduleshiftsummaries = [own('self')];
    await show(<ApprovalsScreen />);
    expect(screen.getByText('Incluye tus horas. Nadie más puede aprobarlas y quedará registrado.')).toBeTruthy();
    await press('Aprobar');
    await waitFor(() => expect(api.put).toHaveBeenCalled());
    expect(api.put.mock.calls[0][1].personId).toBe(5);
  });

  it('stay in the list to correct when something is wrong, without an approve button', async () => {
    mockParams = { kind: 'hours' };
    answers.claims = { permissions: [...approver, 'shift-events.update'] };
    answers.scheduleshiftsummaries = [{ ...own('another'), issue: 'auto-clock-out' }];
    await show(<ApprovalsScreen />);
    expect(screen.getByText(/^Ana,/)).toBeTruthy();
    expect(screen.queryByText('Aprobar')).toBeNull();
    expect(screen.queryByText('1 día tuyo lo tiene que aprobar otra persona.')).toBeNull();
  });
});
