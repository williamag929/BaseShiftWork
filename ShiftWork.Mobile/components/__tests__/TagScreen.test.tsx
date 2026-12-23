let mockState: any = { status: 'idle' };
let mockRender: () => void = () => {};
let mockRelaunch: () => void = () => {};
const mockHook = { punch: () => {}, reset: () => { if (mockState.status === 'success') { mockState = { status: 'sending' }; mockRender(); } } };
jest.mock('@/hooks/useNfcPunch', () => ({ useNfcPunch: () => ({ state: mockState, ...mockHook }) }));
jest.mock('@/hooks/useTagRelaunch', () => ({ useTagRelaunch: (_key: string, run: () => void) => { mockRelaunch = run; } }));
jest.mock('expo-router', () => ({
  Stack: { Screen: () => null }, useRouter: () => ({ replace: jest.fn() }), useLocalSearchParams: () => ({ tagKey: 'north-tower-key-0000001' }),
}));
jest.mock('@/services/session', () => ({ hasSession: async () => true }));
jest.mock('@/utils/storage.utils', () => ({ getCompanyId: async () => 'co', getUserData: async () => ({ personId: 1 }) }));
jest.mock('@/store/pendingTagStore', () => ({ usePendingTagStore: { getState: () => ({ setTagKey: jest.fn() }) } }));
jest.mock('@/components/screens/nfc/NfcPunchResultView', () => {
  const { Text } = require('react-native');
  return { NfcPunchResultView: () => <Text>RESULT</Text> };
});
jest.mock('@/components/screens/clock/TagClockOutQuestions', () => {
  const { Text, TextInput, View } = require('react-native');
  return { TagClockOutQuestions: ({ entry }: any) => <View><Text>ASKING {entry.eventLogId}</Text><TextInput accessibilityLabel="typed" /></View> };
});

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { useState } from 'react';
import NfcTapScreen from '@/app/t/[tagKey]';

function Host() {
  const [, set] = useState(0);
  mockRender = () => set((n) => n + 1);
  return <NfcTapScreen />;
}
const to = async (state: any) => { await act(async () => { mockState = state; mockRender(); }); };
const OUT = { status: 'success', result: { eventType: 'clockout', repeated: false, eventLogId: 'srv' }, entry: { eventLogId: 'a', eventType: 'clockout' } };

it('a second read of the same tag keeps the questions and what was typed', async () => {
  render(<Host />);
  await to(OUT);
  fireEvent.changeText(screen.getByLabelText('typed'), 'half an answer');
  await act(async () => { mockRelaunch(); });
  expect(screen.getByText('ASKING a')).toBeTruthy();
  await to({ status: 'success', result: { eventType: 'clockout', repeated: true, eventLogId: 'srv' }, entry: { eventLogId: 'b', eventType: 'clockout' } });
  expect(screen.getByText('ASKING a')).toBeTruthy();
});

it('a real clock-in afterwards is shown', async () => {
  render(<Host />);
  await to(OUT);
  await to({ status: 'success', result: { eventType: 'clockin', repeated: false, eventLogId: 'x' }, entry: { eventLogId: 'c', eventType: 'clockin' } });
  expect(screen.queryByText(/ASKING/)).toBeNull();
  expect(screen.getByText('RESULT')).toBeTruthy();
});
