import { TourService } from './tour.service';

describe('TourService', () => {
  it('welcomes people to Loqzen, not to the code name', () => {
    const texts = new TourService().steps.map(s => `${s.title} ${s.content}`).join(' ');
    expect(texts).toContain('Welcome to Loqzen');
    expect(texts).not.toContain('ShiftWork');
  });
});
