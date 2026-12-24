import { registerLocaleData } from '@angular/common';
import es from '@angular/common/locales/es';
import { clockTime, dayTime, wallTimes } from './times';

describe('times as people read them', () => {
  beforeAll(() => registerLocaleData(es));

  it('are on a 12-hour clock in both languages', () => {
    expect(clockTime('2026-12-24T15:00:00', 'es')).toMatch(/^3:00\sp\.\sm\.$/);
    expect(clockTime('2026-12-24T15:00:00', 'en-US')).toMatch(/^3:00\sPM$/);
    expect(clockTime('2026-12-24T15:00:00Z', 'en-US', 'UTC')).toMatch(/^3:00\sPM$/);
  });

  it('say the day first', () => {
    const year = new Date().getFullYear();
    expect(dayTime(`${year}-12-24T15:00:00`, 'es')).toMatch(/^24 dic, 3:00\sp\.\sm\.$/);
    expect(dayTime(`${year}-12-24T15:00:00`, 'en-US')).toMatch(/^Dec 24, 3:00\sPM$/);
    expect(dayTime('2001-12-24T15:00:00', 'en-US')).toMatch(/^Dec 24, 2001, 3:00\sPM$/);
  });

  it('rewrite the wall clock the server writes, and leave the rest', () => {
    expect(wallTimes('07:00-15:30, 30 min', 'en-US')).toMatch(/^7:00\sAM-3:30\sPM, 30 min$/);
    expect(wallTimes(null, 'en-US')).toBe('');
    expect(wallTimes('09:00:00 - 13:30:00', 'en-US')).toMatch(/^9:00\sAM - 1:30\sPM$/);
  });
});
