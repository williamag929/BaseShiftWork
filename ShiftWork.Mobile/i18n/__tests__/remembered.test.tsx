const mockKept: Record<string, string> = {};
jest.mock('@react-native-async-storage/async-storage', () => ({
  getItem: jest.fn(async (key: string) => mockKept[key] ?? null),
  setItem: jest.fn(async (key: string, value: string) => { mockKept[key] = value; }),
}));
import { useEffect } from 'react';
import { Text } from 'react-native';
import { act, render, screen } from '@testing-library/react-native';
import { LocaleProvider, translate, useTranslation } from '@/i18n';

function Word({ company, own }: { company?: string; own?: 'en' | 'es' }) {
  const { t, applyServerLocale, setLocale } = useTranslation();
  useEffect(() => { if (company) applyServerLocale(company); if (own) setLocale(own); }, []); // eslint-disable-line react-hooks/exhaustive-deps
  return <Text>{t('common.yes')}</Text>;
}
const open = async (word = <Word />) => {
  const { unmount } = render(<LocaleProvider>{word}</LocaleProvider>);
  await act(async () => { await new Promise((r) => setTimeout(r, 20)); });
  return unmount;
};
beforeEach(() => { Object.keys(mockKept).forEach((k) => delete mockKept[k]); });

it('opens without signal in the language the company gave last time', async () => {
  (await open(<Word company="es-MX" />))();
  await open();
  expect(screen.getByText('Sí')).toBeTruthy();
  expect(await translate('common.yes')).toBe('Sí');
});

it("a person's own choice still wins over the company's", async () => {
  (await open(<Word company="es" />))();
  (await open(<Word own="en" />))();
  await open(<Word company="es" />);
  expect(screen.getByText('Yes')).toBeTruthy();
});
