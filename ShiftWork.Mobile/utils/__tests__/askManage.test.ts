import { understand } from '../ask';

const now = new Date(2027, 0, 5, 10, 0);

it.each([
  ['Agrega a María López maria@obra.com', { name: 'María López', email: 'maria@obra.com', phone: '' }],
  ['Invita a juan@obra.com', { name: '', email: 'juan@obra.com', phone: '' }],
  ['Add John Smith 305-555-0101', { name: 'John Smith', email: '', phone: '305-555-0101' }],
  ['nuevo empleado Pedro Ruiz', { name: 'Pedro Ruiz', email: '', phone: '' }],
  ['agregar una persona', { name: '', email: '', phone: '' }],
  ['invite a new worker', { name: '', email: '', phone: '' }],
])('%s is a person to add', (text, want) => expect(understand(text, now)).toEqual({ kind: 'add_person', ...want }));

it.each([
  ['Nuevo sitio Torre Norte', 'Torre Norte'],
  ['agrega una obra llamada Puente Sur', 'Puente Sur'],
  ['add a site called North Tower', 'North Tower'],
  ['crear sitio', ''],
])('%s is a site to add', (text, name) => expect(understand(text, now)).toEqual({ kind: 'add_site', name }));

it('leaves time off, hours and shifts as they were', () => {
  expect(understand('add a day off Monday', now).kind).toBe('time_off');
  expect(understand('agrega mis vacaciones el lunes', now).kind).toBe('time_off');
  expect(understand('¿Dónde trabajo en la obra nueva?', now).kind).not.toBe('add_site');
  expect(understand('add hours', now).kind).toBe('hours');
});
