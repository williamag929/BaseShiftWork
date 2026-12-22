const mockRouter = { replace: jest.fn(), push: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter }));
jest.mock('expo-haptics', () => ({ notificationAsync: jest.fn(), NotificationFeedbackType: { Success: 's', Error: 'e' } }));
jest.mock('@/services/account.service', () => ({ accountService: { signIn: jest.fn() } }));
jest.mock('@/store/authStore', () => { const s = { enter: jest.fn(), selectCompany: jest.fn() }; return { useAuthStore: { getState: () => s } }; });

import { act, renderHook } from '@testing-library/react-native';
import { useLogin } from '@/hooks/useLogin';
import { accountService } from '@/services/account.service';
import { useAuthStore } from '@/store/authStore';

const signIn = accountService.signIn as jest.Mock;
const { enter, selectCompany } = useAuthStore.getState() as unknown as { enter: jest.Mock; selectCompany: jest.Mock };
const A = { companyId: 'A', name: 'A', roles: [], personId: 1 };
const login = async () => {
  const { result } = renderHook(() => useLogin());
  await act(() => result.current.handleLogin({ email: ' ana@x.com ', password: 'tejas rojas 2027' }));
  return result.current;
};

describe('useLogin', () => {
  beforeEach(() => { jest.clearAllMocks(); signIn.mockResolvedValue({ accessToken: 'a' }); });

  it('goes straight in with one company', async () => {
    enter.mockResolvedValue([A]);
    await login();
    expect(signIn).toHaveBeenCalledWith('ana@x.com', 'tejas rojas 2027');
    expect(selectCompany).toHaveBeenCalledWith(A);
    expect(mockRouter.replace).toHaveBeenCalledWith('/(tabs)/dashboard');
  });

  it.each([['several companies', [A, { ...A, companyId: 'B' }]], ['no employee record', [{ ...A, personId: null }]], ['no company', []]])(
    'asks which one with %s', async (_, companies) => {
      enter.mockResolvedValue(companies);
      await login();
      expect(selectCompany).not.toHaveBeenCalled();
      expect(mockRouter.replace).toHaveBeenCalledWith('/(auth)/company-select');
    });

  it('asks for the code when there is a second step', async () => {
    signIn.mockResolvedValue({ secondStep: true, ticket: 'T' });
    await login();
    expect(enter).not.toHaveBeenCalled();
    expect(mockRouter.push).toHaveBeenCalledWith({ pathname: '/(auth)/code', params: { ticket: 'T' } });
  });

  it('says something different for a wrong password, a lock and no signal', async () => {
    const said = [];
    for (const statusCode of [401, 429, 0]) { signIn.mockRejectedValue({ statusCode }); said.push((await login()).error); }
    expect(new Set(said).size).toBe(3);
    expect(said.every(Boolean)).toBe(true);
  });
});
