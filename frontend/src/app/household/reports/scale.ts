// Three or four round steps (1, 2, 2.5 or 5 and zeros) that cover the largest amount.
export function niceScale(largest: number): { top: number; ticks: number[] } {
  if (!(largest > 0)) return { top: 1, ticks: [0] };
  const power = 10 ** Math.floor(Math.log10(largest / 4));
  const step = [1, 2, 2.5, 5, 10].map((n) => n * power).find((s) => s * 4 >= largest)!;
  const count = Math.ceil(largest / step);
  return { top: count * step, ticks: Array.from({ length: count + 1 }, (_, i) => i * step) };
}
