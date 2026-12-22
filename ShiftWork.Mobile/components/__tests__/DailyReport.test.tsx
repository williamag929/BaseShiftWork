jest.mock('expo-router', () => ({ useRouter: () => ({ navigate: jest.fn() }) }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ impactAsync: jest.fn(), notificationAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-image-picker', () => ({}));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@react-native-async-storage/async-storage', () => ({ getItem: jest.fn().mockResolvedValue(null), setItem: jest.fn().mockResolvedValue(undefined) }));
jest.mock('@/i18n', () => { const t = (k: string) => k; return { useTranslation: () => ({ t, locale: 'es' }) }; });
jest.mock('@/hooks/useAccess', () => ({ useAccess: () => ({ can: () => true, manages: true }) }));
jest.mock('@/store/authStore', () => ({ useAuthStore: () => ({ companyId: 'c' }) }));
jest.mock('@/services/location.service', () => ({ locationService: { getLocations: jest.fn() } }));
jest.mock('@/services/daily-report.service', () => ({ dailyReportService: { getReport: jest.fn() } }));
import { render, screen, waitFor } from '@testing-library/react-native';
import DailyReportScreen from '@/app/(tabs)/daily-report';
import { dailyReportService } from '@/services/daily-report.service';
import { locationService } from '@/services/location.service';

const sites = locationService.getLocations as jest.Mock;
const report = dailyReportService.getReport as jest.Mock;
beforeEach(() => { jest.clearAllMocks(); report.mockResolvedValue({ reportId: 'r', status: 'Draft', media: [], totalEmployees: 2, totalHours: 16 }); });

it('opens the report of the first site in use', async () => {
  sites.mockResolvedValue([{ locationId: 1, name: 'Vieja', status: 'Inactive' }, { locationId: 2, name: 'Broadway', status: 'Active' }]);
  render(<DailyReportScreen />);
  await waitFor(() => expect(report).toHaveBeenCalledWith('c', 2, expect.stringMatching(/^\d{4}-\d\d-\d\d$/)));
  await waitFor(() => expect(screen.queryByText('daily_report.not_found')).toBeNull());
});

it('says the sites could not be read, not that there is no report', async () => {
  sites.mockRejectedValue(new Error('down'));
  render(<DailyReportScreen />);
  expect(await screen.findByText('daily_report.load_failed')).toBeTruthy();
});
