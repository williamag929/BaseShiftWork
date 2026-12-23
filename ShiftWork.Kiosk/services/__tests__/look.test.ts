import { readFileSync } from 'fs';
import { join } from 'path';
import { colors, typography } from '@/styles/tokens';
import {
  gridColumns, pinLayout, bulletinTone, safetyTypeKey, skipLeavesPending,
  CONTROL_BORDER, PLACEHOLDER, PAD,
} from '@/services/look';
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

  // Status bar and a 48 dp navigation bar: the tablet draws edge to edge.
  const bars = { top: 24, bottom: 48 };

  it.each([
    [800, 1280],
    [1280, 800],
    [600, 960],
    [960, 600],
    [1024, 600],
  ])('fits the whole PIN screen at %ix%i with the system bars', (width, height) => {
    const { sideBySide, keySize, keyGap } = pinLayout(width, height, bars);
    expect(sideBySide).toBe(width > height);
    expect(keySize).toBeGreaterThanOrEqual(64);
    const header = 8 + 36 + 20 + 8 + 1;
    const pad =
      PAD.dot + PAD.dotsMargin + PAD.gap + keySize * 4 + keyGap * 3 +
      PAD.gap + PAD.errorLine * PAD.errorLines + PAD.padding * 2;
    const stacked = sideBySide ? 0 : 260 + 24;
    expect(bars.top + header + pad + stacked + bars.bottom).toBeLessThanOrEqual(height);
  });

  it('keeps room for a larger system font in the header and the error', () => {
    const normal = pinLayout(1280, 800, bars);
    const large = pinLayout(1280, 800, bars, 2);
    expect(large.errorHeight).toBe(Math.ceil(normal.errorHeight * 1.3));
    expect(large.keySize).toBeLessThanOrEqual(normal.keySize);
  });
});

const source = (path: string) => readFileSync(join(__dirname, '../..', path), 'utf8');
const screens = [
  'app/(kiosk)/_layout.tsx', 'app/(kiosk)/index.tsx', 'app/(kiosk)/pin.tsx', 'app/(kiosk)/clock.tsx',
  'app/(kiosk)/success.tsx', 'app/(kiosk)/questions.tsx', 'app/(kiosk)/interstitial.tsx',
  'app/(setup)/index.tsx', 'app/(setup)/activate.tsx', 'app/(admin)/index.tsx',
  'components/ActivationCodeForm.tsx', 'components/ui/PinPad.tsx', 'components/ErrorBoundary.tsx',
  'components/OutboxStatusCard.tsx', 'components/RefusedNotice.tsx',
];

describe('reading and using the controls', () => {
  const grounds = [colors.background, colors.surface, colors.surfaceElevated];

  it('has placeholders at 4.5:1 and control borders at 3:1', () => {
    for (const ground of grounds) {
      expect(contrast(PLACEHOLDER, ground)).toBeGreaterThanOrEqual(4.5);
      expect(contrast(CONTROL_BORDER, ground)).toBeGreaterThanOrEqual(3);
    }
    for (const path of screens) {
      expect(source(path)).not.toContain('placeholderTextColor={colors.');
    }
  });

  it.each([
    ['app/(kiosk)/_layout.tsx', ['langToggle']],
    ['app/(kiosk)/index.tsx', ['searchInputWrapper']],
    ['app/(kiosk)/pin.tsx', ['cancelBtn']],
    ['app/(kiosk)/clock.tsx', ['cancelBtn']],
    ['app/(kiosk)/questions.tsx', ['yesNoBtn', 'choiceRow', 'textInput']],
    ['app/(setup)/index.tsx', ['locationRow']],
    ['app/(admin)/index.tsx', ['input', 'locationRow']],
    ['components/ActivationCodeForm.tsx', ['input']],
  ])('draws visible borders in %s', (path, names) => {
    for (const name of names) {
      const style = source(path).match(new RegExp(`\\n  ${name}: \\{[^}]*\\}`))?.[0];
      expect(style).toContain('borderColor: CONTROL_BORDER');
    }
  });

  it.each(screens)('gives every button in %s a role', (path) => {
    const text = source(path);
    const opened = text.split(/<(?:Pressable|TouchableOpacity)\b/).slice(1);
    for (const rest of opened) {
      const props = rest.split(/\n\s*<(?:Text|View|Ionicons|ActivityIndicator|\/|\{)/)[0];
      expect(props).toContain('accessibilityRole=');
    }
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

describe('skipping the messages', () => {
  const bulletin = { kind: 'bulletin' as const, data: {} };
  const required = { kind: 'safety' as const, data: { isAcknowledgmentRequired: true } };
  const optional = { kind: 'safety' as const, data: { isAcknowledgmentRequired: false } };

  it('says when a required safety message would be left without acknowledgment', () => {
    expect(skipLeavesPending([bulletin, required], 0)).toBe(true);
    expect(skipLeavesPending([required, bulletin], 1)).toBe(false);
    expect(skipLeavesPending([bulletin, optional], 0)).toBe(false);
  });

  it('counts one whose acknowledgment did not reach the server', () => {
    expect(skipLeavesPending([required, bulletin], 1, true)).toBe(true);
  });
});
