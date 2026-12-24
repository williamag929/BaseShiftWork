const mockRouter = { canGoBack: jest.fn(() => true), back: jest.fn(), push: jest.fn(), replace: jest.fn() };
const mockPending: any[] = [];
const mockRetry = jest.fn(async () => {});
let mockUnreadable = false;
const mockToast = jest.fn();
jest.mock('expo-router', () => ({ useRouter: () => mockRouter }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@/components/ui', () => { const { Text } = require('react-native'); return { Button: ({ label, onPress }: any) => <Text onPress={onPress}>{label}</Text> }; });
jest.mock('@/hooks/useToast', () => ({ useToastStore: { getState: () => ({ show: mockToast }) } }));
jest.mock('@/i18n', () => ({ useTranslation: () => ({ t: (k: string, v?: any) => (v?.company ? `${k} ${v.company}` : k), locale: 'es' }) }));
jest.mock('@/store/authStore', () => ({ useAuthStore: { getState: () => ({ companyId: 'A', personId: 3, companies: [{ companyId: 'A', personId: 3, name: 'Techos' }, { companyId: 'B', personId: 9, name: 'Obras' }] }) } }));
jest.mock('@/services/account.service', () => ({ accountService: { deletionPreview: jest.fn(), deleteAccount: jest.fn() } }));
jest.mock('@/services/punch-outbox', () => ({ outbox: { retryNow: () => mockRetry(), getSnapshot: () => mockPending }, unreadableIsNew: async () => mockUnreadable }));
jest.mock('@/services/wipe', () => ({ wipeDevice: jest.fn(async () => {}) }));
jest.mock('@/services/deletion-sent', () => ({ markDeletionSent: jest.fn(async () => {}), clearDeletionSent: jest.fn(async () => {}) }));

import { ScrollView } from 'react-native';
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import DeleteAccountScreen from '@/app/account/delete';
import { accountService } from '@/services/account.service';
import { wipeDevice } from '@/services/wipe';
import { clearDeletionSent, markDeletionSent } from '@/services/deletion-sent';

const api = accountService as unknown as Record<string, jest.Mock>;
let client: QueryClient;
const preview = (o = {}) => ({ secondStepOn: false, companies: ['Techos'], closingCompanies: [], blockers: [], ...o });
const wait = () => act(async () => { await new Promise((r) => setTimeout(r, 30)); });
const show = async () => {
  client = new QueryClient({ defaultOptions: { queries: { retry: false, gcTime: Infinity } } });
  render(<QueryClientProvider client={client}><DeleteAccountScreen /></QueryClientProvider>);
  await wait();
};
const type = (label: string, value: string) => fireEvent.changeText(screen.getByLabelText(label), value);
const press = async (label: string) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await wait(); };

beforeEach(() => {
  jest.clearAllMocks();
  mockPending.length = 0;
  mockUnreadable = false;
  api.deletionPreview.mockResolvedValue(preview());
  api.deleteAccount.mockResolvedValue(undefined);
});
afterEach(() => client.clear());

it('says what goes and what stays, and deletes only after a second yes', async () => {
  await show();
  expect(screen.getByText('account.delete.erased_title')).toBeTruthy();
  expect(screen.getByText('account.delete.kept_title')).toBeTruthy();
  type('account.delete.password', 'tejas rojas 2027');
  await press('account.delete.submit');
  expect(api.deleteAccount).not.toHaveBeenCalled();
  await press('account.delete.confirm');
  expect(api.deleteAccount).toHaveBeenCalledWith('tejas rojas 2027', undefined);
  expect(wipeDevice).toHaveBeenCalledWith(expect.arrayContaining([{ companyId: 'A', personId: 3 }, { companyId: 'B', personId: 9 }]));
  expect(mockRouter.replace).toHaveBeenCalledWith('/(auth)/login');
  expect(mockToast).toHaveBeenCalledWith('account.delete.done', 'success', expect.any(Number));
});

it('asks for the code with a second step, and shows what the server refused', async () => {
  api.deletionPreview.mockResolvedValue(preview({ secondStepOn: true }));
  api.deleteAccount.mockRejectedValue({ statusCode: 400, code: 'wrong_code' });
  await show();
  type('account.delete.password', 'x'); type('account.delete.code', '123456');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  expect(api.deleteAccount).toHaveBeenCalledWith('x', '123456');
  expect(screen.getByText('account.error.wrong_code')).toBeTruthy();
  expect(wipeDevice).not.toHaveBeenCalled();
});

it.each(['clocked_in', 'only_admin'])('shows what stands in the way (%s) and offers no delete', async (code) => {
  api.deletionPreview.mockResolvedValue(preview({ blockers: [{ code, companyName: 'Techos' }] }));
  await show();
  expect(screen.getByText(`account.delete.blocked.${code} Techos`)).toBeTruthy();
  expect(screen.queryByText('account.delete.submit')).toBeNull();
});

it('warns that the company closes with the account', async () => {
  api.deletionPreview.mockResolvedValue(preview({ closingCompanies: ['Techos'] }));
  await show();
  expect(screen.getByText('account.delete.closes Techos')).toBeTruthy();
});

it('sends the kept punches first, and deletes nothing while one of theirs cannot go', async () => {
  mockPending.push({ companyId: 'A', personId: 3, status: 'pending' });
  await show();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  expect(mockRetry).toHaveBeenCalled();
  expect(screen.getByText('account.delete.unsent')).toBeTruthy();
  expect(api.deleteAccount).not.toHaveBeenCalled();
});

it('goes on once they went, and somebody else’s punches do not stop it', async () => {
  mockPending.push({ companyId: 'A', personId: 3, status: 'pending' }, { companyId: 'A', personId: 50, status: 'pending' });
  mockRetry.mockImplementationOnce(async () => { mockPending.shift(); });
  await show();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  expect(api.deleteAccount).toHaveBeenCalled();
});

it('does not delete over punches it could not read', async () => {
  mockUnreadable = true;
  await show();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  expect(screen.getByText('account.delete.unreadable')).toBeTruthy();
  expect(api.deleteAccount).not.toHaveBeenCalled();
});

it('says which company to switch to when the punch that cannot go is of another one', async () => {
  mockPending.push({ companyId: 'B', personId: 9, status: 'pending' });
  await show();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  expect(screen.getByText('account.delete.unsent_elsewhere Obras')).toBeTruthy();
  expect(api.deleteAccount).not.toHaveBeenCalled();
});

it.each([
  ['the answer is lost', { statusCode: 0 }, false],
  ['the server says no', { statusCode: 403, code: 'wrong_password' }, true],
])('remembers that it asked, and when %s acts accordingly', async (_, failure, forgotten) => {
  api.deleteAccount.mockRejectedValue(failure);
  await show();
  (clearDeletionSent as jest.Mock).mockClear();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  expect(markDeletionSent).toHaveBeenCalledWith(expect.arrayContaining([{ companyId: 'A', personId: 3 }]));
  expect((clearDeletionSent as jest.Mock).mock.calls.length > 0).toBe(forgotten);
});

it('lines up the second line of a point with its text', async () => {
  await show();
  expect(screen.getByText('account.delete.erased.account')).toBeTruthy();
});

it('names each record that will be erased when there is more than one', async () => {
  api.deletionPreview.mockResolvedValue(preview({ records: [{ name: 'Ana', companyName: 'Techos' }, { name: 'Ana B', companyName: 'Obras' }] }));
  await show();
  expect(screen.getByText('account.delete.records_title')).toBeTruthy();
  expect(screen.getByText('Ana B (Obras)')).toBeTruthy();
});

it('says why it was refused next to the button that was pressed, not above the lists', async () => {
  api.deleteAccount.mockRejectedValue({ statusCode: 403, code: 'wrong_password' });
  await show();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  await press('account.delete.confirm');
  const all = JSON.stringify(screen.toJSON());
  expect(all.indexOf('account.error.wrong_password')).toBeGreaterThan(all.indexOf('account.delete.kept_title'));
});

it('brings what to answer into view', async () => {
  const toEnd = jest.spyOn(ScrollView.prototype as any, 'scrollToEnd').mockImplementation(() => {});
  const grew = () => fireEvent(screen.UNSAFE_getByType(ScrollView), 'contentSizeChange', 300, 1500);
  await show();
  grew();
  expect(toEnd).not.toHaveBeenCalled();
  type('account.delete.password', 'x');
  await press('account.delete.submit');
  grew();
  expect(toEnd).toHaveBeenCalled();
  toEnd.mockRestore();
});
