import { create } from 'zustand';
import { accountService, type MyCompany } from '@/services/account.service';
import { notificationService } from '@/services/notification.service';
import * as session from '@/services/session';
import { forgetMyHours } from '@/services/my-hours.service';
import type { SessionTokens } from '@/services/session';
import { clearActiveClockInAt, clearAllStorage, getCompanyId, getUserData, saveCompanyId, saveUserData } from '@/utils/storage.utils';

interface AuthState {
  name: string | null;
  photoUrl: string | null;
  companyId: string;
  personId: number | null;
  personEmail: string | null;
  deviceToken: string | null;
  /** Empty with the older sign-in, which knows one company only. */
  companies: MyCompany[];
  /** This start of the app found somebody signed in. */
  restored: boolean;
  setCompanyId: (companyId: string) => void;
  setPersonId: (personId: number | null) => void;
  setDeviceToken: (token: string | null) => void;
  setPersonProfile: (p: { email?: string | null; name?: string | null; photoUrl?: string | null }) => void;
  /** Starts a session and loads whose it is. Nobody is signed in until a company is chosen. */
  enter: (tokens: SessionTokens) => Promise<MyCompany[]>;
  /** The company and the employee record in it always change together. */
  selectCompany: (company: MyCompany) => Promise<void>;
  /** Reads who was signed in when the app starts. "company": the app was closed before choosing one. */
  restore: () => Promise<'person' | 'company' | 'nobody'>;
  signOut: () => Promise<void>;
  /** Clears this phone, without telling the server. */
  forget: () => Promise<void>;
}

const getDefaultCompanyId = () =>
  (process.env.EXPO_PUBLIC_DEFAULT_COMPANY_ID as string) || 'your-company-id';

const nobody = () => ({
  personId: null, personEmail: null, name: null, photoUrl: null, deviceToken: null, companies: [] as MyCompany[], restored: false,
  companyId: getDefaultCompanyId(),
});

/** With poor signal, signing out must not leave the person waiting. */
const SIGN_OUT_WAIT_MS = 4000;

export const useAuthStore = create<AuthState>((set, get) => ({
  ...nobody(),
  setCompanyId: (companyId) => set({ companyId }),
  setPersonId: (personId) => set({ personId }),
  setDeviceToken: (token) => set({ deviceToken: token }),
  setPersonProfile: ({ email, name, photoUrl }) =>
    set((s) => ({
      personEmail: email ?? s.personEmail,
      name: name ?? s.name,
      photoUrl: photoUrl ?? s.photoUrl,
    })),
  enter: async (tokens) => {
    await session.save(tokens);
    try {
      const me = await accountService.me();
      set({ companies: me.companies, personEmail: me.email, name: me.displayName });
      return me.companies;
    } catch (error) {
      await session.clear();
      throw error;
    }
  },
  selectCompany: async (company) => {
    const { personEmail, name, companies } = get();
    await saveUserData({ personId: company.personId, email: personEmail, name, companies });
    await saveCompanyId(company.companyId);
    await clearActiveClockInAt();
    set({ companyId: company.companyId, personId: company.personId, photoUrl: null });
  },
  restore: async () => {
    const [signedIn, user, companyId] = await Promise.all([session.hasSession(), getUserData(), getCompanyId()]);
    if (!signedIn) return 'nobody';
    if (!user?.personId) return 'company';
    set((s) => ({
      personId: Number(user.personId), personEmail: user.email ?? null, name: user.name ?? null,
      restored: true, companies: user.companies ?? [], companyId: companyId ?? s.companyId,
    }));
    return 'person';
  },
  signOut: async () => {
    const { companyId, personId, deviceToken } = get();
    const tellServer = async () => {
      if (deviceToken && companyId && personId) await notificationService.removeDeviceToken(companyId, personId, deviceToken).catch(() => {});
      if (await session.isAccountSession()) await accountService.signOut().catch(() => {});
    };
    await Promise.race([tellServer().catch(() => {}), new Promise((done) => setTimeout(done, SIGN_OUT_WAIT_MS))]);
    await get().forget();
  },
  forget: async () => {
    await session.clear();
    await clearAllStorage();
    // Failing to delete them must not keep the person signed in.
    await forgetMyHours().catch(() => {});
    await clearActiveClockInAt();
    set(nobody());
  },
}));
