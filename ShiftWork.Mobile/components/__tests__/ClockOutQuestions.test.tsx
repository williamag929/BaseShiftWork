const mockDisk = new Map<string, string>();
jest.mock('@react-native-async-storage/async-storage', () => ({
  getItem: jest.fn(async (k: string) => mockDisk.get(k) ?? null),
  setItem: jest.fn(async (k: string, v: string) => { mockDisk.set(k, v); }),
}));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), selectionAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: 'co', personId: 1, name: 'Ana', setPersonProfile: jest.fn() }; return pick ? pick(s) : s; } }));
jest.mock('expo-router', () => ({ useRouter: () => ({ push: jest.fn() }) }));
jest.mock('@/components/PhotoCapture', () => () => null);
jest.mock('@/components/screens/today/WaitingPunches', () => ({ WaitingPunches: () => null }));
jest.mock('@/components/screens/clock/NfcClockPanel', () => ({ NfcClockPanel: () => null }));
jest.mock('@/hooks/useNfcAvailability', () => ({ useNfcAvailability: () => null }));
jest.mock('@/services/nfc.service', () => ({ nfcService: {} }));
jest.mock('@/services/people.service', () => ({ peopleService: {} }));
jest.mock('@/services/schedule.service', () => ({ scheduleService: { getPersonShifts: jest.fn(async () => []) } }));
jest.mock('@/services/db', () => ({ dbService: {} }));
const mockQuestions = jest.fn();
jest.mock('@/services/kiosk.service', () => ({ kioskService: { getKioskQuestions: (id: string) => mockQuestions(id) } }));
jest.mock('@/utils', () => ({ getActiveClockInAt: jest.fn(async () => null) }));
const mockPunch = jest.fn(async (_payload: any) => ({ status: 'sent' }));
let mockEvents: any[] = [];
jest.mock('@/hooks/queries', () => ({
  useShiftEvents: () => ({ data: mockEvents, isLoading: false }),
  useClockMutation: () => ({ mutateAsync: mockPunch, isPending: false }),
  useLocationName: () => ({ data: null }),
  useLocationDetails: () => ({ data: null }),
  useCompanyTimeZone: () => null,
}));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ClockPanel } from '@/components/screens/today/ClockPanel';

const QUESTIONS = [
  { questionId: 1, questionText: '¿Te lastimaste?', questionType: 'yes_no', isRequired: true, isActive: true },
  { questionId: 2, questionText: '¿Algo más?', questionType: 'text', isRequired: false, isActive: true },
  { questionId: 3, questionText: 'Vieja', questionType: 'text', isRequired: true, isActive: false },
];
const IN = { eventType: 'clockin', eventDate: new Date().toISOString(), eventLogId: 'a' };
let client: QueryClient;
const tick = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const settle = async () => {
  for (let quiet = 0, tries = 0; quiet < 2 && tries < 60; tries++) {
    await tick();
    quiet = client.isFetching() || client.isMutating() ? 0 : quiet + 1;
  }
};
const show = async () => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  render(<QueryClientProvider client={client}><ClockPanel /></QueryClientProvider>);
  await settle();
};
const press = async (text: string) => { await act(async () => { fireEvent.press(screen.getByText(text)); }); await settle(); };
const button = async (label: string) => { await act(async () => { fireEvent.press(screen.getByLabelText(label)); }); await settle(); };

beforeEach(async () => {
  jest.clearAllMocks();
  mockDisk.clear();
  mockEvents = [IN];
  mockQuestions.mockResolvedValue(QUESTIONS);
});
afterEach(() => client?.clear());

it('asks nothing before clocking in', async () => {
  mockEvents = [];
  await show();
  expect(screen.queryByText('¿Te lastimaste?')).toBeNull();
  await button('Marcar entrada');
  expect(mockPunch).toHaveBeenCalledWith(expect.objectContaining({ isClockedIn: false, answers: [] }));
});

it('asks on the way out, and does not clock out until the required ones are answered', async () => {
  await show();
  expect(screen.queryByText(/¿Te lastimaste\?/)).toBeNull();
  await button('Marcar salida');
  expect(screen.getByText(/¿Te lastimaste\?/)).toBeTruthy();
  expect(screen.queryByText(/Vieja/)).toBeNull();
  expect(mockPunch).not.toHaveBeenCalled();

  await press('Marcar salida');
  expect(screen.getByRole('alert').props.children).toBe('Falta responder: ¿Te lastimaste?');
  expect(mockPunch).not.toHaveBeenCalled();

  await press('No');
  await press('Marcar salida');
  expect(mockPunch).toHaveBeenCalledWith(expect.objectContaining({ isClockedIn: true, answers: [{ kioskQuestionId: 1, answerText: 'No' }] }));
});

it('cancel does not clock out', async () => {
  await show();
  await button('Marcar salida');
  await press('Cancelar');
  expect(screen.queryByText(/¿Te lastimaste\?/)).toBeNull();
  expect(mockPunch).not.toHaveBeenCalled();
});

it('without signal asks what the phone saw last', async () => {
  await show();
  client.clear();
  screen.unmount();
  mockQuestions.mockRejectedValue({ statusCode: 0 });
  await show();
  await button('Marcar salida');
  expect(screen.getByText(/¿Te lastimaste\?/)).toBeTruthy();
});

it('clocks out without them when they were never seen and cannot be loaded', async () => {
  mockQuestions.mockRejectedValue({ statusCode: 0 });
  await show();
  await button('Marcar salida');
  expect(mockPunch).toHaveBeenCalledWith(expect.objectContaining({ isClockedIn: true, answers: [] }));
});

it('does not hold the clock-out back for questions that are slow to come', async () => {
  mockQuestions.mockReturnValue(new Promise(() => {}));
  await show();
  await act(async () => { fireEvent.press(screen.getByLabelText('Marcar salida')); });
  await act(async () => { await new Promise((r) => setTimeout(r, 3200)); });
  expect(mockPunch).toHaveBeenCalledTimes(1);
}, 10_000);

it('from a cold start asks the fresh questions, not the ones kept from before', async () => {
  mockDisk.set('@clockout_questions:co', JSON.stringify([{ ...QUESTIONS[0], questionText: '¿Pregunta de ayer?' }]));
  let answer!: (q: unknown) => void;
  mockQuestions.mockReturnValue(new Promise((resolve) => { answer = resolve; }));
  await show();
  await act(async () => { fireEvent.press(screen.getByLabelText('Marcar salida')); });
  // The first tap already shows that something is happening.
  expect(screen.getByLabelText('Marcar salida').props.accessibilityState).toMatchObject({ busy: true });
  await act(async () => { answer(QUESTIONS); });
  await settle();
  expect(screen.getByText(/¿Te lastimaste\?/)).toBeTruthy();
  expect(screen.queryByText(/de ayer/)).toBeNull();
});

it('uses the kept ones when the fresh ones are too slow', async () => {
  mockDisk.set('@clockout_questions:co', JSON.stringify([QUESTIONS[0]]));
  mockQuestions.mockReturnValue(new Promise(() => {}));
  await show();
  await act(async () => { fireEvent.press(screen.getByLabelText('Marcar salida')); });
  await act(async () => { await new Promise((r) => setTimeout(r, 3200)); });
  expect(screen.getByText(/¿Te lastimaste\?/)).toBeTruthy();
  expect(mockPunch).not.toHaveBeenCalled();
}, 10_000);
