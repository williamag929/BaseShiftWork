jest.mock('@react-native-async-storage/async-storage', () => ({ getItem: jest.fn().mockResolvedValue('es'), setItem: jest.fn() }));
import { Text } from 'react-native';
import { render, screen } from '@testing-library/react-native';
import { LocaleProvider, useTranslation } from '@/i18n';
import { formatDay } from '@/utils/date.utils';

const seen: string[] = [];
function Day() {
  const { t } = useTranslation();
  const line = `${t('common.yes')} ${formatDay(new Date(2027, 0, 11))}`;
  seen.push(line);
  return <Text>{line}</Text>;
}

it('writes words and dates in the same language, from the first drawing', async () => {
  render(<LocaleProvider><Day /></LocaleProvider>);
  await screen.findByText(/^Sí lun/);
  expect(seen.filter((s) => s.startsWith('Sí') && !/lun/.test(s))).toEqual([]);
});
