jest.mock('@/utils/storage.utils', () => ({
  clearAllStorage: jest.fn().mockResolvedValue(undefined), clearActiveClockInAt: jest.fn().mockResolvedValue(undefined),
  saveUserData: jest.fn().mockResolvedValue(undefined), saveCompanyId: jest.fn().mockResolvedValue(undefined),
  getUserData: jest.fn(), getCompanyId: jest.fn(),
}));
jest.mock('@/services/session', () => ({ save: jest.fn(), clear: jest.fn(), hasSession: jest.fn(), isAccountSession: jest.fn() }));
jest.mock('@/services/account.service', () => ({ accountService: { me: jest.fn(), signOut: jest.fn() } }));
jest.mock('@/services/notification.service', () => ({ notificationService: { removeDeviceToken: jest.fn() } }));

import { accountService } from '@/services/account.service';
import { notificationService } from '@/services/notification.service';
import * as session from '@/services/session';
import * as storage from '@/utils/storage.utils';
import { useAuthStore } from '../authStore';

const me = accountService.me as jest.Mock, signOut = accountService.signOut as jest.Mock, removeToken = notificationService.removeDeviceToken as jest.Mock;
const A = { companyId: 'A', name: 'Techos', roles: ['Admin'], personId: 1 }, B = { companyId: 'B', name: 'Otra', roles: [], personId: 22 };
const tokens = { accessToken: 'a', renewalToken: 'r', accessExpiresAt: '', sessionExpiresAt: '' };
const now = () => useAuthStore.getState();

describe('useAuthStore', () => {
  beforeEach(async () => {
    jest.clearAllMocks();
    (session.isAccountSession as jest.Mock).mockResolvedValue(true);
    signOut.mockResolvedValue(undefined);
    removeToken.mockResolvedValue(undefined);
    me.mockResolvedValue({ email: 'ana@x.com', displayName: 'Ana', companies: [A, B] });
    await now().forget();
    jest.clearAllMocks();
  });

  it('entering loads the companies, and nobody is signed in until one is chosen', async () => {
    await expect(now().enter(tokens)).resolves.toEqual([A, B]);
    expect(session.save).toHaveBeenCalledWith(tokens);
    expect(now().personId).toBeNull();
  });

  it('entering without an answer leaves no half session', async () => {
    me.mockRejectedValue({ statusCode: 0 });
    await expect(now().enter(tokens)).rejects.toBeDefined();
    expect(session.clear).toHaveBeenCalled();
  });

  it('changing company changes the employee record with it', async () => {
    await now().enter(tokens);
    await now().selectCompany(A);
    await now().selectCompany(B);
    expect([now().companyId, now().personId]).toEqual(['B', 22]);
    expect(storage.saveCompanyId).toHaveBeenLastCalledWith('B');
    expect(storage.saveUserData).toHaveBeenLastCalledWith(expect.objectContaining({ personId: 22 }));
  });

  it('restores somebody from the older sign-in', async () => {
    (session.hasSession as jest.Mock).mockResolvedValue(true);
    (storage.getUserData as jest.Mock).mockResolvedValue({ personId: '7', email: 'ana@x.com', name: 'Ana' });
    (storage.getCompanyId as jest.Mock).mockResolvedValue('A');
    await expect(now().restore()).resolves.toBe('person');
    expect([now().personId, now().companyId, now().companies]).toEqual([7, 'A', []]);
  });

  it('knows when the app was closed before choosing a company', async () => {
    (session.hasSession as jest.Mock).mockResolvedValue(true);
    (storage.getUserData as jest.Mock).mockResolvedValue(null);
    await expect(now().restore()).resolves.toBe('company');
    (session.hasSession as jest.Mock).mockResolvedValue(false);
    await expect(now().restore()).resolves.toBe('nobody');
  });

  it('signing out stops notifications, ends the session and clears the phone', async () => {
    useAuthStore.setState({ companyId: 'A', personId: 1, deviceToken: 'push' });
    await now().signOut();
    expect(removeToken).toHaveBeenCalledWith('A', 1, 'push');
    expect(signOut).toHaveBeenCalled();
    expect(session.clear).toHaveBeenCalled();
    expect(now().personId).toBeNull();
  });

  it('signing out without signal clears the phone, and soon', async () => {
    jest.useFakeTimers();
    useAuthStore.setState({ companyId: 'A', personId: 1, deviceToken: 'push' });
    removeToken.mockReturnValue(new Promise(() => {}));
    const done = now().signOut();
    await jest.advanceTimersByTimeAsync(4000);
    await done;
    jest.useRealTimers();
    expect(session.clear).toHaveBeenCalled();
    expect(now().personId).toBeNull();
  });
});
