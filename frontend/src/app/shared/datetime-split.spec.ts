import { isDayOver } from './datetime-split';

describe('isDayOver', () => {
  const hoursAgo = (hours: number) => new Date(Date.now() - hours * 60 * 60 * 1000);

  it('is true only once the picked day has ended', () => {
    expect(isDayOver(hoursAgo(23))).toBe(false);
    expect(isDayOver(hoursAgo(25))).toBe(true);
    expect(isDayOver(null)).toBe(false);
  });
});
