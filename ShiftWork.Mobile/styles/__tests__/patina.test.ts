import fs from 'fs';
import path from 'path';
import { colors } from '../tokens';

const luminance = (hex: string) => {
  const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255).map((c) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
};
const contrast = (a: string, b: string) => {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
};

describe('the colors a person has to read', () => {
  const c = colors;
  it.each([
    ['text on background', c.text, c.background],
    ['muted on background', c.muted, c.background],
    ['muted on a neutral chip', c.muted, c.neutralLight],
    ['header text', c.onHeader, c.header],
    ['quiet header text', c.onHeaderMuted, c.header],
    ['white on primary', c.onPrimary, c.primary],
    ['white on clock out', c.onPrimary, c.clockOut],
    ['white on danger', c.onDanger, c.danger],
    ['white on success', c.onSuccess, c.success],
    ['success', c.successText, c.successLight],
    ['success in the header', c.successText, c.header],
    ['warning', c.warningText, c.warningLight],
    ['danger', c.danger, c.dangerLight],
    ['primary on its light fill', c.primary, c.primaryLight],
  ])('%s is at least 4.5 to 1', (_name, front, back) => {
    expect(contrast(front, back)).toBeGreaterThanOrEqual(4.5);
  });
});

const root = path.join(__dirname, '../..');
const screens = ['app', 'components'].flatMap((dir) =>
  (fs.readdirSync(path.join(root, dir), { recursive: true }) as string[])
    .map((f) => `${dir}/${f.replace(/\\/g, '/')}`)
    .filter((f) => f.endsWith('.tsx') && !f.includes('__tests__')));

const hits = (pattern: RegExp) => screens.flatMap((f) =>
  fs.readFileSync(path.join(root, f), 'utf8').split('\n')
    .flatMap((line, i) => (pattern.test(line) ? [`${f}:${i + 1} ${line.trim()}`] : [])));

it('takes every color from the tokens', () => {
  const own = hits(/#[0-9A-Fa-f]{3,8}\b|rgba\(\s*(?!0,\s*0,\s*0)/).filter((h) => !/shadowColor|components\/PhotoCapture/.test(h));
  expect(own).toEqual([]);
});

it('uses its own letters everywhere', () => {
  expect(hits(/import \{[^}]*\bText\b[^}]*\} from 'react-native'/).filter((h) => !h.startsWith('components/ui/Text.tsx'))).toEqual([]);
});

it('takes every visible sentence from the translations', () => {
  const fixed = [
    ...hits(/<Text[^>]*>[^<>{}]*[A-Za-z]{3,}[^<>{}]*<\/Text>/),
    ...hits(/\b(title|label|message|placeholder|subtitle|accessibilityLabel)="[A-Z][^"]+"/),
    ...hits(/Alert\.alert\('|setError\('|\btext: '[A-Z]|toLocale\w+String\('en-US'|toLocale\w+String\(\)/),
    ...hits(/\?\s*'[A-Z][a-z]+( [^']*)?'\s*:|:\s*'[A-Z][a-z]+ [a-z][^']*'/),
  ].filter((h) => !/>Loqzen<|label="(English|Español)"/.test(h));
  expect(fixed).toEqual([]);
});
