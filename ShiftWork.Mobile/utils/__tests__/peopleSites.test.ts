import { emailOwner, isEmail, parsePosition, phoneOwner, siteNameTaken } from '../peopleSites';

const people = [{ name: 'Ana', email: 'Ana@Obra.com ', phoneNumber: '+1 (305) 555-0101' }, { name: 'Bo', email: '', phoneNumber: null }];

it('finds the same email or the same phone, however they were typed', () => {
  expect(emailOwner(people, ' ana@obra.com')?.name).toBe('Ana');
  expect(emailOwner(people, '')).toBeUndefined();
  expect(phoneOwner(people, '305 555 0101')?.name).toBe('Ana');
  expect(phoneOwner(people, '')).toBeUndefined();
  expect(phoneOwner(people, '555')).toBeUndefined();
  expect(phoneOwner(people, '(305) 555-0101 ext. 4')?.name).toBe('Ana');
  expect(phoneOwner([{ phoneNumber: '+57 300 123 4567' }], '300 123 4567')).toBeUndefined();
});

it('reads a typed position and refuses one that is not on the map', () => {
  expect(parsePosition(' 25.7617, -80.1918 ')).toEqual({ latitude: 25.7617, longitude: -80.1918 });
  expect(parsePosition('25.7617 -80.1918')).toEqual({ latitude: 25.7617, longitude: -80.1918 });
  for (const bad of ['', '25.7', 'north, west', '95, 10', '10, 200', '0, 0']) expect(parsePosition(bad)).toBeNull();
});

it('knows an email and a site name that is already used', () => {
  expect(isEmail('a@b.co')).toBe(true);
  for (const bad of ['a@b', 'a(x)@b.co', '<a@b.co>', 'a@b.co,', 'a..b@c.co', '.a@c.co']) expect(isEmail(bad)).toBe(false);
  expect(isEmail("o'neil+1@obra.com.co")).toBe(true);
  expect(siteNameTaken([{ name: 'Torre Norte' }], ' torre norte ')).toBe(true);
  expect(siteNameTaken([{ name: 'Torre Norte' }], 'Torre Sur')).toBe(false);
});
