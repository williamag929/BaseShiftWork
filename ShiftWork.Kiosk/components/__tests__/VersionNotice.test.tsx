import { act, create } from 'react-test-renderer';
import { Text } from 'react-native';

const mockCheck = jest.fn();
jest.mock('@tanstack/react-query', () => ({ useQuery: () => ({ data: mockCheck() }) }));
jest.mock('@/i18n', () => ({ useTranslation: () => ({ t: (key: string) => key }) }));
jest.mock('@expo/vector-icons', () => ({ Ionicons: () => null }));

import { VersionNotice } from '../VersionNotice';

const texts = (place: 'idle' | 'admin') => {
  let screen: ReturnType<typeof create>;
  act(() => { screen = create(<VersionNotice place={place} />); });
  return screen!.root.findAllByType(Text).map((node) => node.props.children);
};

it.each(['update', 'required'])('when %s, tells the manager in setup and asks people to tell them on the idle screen', (state) => {
  mockCheck.mockReturnValue({ state });
  expect(texts('idle')).toEqual(['kiosk_app.update_tell_manager']);
  expect(texts('admin')).toEqual([state === 'required' ? 'kiosk_app.update_required' : 'kiosk_app.update_available']);
});

it.each([undefined, { state: 'ok' }])('says nothing for %p', (check) => {
  mockCheck.mockReturnValue(check);
  expect(texts('idle')).toEqual([]);
  expect(texts('admin')).toEqual([]);
});
