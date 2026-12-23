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

it.each([
  ['No puedo ir a la nueva obra mañana', 'time_off'],
  ['I am sick tomorrow, cannot go to the new site', 'time_off'],
  ['No puedo ir al sitio nuevo el lunes', 'time_off'],
  ['add 2 days off next Friday', 'time_off'],
  ['horario de la nueva obra', 'schedule'],
  ['registrar mi salida', 'unknown'],
  ['registra mi entrada en la obra', 'unknown'],
])('"%s" adds nobody and no site', (text, kind) => expect(understand(text, now).kind).toBe(kind));

it.each([
  ['add Holly Day', { name: 'Holly Day' }],
  ['invite Tom Libre tom@x.com', { name: 'Tom Libre', email: 'tom@x.com' }],
  ['Agrega a María de la Cruz (maria@obra.com)', { name: 'María de la Cruz', email: 'maria@obra.com' }],
  ['Add John Smith, 305-555-0101 ext 4', { name: 'John Smith', phone: '' }],
  ['agrega a Juan juan@a.com juan@b.com', { name: 'Juan', email: '' }],
  ['agrega a Juan y Pedro', { name: '' }],
  ['add Juan, Pedro and Ana', { name: '' }],
  ['add John to the site', { name: '' }],
  ['agrega a Juan al sitio', { name: '' }],
  ['add somebody who works weekends at night', { name: '' }],
])('"%s" fills only what is sure', (text, want) => expect(understand(text, now)).toMatchObject({ kind: 'add_person', ...want }));

it.each([
  'Crea una solicitud de vacaciones para el lunes',
  'Agrega una solicitud de permiso para mañana',
  'Registra que estoy enfermo mañana',
  'Add me off on Friday',
  'Create a request for vacation on Monday',
])('"%s" is time off', (text) => expect(understand(text, now).kind).toBe('time_off'));

it.each(['Agrega vacaciones', 'add me off'])('"%s" takes no name from the time off', (text) => {
  const got = understand(text, now);
  if (got.kind === 'add_person') expect(got.name).toBe('');
});

it.each([
  ['Add a new site manager Laura Ruiz laura@x.com', { name: 'Laura Ruiz', email: 'laura@x.com' }],
  ['Agrega a Juan Pérez (305) 555-0101', { name: 'Juan Pérez', phone: '(305) 555-0101' }],
  ['Add John Smith +1 (305) 555-0101', { name: 'John Smith', phone: '+1 (305) 555-0101' }],
  ['Agrega una persona', { name: '', email: '', phone: '' }],
])('"%s" is a person', (text, want) => expect(understand(text, now)).toMatchObject({ kind: 'add_person', ...want }));

it.each([
  ['agrega una obra en Calle 5 #20-30', { name: '', address: 'Calle 5 #20-30' }],
  ['add a site at 12 Main St', { name: '', address: '12 Main St' }],
  ['Nuevo sitio Torre Norte en Calle 5 #20-30', { name: 'Torre Norte', address: 'Calle 5 #20-30' }],
  ['Nuevo sitio Parque en la Loma', { name: 'Parque en la Loma' }],
])('"%s" is a site with its name apart from its address', (text, want) => expect(understand(text, now)).toEqual({ kind: 'add_site', ...want }));
