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
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), post: jest.fn(), put: jest.fn(), patch: jest.fn(), delete: jest.fn() } }));
jest.mock('@/hooks/queries', () => ({ useCompanyTimeZone: () => null, useLocationNames: () => ({}), useShiftEvents: () => ({ data: [] }) }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { type ReactElement } from 'react';
import ShiftEditScreen from '@/app/(tabs)/shift-edit';
import { ShiftOffers } from '@/components/screens/today/ShiftOffers';
import { useToastStore } from '@/hooks/useToast';
import { apiClient } from '@/services/api-client';
import { useModeStore } from '@/store/modeStore';
import { localDay, setDateLocale } from '@/utils/date.utils';
import { addDays, startOfWeek } from '@/utils/hours';

const api = apiClient as unknown as Record<'get' | 'post' | 'put' | 'delete', jest.Mock>;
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

const day = localDay(addDays(startOfWeek(new Date()), 9));
const offer = (more: object = {}) => ({ offerId: 7, start: `${day}T07:00:00Z`, end: `${day}T15:00:00Z`, locationName: '145 Broome St', isRest: false, weekHours: 24, needsManager: false, version: 'v1', ...more });

let offers: any[];
let answers: any;
const toasts = () => useToastStore.getState().toasts.map((x) => x.message);

beforeEach(() => {
  jest.clearAllMocks();
  setDateLocale('es');
  mockParams = {};
  useModeStore.setState({ mode: 'assistant' });
  useToastStore.setState({ toasts: [] });
  offers = [offer()];
  answers = { requestId: null, status: null, offers: [] };
  api.get.mockImplementation(async (url: string) => {
    if (url.endsWith('shift-offers')) return offers;
    if (url.includes('replacement-requests/shift/')) return answers;
    if (url.includes('claims')) return { permissions: ['schedules.read', 'schedules.create', 'schedules.update', 'replacement-requests.read', 'replacement-requests.create', 'replacement-requests.update'] };
    if (url.includes('schedules/search')) return [];
    if (url.includes('shift-planning')) return { tellsNew: true, tellsChanges: true, publishesOnSave: false, firstDayOfWeek: 'Sunday' };
    if (url.includes('seat-rules')) return [];
    if (url.includes('locations')) return [{ locationId: 1, name: '145 Broome St', status: 'Active' }];
    if (url.includes('people')) return [{ personId: 10, name: 'Ana Ruiz', status: 'Active' }, { personId: 11, name: 'Ben Ode', status: 'Active' }, { personId: 12, name: 'Cal Diaz', status: 'Active' }];
    if (/schedules\/2$/.test(url)) return { scheduleId: 2, personId: 10, status: 'published', locationId: 1, areaId: 3, startDate: `${day}T07:00:00Z`, endDate: `${day}T15:00:00Z` };
    throw { statusCode: 404 };
  });
  api.post.mockImplementation(async (url: string, body: any) => {
    if (url.endsWith('/accept') && url.includes('shift-offers')) return { status: 'accepted' };
    if (url.endsWith('shift-checks')) return { tellsNew: true, tellsChanges: true, publishesOnSave: false, shifts: body.shifts.map((d: any) => ({ ...d, conflicts: d.personId === 11 && answers.offers.some((o: any) => o.answer === 'asked') ? [{ code: 'weekly_max', blocking: false, hours: 44, limit: 40 }] : [] })) };
    if (url.endsWith('candidates')) return [{ personId: 11, name: 'Ben Ode', weekHours: 8, workedHere: true, conflicts: [] }, { personId: 12, name: 'Cal Diaz', weekHours: 40, workedHere: false, conflicts: [{ code: 'weekly_max', blocking: false, hours: 48, limit: 40 }] }];
    if (url.endsWith('replacement-requests')) return { requestId: 90 };
    return { succeeded: 2, failed: 0, offered: 2 };
  });
});
afterEach(() => client?.clear());

describe('an offer on the phone of who was asked', () => {
  const accepts = () => api.post.mock.calls.filter((c) => c[0].includes('shift-offers'));

  it('says the day, the hours, the site and what the week comes to', async () => {
    await show(<ShiftOffers />);
    expect(screen.getByText('Te ofrecen un turno')).toBeTruthy();
    expect(screen.getByText(/7:00.* a 3:00/)).toBeTruthy();
    expect(screen.getByText('145 Broome St')).toBeTruthy();
    expect(screen.getByText('24 horas esa semana con este turno')).toBeTruthy();
    expect(screen.getByText('Aceptar turno')).toBeTruthy();
    expect(screen.getByText('No puedo')).toBeTruthy();
  });

  it('accepts once however many times it is pressed, with what was shown', async () => {
    let answer: (value: any) => void = () => {};
    api.post.mockImplementation(() => new Promise((r) => { answer = r; }));
    await show(<ShiftOffers />);
    const button = screen.getByText('Aceptar turno');
    await act(async () => { fireEvent.press(button); fireEvent.press(button); });
    offers = [];
    await act(async () => { answer({ status: 'accepted' }); });
    await settle();
    expect(accepts()).toEqual([['/api/companies/1/shift-offers/7/accept', { version: 'v1' }]]);
    expect(toasts()).toContain('Turno aceptado. Ya está en tu horario.');
    expect(screen.queryByText('Te ofrecen un turno')).toBeNull();
  });

  it.each([
    ['taken', 'Ya lo tomó otra persona.'],
    ['closed', 'Ese turno ya no se ofrece.'],
    ['cannot', 'No puedes tomar este turno. Pregúntale a tu gerente.'],
  ])('says why it is not theirs when the server answers %s', async (code, words) => {
    api.post.mockImplementation(async () => { offers = []; throw { statusCode: 409, code }; });
    await show(<ShiftOffers />);
    await press('Aceptar turno');
    expect(screen.getByText(words)).toBeTruthy();
    expect(screen.queryByText('Aceptar turno')).toBeNull();
    await press('Entendido');
    expect(screen.queryByText(words)).toBeNull();
  });

  it('says the manager has to offer it again when the change took the offer away', async () => {
    api.post.mockImplementation(async () => { offers = []; throw { statusCode: 409, code: 'changed' }; });
    await show(<ShiftOffers />);
    await press('Aceptar turno');
    expect(screen.getByText('El turno cambió. Tu gerente tiene que ofrecértelo otra vez.')).toBeTruthy();
  });

  it('writes the hours of the week as the language writes a number', async () => {
    offers = [offer({ weekHours: 45.5 })];
    await show(<ShiftOffers />);
    expect(screen.getByText('45,5 horas esa semana con este turno')).toBeTruthy();
  });

  it('shows the new hours when the shift changed, and accepts only those', async () => {
    api.post.mockImplementationOnce(async () => { offers = [offer({ start: `${day}T05:00:00Z`, version: 'v2' })]; throw { statusCode: 409, code: 'changed' }; });
    await show(<ShiftOffers />);
    await press('Aceptar turno');
    expect(screen.getByText('El turno cambió. Revísalo antes de aceptar.')).toBeTruthy();
    expect(screen.getByText(/5:00.* a 3:00/)).toBeTruthy();
    await press('Aceptar turno');
    expect(accepts()[1][1]).toEqual({ version: 'v2' });
  });

  it('needs signal, says so and keeps the offer', async () => {
    api.post.mockRejectedValue({ statusCode: 0 });
    await show(<ShiftOffers />);
    await press('Aceptar turno');
    expect(toasts()).toContain('Necesitas señal para responder. Vuelve a intentarlo.');
    expect(screen.getByText('Aceptar turno')).toBeTruthy();
  });

  it('waits for the manager when there is a warning', async () => {
    api.post.mockImplementation(async () => { offers = [offer({ needsManager: true })]; return { status: 'needs_manager' }; });
    await show(<ShiftOffers />);
    await press('Aceptar turno');
    expect(screen.getByText('Tu gerente tiene que confirmarlo.')).toBeTruthy();
    expect(screen.queryByText('Aceptar turno')).toBeNull();
    expect(screen.getByText('No puedo')).toBeTruthy();
  });

  it('says no', async () => {
    api.post.mockImplementation(async () => { offers = []; return {}; });
    await show(<ShiftOffers />);
    await press('No puedo');
    expect(api.post).toHaveBeenCalledWith('/api/companies/1/shift-offers/7/decline', {});
    expect(screen.queryByText('Te ofrecen un turno')).toBeNull();
  });

  it('says when what is offered is the rest of a shift already started', async () => {
    offers = [offer({ start: `${day}T11:00:00Z`, isRest: true })];
    await show(<ShiftOffers />);
    expect(screen.getByText('El turno ya empezó: tomarías lo que falta.')).toBeTruthy();
  });

  it('shows nothing to somebody who may not answer', async () => {
    api.get.mockRejectedValue({ statusCode: 403 });
    await show(<ShiftOffers />);
    expect(screen.queryByText('Te ofrecen un turno')).toBeNull();
  });
});

describe('offering a shift to several', () => {
  it('is sent to those picked, who are listed with what stands in their way', async () => {
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    await press('Ofrecer a varios');
    expect(screen.getByText(/40|48/)).toBeTruthy();
    await press('Ben Ode');
    await press('Cal Diaz');
    await press('Enviar a 2');

    expect(api.post).toHaveBeenCalledWith('/api/companies/1/replacement-requests', { shiftId: 2 });
    expect(api.post).toHaveBeenCalledWith('/api/companies/1/replacement-requests/90/notify', { personIds: [11, 12], channel: 'push' });
    expect(api.put).not.toHaveBeenCalled();
    expect(toasts()).toContain('Turno ofrecido a 2.');
  });

  it('shows who said yes, who said no and who has not answered', async () => {
    mockParams = { id: '2' };
    answers = { requestId: 90, status: 'Open', offers: [{ personId: 11, name: 'Ben Ode', answer: 'declined' }, { personId: 12, name: 'Cal Diaz', answer: 'waiting' }] };
    await show(<ShiftEditScreen />);
    expect(screen.getByText('A quién se lo ofreciste')).toBeTruthy();
    expect(screen.getByText('No puede')).toBeTruthy();
    expect(screen.getByText('Sin responder')).toBeTruthy();
  });

  it('puts the answers first, before what can be changed about the shift', async () => {
    mockParams = { id: '2' };
    answers = { requestId: 90, status: 'Open', offers: [{ personId: 12, name: 'Cal Diaz', answer: 'waiting' }] };
    await show(<ShiftEditScreen />);
    const all = JSON.stringify(screen.toJSON());
    expect(all.indexOf('A quién se lo ofreciste')).toBeGreaterThan(-1);
    expect(all.indexOf('A quién se lo ofreciste')).toBeLessThan(all.indexOf('"Día"'));
  });

  it('confirms a yes with a warning only after showing it', async () => {
    mockParams = { id: '2' };
    answers = { requestId: 90, status: 'Open', offers: [{ personId: 11, name: 'Ben Ode', answer: 'asked' }] };
    await show(<ShiftEditScreen />);
    expect(screen.getByText('Dijo que sí: falta tu confirmación')).toBeTruthy();
    await press('Revisar el sí de Ben Ode');
    expect(api.post.mock.calls.filter((c) => c[0].endsWith('/accept'))).toEqual([]);
    expect(screen.getByText(/44/)).toBeTruthy();
    await press('Darle el turno');
    expect(api.post).toHaveBeenCalledWith('/api/companies/1/replacement-requests/90/accept', { personId: 11, acceptWarnings: true });
  });

  it('picks with boxes that say whether they are ticked', async () => {
    mockParams = { id: '2' };
    await show(<ShiftEditScreen />);
    await press('Ofrecer a varios');
    const box = () => screen.getByRole('checkbox', { name: /Ben Ode/ });
    expect(box().props.accessibilityState).toEqual({ checked: false });
    await press('Ben Ode');
    expect(box().props.accessibilityState).toEqual({ checked: true });
    expect(screen.UNSAFE_queryAllByProps({ name: 'chevron-forward' })).toEqual([]);
  });

  it('says who was asked but cannot answer, and why', async () => {
    mockParams = { id: '2' };
    const post = api.post.getMockImplementation()!;
    api.post.mockImplementation(async (url: string, body: any) => (url.endsWith('/notify')
      ? { succeeded: 0, failed: 2, offered: 2, cannotAnswer: [{ personId: 11, name: 'Ben Ode', reason: 'no_permission' }, { personId: 12, name: 'Cal Diaz', reason: 'no_app' }] }
      : post(url, body)));
    await show(<ShiftEditScreen />);
    await press('Ofrecer a varios');
    await press('Ben Ode');
    await press('Cal Diaz');
    await press('Enviar a 2');
    expect(toasts()).toContain('Su rol no permite responder desde el teléfono: Ben Ode.');
    expect(toasts()).toContain('No les llegó el aviso al teléfono: Cal Diaz.');
  });

  it('says why a yes needs the manager, in the list of answers', async () => {
    mockParams = { id: '2' };
    answers = { requestId: 90, status: 'Open', offers: [
      { personId: 11, name: 'Ben Ode', answer: 'asked', why: [{ code: 'weekly_max', blocking: false, hours: 45.5, limit: 40 }] },
      { personId: 12, name: 'Cal Diaz', answer: 'cannot', why: [] },
    ] };
    await show(<ShiftEditScreen />);
    expect(screen.getByText(/^Dijo que sí: falta tu confirmación · .*45,5/)).toBeTruthy();
    expect(screen.getByText('Su rol no permite responder')).toBeTruthy();
  });

  it('says the shift changed when the yes can no longer be confirmed, and reads the answers again', async () => {
    mockParams = { id: '2' };
    answers = { requestId: 90, status: 'Open', offers: [{ personId: 11, name: 'Ben Ode', answer: 'asked', why: [] }] };
    const post = api.post.getMockImplementation()!;
    api.post.mockImplementation(async (url: string, body: any) => {
      if (!url.endsWith('/accept')) return post(url, body);
      answers = { requestId: 90, status: 'Open', offers: [{ personId: 11, name: 'Ben Ode', answer: 'changed', why: [] }] };
      throw { statusCode: 409, code: 'changed' };
    });
    await show(<ShiftEditScreen />);
    await press('Revisar el sí de Ben Ode');
    await press('Darle el turno');
    expect(toasts()).toContain('El turno cambió: ofrécelo otra vez');
    expect(screen.queryByText('Revisar el sí de Ben Ode')).toBeNull();
    expect(screen.queryByText('Darle el turno')).toBeNull();
  });
});
