import { StatusLabelPipe } from './status-label.pipe';

describe('StatusLabelPipe', () => {
  const label = (value: any) => new StatusLabelPipe().transform(value);

  it('gives a stored code a readable name, whatever its casing', () => {
    expect(label('SafetyDataSheet')).toBe('Safety data sheet');
    expect(label('ExpiringSoon')).toBe('Expiring soon');
    expect(label('unpublished')).toBe('Unpublished');
    expect(label('active')).toBe('Active');
  });

  it('leaves what people typed as it is', () => {
    expect(label('Forklift license')).toBe('Forklift license');
    expect(label('constructor')).toBe('constructor');
    expect(label(null)).toBe('');
    expect(label(undefined)).toBe('');
  });
});
