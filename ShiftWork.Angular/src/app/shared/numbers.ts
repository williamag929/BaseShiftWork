import { formatNumber } from '@angular/common';

/** Hours and other decimals as the page's language writes them. CSV files do not use this. */
export const hoursText = (value: number, locale: string): string => formatNumber(value, locale, '1.0-2');
