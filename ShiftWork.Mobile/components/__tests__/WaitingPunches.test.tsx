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
let mockUnreadable: string[] = [];
let mockNew = true;
const mockShared = jest.fn(async () => {});
jest.mock('@/services/punch-outbox', () => ({
  outbox: { retryNow: jest.fn(async () => {}), dismiss: jest.fn(async () => {}) },
  unreadablePunches: async () => mockUnreadable,
  unreadableIsNew: async () => mockNew,
  unreadablePunchesShared: () => mockShared(),
}));

import { Share } from 'react-native';
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { WaitingPunches } from '@/components/screens/today/WaitingPunches';
import { outbox } from '@/services/punch-outbox';

const kept = (over: object = {}) => ({ eventLogId: 'a', status: 'pending', kind: 'button', eventType: 'clockin', eventDate: new Date().toISOString(), ...over });

beforeEach(() => { jest.clearAllMocks(); mockKept = []; mockUnreadable = []; mockNew = true; });

it('shows nothing when nothing is waiting', () => {
  render(<WaitingPunches />);
  expect(screen.toJSON()).toBeNull();
});

it('says a punch is waiting, that it goes by itself, and lets the person try now', async () => {
  mockKept = [kept()];
  render(<WaitingPunches />);
  expect(screen.getByText('1 marca por enviar')).toBeTruthy();
  expect(screen.getByText(/Loqzen sigue intentando/)).toBeTruthy();
  expect(screen.getByText(/^Entrada, /)).toBeTruthy();
  await act(async () => { fireEvent.press(screen.getByText('Enviar ahora')); });
  expect(outbox.retryNow).toHaveBeenCalled();
});

it('says a refused punch was not accepted, until the person has seen it', async () => {
  mockKept = [kept({ status: 'failed', eventType: 'clockout', errorCode: 'punch_refused' })];
  render(<WaitingPunches />);
  expect(screen.getByText('Una marca no se aceptó')).toBeTruthy();
  expect(screen.getByText(/La oficina la revisará/)).toBeTruthy();
  await act(async () => { fireEvent.press(screen.getByText('Entendido')); });
  expect(outbox.dismiss).toHaveBeenCalledWith('a');
});

it('says when the site asks for its tag', () => {
  mockKept = [kept({ status: 'failed', errorCode: 'NFC_REQUIRED' })];
  render(<WaitingPunches />);
  expect(screen.getByText(/etiqueta NFC/)).toBeTruthy();
});

it('offers to send the office what cannot be read', async () => {
  mockUnreadable = ['[{broken'];
  jest.spyOn(Share, 'share').mockResolvedValue({ action: Share.sharedAction });
  render(<WaitingPunches />);
  await act(async () => {});
  await act(async () => { fireEvent.press(screen.getByText('Enviar a la oficina')); });
  expect(Share.share).toHaveBeenCalledWith({ message: '[{broken' });
  expect(mockShared).toHaveBeenCalled();
});

it('keeps what was sent within reach', async () => {
  mockUnreadable = ['[{broken'];
  mockNew = false;
  render(<WaitingPunches />);
  await act(async () => {});
  expect(screen.getByText('Enviar otra vez')).toBeTruthy();
});

it('says the office has to look when the server keeps failing', () => {
  mockKept = [kept({ failures: 5 })];
  render(<WaitingPunches />);
  expect(screen.getByText(/Tu oficina tiene que revisarlo/)).toBeTruthy();
  expect(screen.queryByText(/Loqzen sigue intentando/)).toBeNull();
});
