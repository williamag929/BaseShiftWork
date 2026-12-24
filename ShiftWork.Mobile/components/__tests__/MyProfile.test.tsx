const mockRouter = { navigate: jest.fn(), push: jest.fn(), replace: jest.fn() };
jest.mock('expo-router', () => ({ useRouter: () => mockRouter, useLocalSearchParams: () => ({}), useFocusEffect: () => {} }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('expo-constants', () => ({ expoConfig: { extra: {} } }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
const mockSetLocale = jest.fn();
jest.mock('@/i18n', () => {
  const es = require('@/i18n/translations/es').default;
  const t = (key: string, vars: any = {}) => {
    const text = key.split('.').reduce((o: any, k) => o?.[k], es) ?? key;
    return Object.entries(vars).reduce((s: string, [k, v]) => s.split(`{{${k}}}`).join(String(v)), text);
  };
  return { useTranslation: () => ({ t, locale: 'es', setLocale: mockSetLocale }) };
});
const mockSetPerson = jest.fn();
jest.mock('@/store/authStore', () => ({ useAuthStore: (pick?: any) => { const s = { companyId: '1', personId: 5, name: 'Ana', companies: [], setPersonProfile: mockSetPerson, signOut: jest.fn() }; return pick ? pick(s) : s; } }));
jest.mock('@/services/api-client', () => ({ apiClient: { get: jest.fn(), put: jest.fn(), patch: jest.fn(), post: jest.fn() } }));
jest.mock('@/services', () => ({ biometricAuthService: { isAvailable: async () => false, isEnabled: async () => false, typeName: async () => 'x' }, peopleService: {} }));
jest.mock('@/services/upload.service', () => ({ uploadPhoto: jest.fn() }));
jest.mock('@/hooks/useMyHours', () => ({ useMyHours: () => ({ week: undefined, savedAt: null }) }));
jest.mock('@/hooks/useAccess', () => ({ useAccess: () => ({ can: () => false, manages: false }) }));
let mockBalance = 40;
jest.mock('@/hooks/useContent', () => ({ usePtoBalance: () => ({ data: mockBalance }) }));
jest.mock('@/hooks/useWaitingPunches', () => ({ useWaitingPunches: () => [] }));
jest.mock('@/components/screens/profile/AccountEntry', () => ({ AccountRows: () => null }));

import { act, fireEvent, render, screen } from '@testing-library/react-native';
import ProfileScreen from '@/app/(tabs)/profile';
import { ProfileInfoSection } from '@/components/screens/profile/ProfileInfoSection';
import { useProfile } from '@/hooks/useProfile';
import { useToastStore } from '@/hooks/useToast';
import { apiClient } from '@/services/api-client';
import { uploadPhoto } from '@/services/upload.service';
import { setDateLocale } from '@/utils/date.utils';

const api = apiClient as unknown as Record<'get' | 'put' | 'patch', jest.Mock>;
const mine = { canEditName: true, name: 'Ana Ruiz', email: 'ana@obra.com', phoneNumber: '555 0100 200', preferredLanguage: 'es', photoUrl: null, employeeNumber: '00042' };
const URL = '/api/companies/1/my-profile';

const settle = () => act(async () => { await new Promise((r) => setTimeout(r, 40)); });
const press = async (label: string) => { await act(async () => { fireEvent.press(screen.getByText(label)); }); await settle(); };
function MyData() { return <ProfileInfoSection profile={useProfile()} />; }
const toasts = () => useToastStore.getState().toasts.map((x) => x.message);

beforeEach(() => {
  jest.clearAllMocks();
  useToastStore.setState({ toasts: [] });
  api.get.mockResolvedValue(mine);
  api.patch.mockResolvedValue(mine);
});

it('writes the time-off balance with the decimals of the language', async () => {
  setDateLocale('es');
  mockBalance = 20.49;
  render(<ProfileScreen />);
  await settle();

  expect(screen.getByText('20,49 horas')).toBeTruthy();
  mockBalance = 40;
  setDateLocale('en');
});

describe('one’s own data', () => {
  it('is read from one’s own record, with the e-mail shown and not editable', async () => {
    render(<MyData />);
    await settle();

    expect(api.get.mock.calls[0][0]).toBe(URL);
    expect(screen.getByText('ana@obra.com')).toBeTruthy();
    expect(screen.queryByDisplayValue('ana@obra.com')).toBeNull();
    expect(screen.getByText('00042')).toBeTruthy();
  });

  it('saves the name and the phone, and only those', async () => {
    render(<MyData />);
    await settle();

    await press('Editar');
    fireEvent.changeText(screen.getByDisplayValue('555 0100 200'), '555 0100 999');
    await press('Guardar cambios');

    expect(api.patch).toHaveBeenCalledWith(URL, { name: 'Ana Ruiz', phoneNumber: '555 0100 999' });
    expect(api.put).not.toHaveBeenCalled();
    expect(toasts()).toContain('Cambios guardados.');
  });

  it('shows the name of the payroll record without letting it be changed by who may not', async () => {
    api.get.mockResolvedValue({ ...mine, canEditName: false });
    render(<MyData />);
    await settle();

    await press('Editar');
    expect(screen.queryByDisplayValue('Ana Ruiz')).toBeNull();
    expect(screen.getByText('Ana Ruiz')).toBeTruthy();
    expect(screen.getByText('Pide a tu gerente que lo corrija.')).toBeTruthy();
    fireEvent.changeText(screen.getByDisplayValue('555 0100 200'), '555 0100 999');
    await press('Guardar cambios');

    expect(api.patch).toHaveBeenCalledWith(URL, { phoneNumber: '555 0100 999' });
  });

  it('changes one’s own photo on one’s own record', async () => {
    (uploadPhoto as jest.Mock).mockResolvedValue('https://shiftwork-photos.s3.amazonaws.com/me.jpg');
    let profile!: ReturnType<typeof useProfile>;
    function Probe() { profile = useProfile(); return null; }
    render(<Probe />);
    await settle();

    await act(async () => { await profile.handlePhotoCapture('file:///me.jpg'); });

    expect(api.patch).toHaveBeenCalledWith(URL, { photoUrl: 'https://shiftwork-photos.s3.amazonaws.com/me.jpg' });
    expect(toasts()).toContain('Foto actualizada.');
  });

  it('says when the save failed', async () => {
    api.patch.mockRejectedValue({ statusCode: 500 });
    render(<MyData />);
    await settle();

    await press('Editar');
    await press('Guardar cambios');

    expect(toasts()).toContain('Tus cambios no se guardaron.');
  });

  it('keeps the language on one’s own record, and says when the server did not', async () => {
    render(<ProfileScreen />);
    await settle();
    await press('English');
    expect(api.patch).toHaveBeenCalledWith(URL, { preferredLanguage: 'en' });
    expect(toasts()).toEqual([]);

    api.patch.mockRejectedValue({ statusCode: 500 });
    await press('English');

    expect(mockSetLocale).toHaveBeenCalledWith('en');
    expect(toasts()).toEqual(['El idioma cambió en este teléfono, pero no se guardó en tu cuenta.']);
  });
});
