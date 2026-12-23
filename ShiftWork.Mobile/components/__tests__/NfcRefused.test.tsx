jest.mock('@expo/vector-icons', () => ({ Ionicons: 'Ionicons' }));
let mockLocale = 'es';
jest.mock('@/i18n', () => {
  const dicts: any = { es: require('@/i18n/translations/es').default, en: require('@/i18n/translations/en').default };
  return { useTranslation: () => ({ t: (key: string) => key.split('.').reduce((o: any, k) => o?.[k], dicts[mockLocale]) ?? key }) };
});

import { render, screen } from '@testing-library/react-native';
import { NfcPunchResultView } from '@/components/screens/nfc/NfcPunchResultView';

it.each(['review', 'already_in', 'not_in', 'unknown_tag'] as const)('%s says first that the punch was not accepted', (kind) => {
  for (const [locale, start] of [['es', /^No se aceptó la marca/], ['en', /^Punch not accepted/]] as const) {
    mockLocale = locale;
    const view = render(<NfcPunchResultView state={{ status: 'error', kind }} onRetry={() => {}} onDone={() => {}} />);
    expect(screen.getByText(start)).toBeTruthy();
    view.unmount();
  }
});

it('a tag that is not ours was never a punch', () => {
  mockLocale = 'en';
  render(<NfcPunchResultView state={{ status: 'error', kind: 'not_loqzen' }} onRetry={() => {}} onDone={() => {}} />);
  expect(screen.queryByText(/not accepted|office/)).toBeNull();
});
