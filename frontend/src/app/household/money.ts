// Amounts travel as whole minor units: 12345 with 2 decimals is 123.45.

export function formatMoney(minor: number, currencyCode: string, digits: number, lang: string): string {
  return new Intl.NumberFormat(lang === 'es' ? 'es-CO' : 'en-US', {
    style: 'currency',
    currency: currencyCode,
    currencyDisplay: 'narrowSymbol',
    minimumFractionDigits: minor % 10 ** digits === 0 ? 0 : digits,
    maximumFractionDigits: digits,
  }).format(minor / 10 ** digits);
}

// Reads an amount typed with either separator: "22.500", "22,500" and "22500" are all twenty-two
// thousand five hundred, "22,5" and "22.50" have decimals. No currency here has three decimals,
// so three digits after a separator are always thousands. Null when it can't be read.
export function parseMoney(text: string, digits: number): number | null {
  const clean = text.replace(/[\s$]/g, '');
  const match = /^(-?)(\d{1,3}(?:([.,'])\d{3})(?:\3\d{3})*|\d+)(?:([.,])(\d{1,2}))?$/.exec(clean);
  if (!match) return null;

  const [, sign, whole, thousands, decimal, fraction = ''] = match;
  if ((thousands && thousands === decimal) || fraction.length > digits) return null;

  const minor = Number(whole.replace(/[.,']/g, '') + fraction.padEnd(digits, '0'));
  if (!Number.isSafeInteger(minor)) return null;
  return sign && minor ? -minor : minor;
}

// The text to put in an amount box for an existing value; parseMoney reads it back.
export function toMoneyText(minor: number, digits: number): string {
  const sign = minor < 0 ? '-' : '';
  const text = String(Math.abs(minor)).padStart(digits + 1, '0');
  const whole = text.slice(0, text.length - digits);
  const fraction = digits ? text.slice(-digits) : '';
  return sign + whole + (Number(fraction) ? `.${fraction}` : '');
}
