import { getDateLocale } from '@/utils/date.utils';

/**
 * A number as the language writes it: at most two decimals, no trailing zeros.
 * Not toLocaleString, which the engine of some Android phones answers with a dot whatever the language.
 */
export function numberText(n: number | null | undefined): string {
  if (n == null || !Number.isFinite(n)) return '';
  const size = Math.abs(n);
  const rounded = size < 0.005 ? 0 : Number(`${Math.round(Number(`${size}e2`))}e-2`);
  const written = `${n < 0 && rounded ? '-' : ''}${rounded}`;
  return getDateLocale() === 'es' ? written.replace('.', ',') : written;
}

/** A typed number, with a comma or a dot for its decimals. */
export function decimalFrom(text: string): number | null {
  const typed = text.trim();
  return /^(\d+([.,]\d*)?|[.,]\d+)$/.test(typed) ? Number(typed.replace(',', '.')) : null;
}
