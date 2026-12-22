jest.mock('expo-router', () => ({ useRouter: () => ({ back: jest.fn() }), useLocalSearchParams: () => ({ id: 's1' }) }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-haptics', () => ({ notificationAsync: jest.fn(), impactAsync: jest.fn(), ImpactFeedbackStyle: {}, NotificationFeedbackType: {} }));
jest.mock('expo-speech', () => ({ speak: jest.fn(), stop: jest.fn() }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@tanstack/react-query', () => ({ useQueryClient: () => ({ invalidateQueries: jest.fn() }) }));
jest.mock('@/i18n', () => ({ useTranslation: () => ({ t: (k: string) => k, locale: 'es' }) }));
jest.mock('@/store/authStore', () => ({ useAuthStore: () => ({ companyId: '1' }) }));
jest.mock('@/services/safety.service', () => ({
  safetyService: {
    getById: jest.fn().mockResolvedValue({ safetyContentId: 's1', title: 'Techos', type: 'ToolboxTalk', textContent: 'Corta.', isAcknowledgmentRequired: true, isAcknowledgedByCurrentUser: false }),
    acknowledge: jest.fn().mockResolvedValue(undefined),
  },
}));
import { act, fireEvent, render, screen } from '@testing-library/react-native';
import SafetyDetailScreen from '@/app/safety/[id]';
import { safetyService } from '@/services/safety.service';

const open = async (textHeight: number) => {
  jest.clearAllMocks();
  render(<SafetyDetailScreen />);
  await screen.findByText('Techos');
  const scroll = screen.getByTestId('talk');
  fireEvent(scroll, 'layout', { nativeEvent: { layout: { height: 600 } } });
  fireEvent(scroll, 'contentSizeChange', 300, textHeight);
  await act(async () => { fireEvent.press(screen.getByText('safety_detail.i_acknowledge')); });
};

it('lets a person sign a talk that fits on the screen, where there is nothing to scroll', async () => {
  await open(500);
  expect(safetyService.acknowledge).toHaveBeenCalledWith('1', 's1');
});

it('still asks to reach the end of a long one', async () => {
  await open(2000);
  expect(safetyService.acknowledge).not.toHaveBeenCalled();
});
