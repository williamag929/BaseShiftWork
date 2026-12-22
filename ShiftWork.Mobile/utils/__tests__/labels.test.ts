import es from '@/i18n/translations/es';
import { labelOf } from '../labels';

const t = (key: string) => (key.split('.').reduce<any>((o, k) => o?.[k], es) as string) ?? key;

it('says in the language of the person what the server answers in English', () => {
  expect(labelOf(t, 'status', 'Published')).toBe('Publicado');
  expect(labelOf(t, 'event', 'clock_in')).toBe('Entrada');
  expect(labelOf(t, 'time_off_type', 'Vacation')).toBe('Vacaciones');
});

it('keeps the word of the server when it has no translation, and nothing when there is no word', () => {
  expect(labelOf(t, 'status', 'OnHold')).toBe('OnHold');
  expect(labelOf(t, 'status', null)).toBe('');
});
