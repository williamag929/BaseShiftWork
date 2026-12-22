import { understand } from '../ask';

const now = new Date(2027, 0, 5, 10, 0); // a Tuesday
const day = (d: Date) => `${d.getFullYear()}-${d.getMonth() + 1}-${d.getDate()}`;
const off = (text: string) => { const a = understand(text, now); return a.kind === 'time_off' ? [a.type, day(a.start), day(a.end)] : a; };

it.each([
  ['Necesito el lunes libre', ['PTO', '2027-1-11', '2027-1-11']],
  ['I need Monday off', ['PTO', '2027-1-11', '2027-1-11']],
  ['quiero libre mañana', ['PTO', '2027-1-6', '2027-1-6']],
  ['pasado mañana no puedo ir', ['PTO', '2027-1-7', '2027-1-7']],
  ['Estoy enfermo hoy', ['Sick', '2027-1-5', '2027-1-5']],
  ['vacaciones del 18 al 22 de enero', ['Vacation', '2027-1-18', '2027-1-22']],
  ['vacation January 18 to 22', ['Vacation', '2027-1-18', '2027-1-22']],
  ['vacaciones del 30 de enero al 2 de febrero', ['Vacation', '2027-1-30', '2027-2-2']],
  ['día libre el 3 de enero', ['PTO', '2028-1-3', '2028-1-3']],
  ['libre de lunes a miércoles', ['PTO', '2027-1-11', '2027-1-13']],
  ['No puedo ir el lunes en la mañana', ['PTO', '2027-1-11', '2027-1-11']],
  ['mañana por la mañana no puedo ir', ['PTO', '2027-1-6', '2027-1-6']],
  ['time off from thursday to friday', ['PTO', '2027-1-7', '2027-1-8']],
])('%s', (text, want) => expect(off(text)).toEqual(want));

it('does not guess a day that was not said, or that does not exist', () => {
  expect(understand('necesito un día libre', now)).toEqual({ kind: 'time_off_no_day' });
  expect(understand('libre el 31 de febrero', now)).toEqual({ kind: 'time_off_no_day' });
});

it('answers about hours and shifts, and says when it does not understand', () => {
  expect(understand('¿Cuántas horas llevo?', now).kind).toBe('hours');
  expect(understand('How many hours this week', now).kind).toBe('hours');
  expect(understand('¿Dónde trabajo mañana?', now).kind).toBe('schedule');
  expect(understand('my schedule', now).kind).toBe('schedule');
  expect(understand('cuéntame un chiste', now).kind).toBe('unknown');
  expect(understand('  ', now).kind).toBe('unknown');
});
