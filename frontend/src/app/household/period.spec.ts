import { addMonths, formatPeriod, isFarFromPeriod, parseYmd, periodOf, toYmd } from './period';

describe('period', () => {
  it('crosses the year in both directions', () => {
    expect(addMonths(202612, 1)).toBe(202701);
    expect(addMonths(202601, -1)).toBe(202512);
    expect(addMonths(202601, -13)).toBe(202412);
  });

  it('formats and reads dates without moving the day', () => {
    expect(formatPeriod(202601)).toBe('2026-01');
    expect(toYmd(parseYmd('2026-12-05'))).toBe('2026-12-05');
    expect(periodOf(parseYmd('2026-12-31'))).toBe(202612);
  });

  it('notices a mistyped year but not a late entry', () => {
    expect(isFarFromPeriod(new Date(2026, 0, 3), 202512)).toBe(false);
    expect(isFarFromPeriod(new Date(2025, 0, 3), 202512)).toBe(true);
  });
});
