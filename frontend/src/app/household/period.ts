import { toYmd } from '../shared/datetime-split';

// A period is a month written as one number: 202612.

export function periodOf(date: Date): number {
  return date.getFullYear() * 100 + date.getMonth() + 1;
}

export function formatPeriod(code: number): string {
  return `${Math.floor(code / 100)}-${String(code % 100).padStart(2, '0')}`;
}

export function addMonths(code: number, months: number): number {
  const total = Math.floor(code / 100) * 12 + (code % 100) - 1 + months;
  return Math.floor(total / 12) * 100 + (total % 12) + 1;
}

// More than two months apart is usually a mistyped year.
export function isFarFromPeriod(date: Date, code: number): boolean {
  const dateCode = periodOf(date);
  return dateCode < addMonths(code, -2) || dateCode > addMonths(code, 2);
}

// "2026-12-05" as a local day. new Date(text) would read it as UTC and show the day before.
export function parseYmd(text: string): Date {
  const [year, month, day] = text.split('-').map(Number);
  return new Date(year, month - 1, day);
}

export { toYmd };
