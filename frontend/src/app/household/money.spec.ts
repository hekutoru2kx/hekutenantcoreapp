import { formatMoney, parseMoney, toMoneyText } from './money';

describe('money', () => {
  it.each([
    ['22500', 2250000],
    ['22.500', 2250000],
    ['22,500', 2250000],
    ['$ 1.234.567', 123456700],
    ['1.234.567,89', 123456789],
    ['1,234,567.8', 123456780],
    ['22,5', 2250],
    ['0.05', 5],
    ['-22.500', -2250000],
    ['0', 0],
  ])('reads %s', (text, expected) => expect(parseMoney(text, 2)).toBe(expected));

  it.each(['', 'abc', '1.23.456', '1.234,567', '12.3456', '1.234.5', '--5', '99999999999999999999'])(
    'refuses %s',
    (text) => expect(parseMoney(text, 2)).toBeNull(),
  );

  it('refuses decimals in a currency without them', () => {
    expect(parseMoney('5,5', 0)).toBeNull();
    expect(parseMoney('5.500', 0)).toBe(5500);
  });

  it.each([2250000, 2250, 5, -123456789, 0, 100000])('writes %d so it can be read back', (minor) =>
    expect(parseMoney(toMoneyText(minor, 2), 2)).toBe(minor),
  );

  it('shows decimals only when there are some', () => {
    expect(formatMoney(2250000, 'COP', 2, 'en')).toContain('22,500');
    expect(formatMoney(2250000, 'COP', 2, 'en')).not.toContain('.00');
    expect(formatMoney(2250050, 'COP', 2, 'en')).toContain('22,500.50');
  });
});
