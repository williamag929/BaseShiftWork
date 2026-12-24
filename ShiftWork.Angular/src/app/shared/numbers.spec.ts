import { registerLocaleData } from '@angular/common';
import es from '@angular/common/locales/es';
import { hoursText } from './numbers';

describe('hoursText', () => {
  beforeAll(() => registerLocaleData(es, 'es-SP'));

  it('writes the decimals of the language', () => {
    expect(hoursText(8.5, 'es-SP')).toBe('8,5');
    expect(hoursText(8.5, 'en-US')).toBe('8.5');
  });

  it('keeps at most two and no trailing zeros', () => {
    expect(hoursText(7.9333333, 'es-SP')).toBe('7,93');
    expect(hoursText(8, 'es-SP')).toBe('8');
    expect(hoursText(20.4900001, 'en-US')).toBe('20.49');
  });
});
