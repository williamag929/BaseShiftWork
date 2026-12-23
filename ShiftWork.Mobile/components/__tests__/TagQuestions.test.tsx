jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), selectionAsync: jest.fn(), ImpactFeedbackStyle: {} }));
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es' }) };
});
const mockAnswer = jest.fn(async (..._args: unknown[]) => {});
jest.mock('@/services/punch-outbox', () => ({ outbox: { answer: (...args: unknown[]) => mockAnswer(...args) } }));
let mockQuestions: any[] = [];
const mockReady = { ready: async () => mockQuestions };
jest.mock('@/hooks/useClockOutQuestions', () => ({ useClockOutQuestions: () => mockReady }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { Text } from 'react-native';
import { TagClockOutQuestions } from '@/components/screens/clock/TagClockOutQuestions';

const ENTRY = { eventLogId: 'a', kind: 'tag' } as any;
const settle = () => act(async () => { await new Promise((r) => setTimeout(r, 0)); });
const show = async (sentAs?: string) => {
  render(<TagClockOutQuestions companyId="co" entry={ENTRY} sentAs={sentAs}><Text>RESULTADO</Text></TagClockOutQuestions>);
  await settle();
};
const press = async (text: string) => { await act(async () => { fireEvent.press(screen.getByText(text)); }); await settle(); };

beforeEach(() => {
  jest.clearAllMocks();
  mockQuestions = [{ questionId: 1, questionText: '¿Te lastimaste?', questionType: 'yes_no', isRequired: true, isActive: true }];
});

it('says the clock-out is in, asks, and keeps the answers with that punch', async () => {
  await show('server-id');
  expect(screen.getByText('Tu salida ya está anotada.')).toBeTruthy();
  expect(screen.queryByText('RESULTADO')).toBeNull();
  await press('Enviar respuestas');
  expect(mockAnswer).not.toHaveBeenCalled();
  await press('Sí');
  await press('Enviar respuestas');
  expect(mockAnswer).toHaveBeenCalledWith(ENTRY, [{ kioskQuestionId: 1, answerText: 'Yes' }], 'server-id');
  expect(screen.getByText('RESULTADO')).toBeTruthy();
});

it('shows the result at once when there is nothing to ask', async () => {
  mockQuestions = [];
  await show();
  expect(screen.getByText('RESULTADO')).toBeTruthy();
});

it('can be left without answering when nothing is required', async () => {
  mockQuestions[0].isRequired = false;
  await show();
  await press('Ahora no');
  expect(screen.getByText('RESULTADO')).toBeTruthy();
  expect(mockAnswer).not.toHaveBeenCalled();
});

it('does not tell the person to answer before clocking out, when it is already noted', async () => {
  await show();
  expect(screen.queryByText('Responde para marcar la salida')).toBeNull();
  expect(screen.getByText('Unas preguntas antes de irte')).toBeTruthy();
});

it('says each choice with its question, and what is required, to a screen reader', async () => {
  await show();
  expect(screen.getByLabelText('¿Te lastimaste? Sí')).toBeTruthy();
  expect(screen.getByLabelText('¿Te lastimaste? Obligatoria')).toBeTruthy();
});

it('shows that it is getting the questions, not the result, while they are on their way', async () => {
  const ready = mockReady.ready;
  mockReady.ready = () => new Promise(() => {});
  render(<TagClockOutQuestions companyId="co" entry={ENTRY}><Text>RESULTADO</Text></TagClockOutQuestions>);
  expect(screen.getByLabelText('Cargando…')).toBeTruthy();
  expect(screen.queryByText('RESULTADO')).toBeNull();
  mockReady.ready = ready;
});
