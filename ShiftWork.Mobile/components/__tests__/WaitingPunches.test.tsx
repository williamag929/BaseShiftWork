jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: 'co', personId: 1 }; return pick ? pick(s) : s; } }));
let mockKept: any[] = [];
jest.mock('@/hooks/useWaitingPunches', () => ({ useWaitingPunches: () => mockKept }));
jest.mock('@/services/punch-outbox', () => ({ outbox: { retryNow: jest.fn(async () => {}), dismiss: jest.fn(async () => {}) } }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { WaitingPunches } from '@/components/screens/today/WaitingPunches';
import { outbox } from '@/services/punch-outbox';

const kept = (over: object = {}) => ({ eventLogId: 'a', status: 'pending', kind: 'button', eventType: 'clockin', eventDate: new Date().toISOString(), ...over });

beforeEach(() => { jest.clearAllMocks(); mockKept = []; });

it('shows nothing when nothing is waiting', () => {
  render(<WaitingPunches />);
  expect(screen.toJSON()).toBeNull();
});

it('says a punch is waiting, that it goes by itself, and lets the person try now', async () => {
  mockKept = [kept()];
  render(<WaitingPunches />);
  expect(screen.getByText('1 fichaje por enviar')).toBeTruthy();
  expect(screen.getByText(/Se envía solo cuando haya señal/)).toBeTruthy();
  expect(screen.getByText(/^Entrada, /)).toBeTruthy();
  await act(async () => { fireEvent.press(screen.getByText('Enviar ahora')); });
  expect(outbox.retryNow).toHaveBeenCalled();
});

it('says a refused punch was not accepted, until the person has seen it', async () => {
  mockKept = [kept({ status: 'failed', eventType: 'clockout', errorCode: 'punch_refused' })];
  render(<WaitingPunches />);
  expect(screen.getByText('Un fichaje no se aceptó')).toBeTruthy();
  expect(screen.getByText(/Avisa a tu oficina/)).toBeTruthy();
  await act(async () => { fireEvent.press(screen.getByText('Entendido')); });
  expect(outbox.dismiss).toHaveBeenCalledWith('a');
});

it('says when the site asks for its tag', () => {
  mockKept = [kept({ status: 'failed', errorCode: 'NFC_REQUIRED' })];
  render(<WaitingPunches />);
  expect(screen.getByText(/etiqueta NFC/)).toBeTruthy();
});
