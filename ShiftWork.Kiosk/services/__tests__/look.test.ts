import { readFileSync } from 'fs';
import { join } from 'path';
import { colors, typography } from '@/styles/tokens';
import { gridColumns, pinLayout, bulletinTone, safetyTypeKey } from '@/services/look';
import en from '@/i18n/translations/en';
import es from '@/i18n/translations/es';

function luminance(hex: string): number {
  const [r, g, b] = [1, 3, 5]
    .map((i) => parseInt(hex.slice(i, i + 2), 16) / 255)
    .map((c) => (c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrast(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

describe('patina look', () => {
  it('uses the approved brand colors', () => {
    const brand = readFileSync(join(__dirname, '../../../Docs/brand/kiosk-colors.ts'), 'utf8');
    for (const [name, value] of Object.entries(colors)) {
      expect(brand).toContain(`${name}: '${value}'`);
    }
  });

  it('keeps text readable on every background it is drawn on', () => {
    const grounds = [colors.background, colors.surface, colors.surfaceElevated];
    for (const ink of [colors.text, colors.textSecondary, colors.textMuted]) {
      for (const ground of grounds) expect(contrast(ink, ground)).toBeGreaterThanOrEqual(4);
    }
    for (const fill of [colors.primary, colors.primaryDark, colors.clockIn, colors.clockOut, colors.danger]) {
      expect(contrast(colors.textOnPrimary, fill)).toBeGreaterThanOrEqual(4.5);
    }
  });

  it('has no type smaller than 16', () => {
    for (const style of Object.values(typography)) expect(style.fontSize).toBeGreaterThanOrEqual(16);
  });
});

describe('layout by screen size', () => {
  it('fills the width with employee cards', () => {
    expect(gridColumns(600)).toBe(2);
    expect(gridColumns(800)).toBe(3);
    expect(gridColumns(1280)).toBe(5);
  });

  it.each([
    [800, 1280],
    [1280, 800],
    [600, 960],
    [1024, 600],
  ])('fits the whole PIN screen at %ix%i', (width, height) => {
    const { sideBySide, keySize } = pinLayout(width, height);
    expect(sideBySide).toBe(width > height);
    expect(keySize).toBeGreaterThanOrEqual(64);
    const header = 90;
    const pad = keySize * 4 + 12 * 3 + 40 + 28;
    const rest = sideBySide ? 32 : 180 + 72;
    expect(header + pad + rest).toBeLessThanOrEqual(height);
  });
});

describe('messages after clock-out', () => {
  it('colors and names every priority and safety type in both languages', () => {
    expect(bulletinTone('Urgent').color).toBe(colors.danger);
    expect(bulletinTone('High').color).toBe(colors.warning);
    expect(bulletinTone('Normal').color).toBe(colors.primary);
    const keys = [
      ...['Urgent', 'High', 'Normal'].map((p) => bulletinTone(p).labelKey),
      ...['ToolboxTalk', 'SafetyDataSheet', 'Orientation', 'InstructionalVideo', 'Training'].map(safetyTypeKey),
    ];
    for (const key of keys) {
      for (const dictionary of [en, es]) {
        expect((dictionary.kiosk_app as Record<string, string>)[key.split('.')[1]]).toBeTruthy();
      }
    }
  });
});
