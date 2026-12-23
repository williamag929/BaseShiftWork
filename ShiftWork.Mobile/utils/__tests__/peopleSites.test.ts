import { isEmail, parsePosition, sameContact, siteNameTaken } from '../peopleSites';

const people = [{ email: 'Ana@Obra.com ', phoneNumber: '+1 (305) 555-0101' }, { email: '', phoneNumber: null }];

it('finds the same email or the same phone, however they were typed', () => {
  expect(sameContact(people, ' ana@obra.com', '')).toBe('email');
  expect(sameContact(people, 'otra@obra.com', '305 555 0101')).toBe('phone');
  expect(sameContact(people, 'otra@obra.com', '')).toBeNull();
  expect(sameContact(people, '', '555')).toBeNull();
});

it('reads a typed position and refuses one that is not on the map', () => {
  expect(parsePosition(' 25.7617, -80.1918 ')).toEqual({ latitude: 25.7617, longitude: -80.1918 });
  expect(parsePosition('25.7617 -80.1918')).toEqual({ latitude: 25.7617, longitude: -80.1918 });
  for (const bad of ['', '25.7', 'north, west', '95, 10', '10, 200', '0, 0']) expect(parsePosition(bad)).toBeNull();
});

it('knows an email and a site name that is already used', () => {
  expect(isEmail('a@b.co')).toBe(true);
  expect(isEmail('a@b')).toBe(false);
  expect(siteNameTaken([{ name: 'Torre Norte' }], ' torre norte ')).toBe(true);
  expect(siteNameTaken([{ name: 'Torre Norte' }], 'Torre Sur')).toBe(false);
});
