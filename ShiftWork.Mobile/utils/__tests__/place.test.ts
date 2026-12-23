import { placeName, searchZones, timeThere, zoneOf, sameClock, sameZone } from '../place';

it('tells the zone from the position', () => {
  expect(zoneOf({ latitude: 4.711, longitude: -74.0721 })).toBe('America/Bogota');
  expect(zoneOf({ latitude: 40.75, longitude: -73.87 })).toBe('America/New_York');
});

it('names a zone as a place, in the person’s language', () => {
  expect(placeName('America/New_York', 'es')).toBe('Nueva York');
  expect(placeName('America/Bogota', 'es')).toBe('Bogotá');
  expect(placeName('America/Argentina/Buenos_Aires', 'en')).toBe('Buenos Aires');
});

it('says the time there', () => {
  const now = new Date('2026-12-23T19:40:00Z');
  expect(timeThere('America/New_York', 'en', now)).toMatch(/2:40\sPM/);
  expect(timeThere('America/Bogota', 'es', now)).toMatch(/2:40\sp/);
});

it('finds any zone by city or country, with or without accents', () => {
  expect(searchZones('', 'es')).toContain('America/Bogota');
  expect(searchZones('bogota', 'es')).toEqual(['America/Bogota']);
  expect(searchZones('colombia', 'es')).toEqual(['America/Bogota']);
  expect(searchZones('nueva york', 'es')).toContain('America/New_York');
  expect(searchZones('madrid', 'en')).toEqual(['Europe/Madrid']);
  expect(searchZones('zzzz', 'en')).toEqual([]);
});

it('finds the cities people would type, not only the one the zone is named after', () => {
  for (const [typed, zone] of [['miami', 'America/New_York'], ['houston', 'America/Chicago'], ['dallas', 'America/Chicago'],
    ['cali', 'America/Bogota'], ['medellin', 'America/Bogota'], ['barranquilla', 'America/Bogota']]) {
    expect(searchZones(typed, 'es')).toContain(zone);
  }
});

it('knows the old and the new name of a zone are the same', () => {
  expect(sameZone('America/Buenos_Aires', 'America/Argentina/Buenos_Aires')).toBe(true);
  expect(sameZone('Asia/Calcutta', 'Asia/Kolkata')).toBe(true);
  expect(sameZone('America/Bogota', 'America/Lima')).toBe(false);
});

it('tells whether two zones show the same clock now', () => {
  const winter = new Date('2027-01-15T12:00:00Z');
  expect(sameClock('America/Bogota', 'America/New_York', winter)).toBe(true);
  expect(sameClock('America/Bogota', 'America/Caracas', winter)).toBe(false);
});
