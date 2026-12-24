jest.mock('expo-router', () => ({ useRouter: () => ({ navigate: jest.fn() }) }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
jest.mock('expo-status-bar', () => ({ StatusBar: () => null }));
jest.mock('react-native-safe-area-context', () => ({ useSafeAreaInsets: () => ({ top: 0, bottom: 0 }) }));
jest.mock('@react-native-async-storage/async-storage', () => ({ getItem: jest.fn().mockResolvedValue(null), setItem: jest.fn() }));
import { KeyboardAvoidingView, Platform } from 'react-native';
import { render, screen } from '@testing-library/react-native';
import { Page } from '@/components/kit';
import { FormScreen } from '@/components/screens/account/FormScreen';

const was = Platform.OS;
afterEach(() => { Platform.OS = was; });

// Android draws behind its keyboard, so nothing moves out of the way unless the screen does it.
it.each([['a screen of the app', <Page key="p">{null}</Page>], ['an account screen', <FormScreen key="f" title="x">{null}</FormScreen>]])('on Android %s makes room for the keyboard', (_name, screenUnderTest) => {
  Platform.OS = 'android';
  render(screenUnderTest);
  const room = screen.UNSAFE_getByType(KeyboardAvoidingView).props;
  expect(room.behavior).toBe('padding');
  expect(room.enabled).not.toBe(false);
});
