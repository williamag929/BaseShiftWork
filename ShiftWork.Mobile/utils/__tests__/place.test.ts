import { placeName, searchZones, timeThere, zoneOf } from '../place';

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
