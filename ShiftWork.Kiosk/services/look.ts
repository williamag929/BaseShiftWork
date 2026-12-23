import { colors } from '@/styles/tokens';

const CARD_SLOT = 232;
const LIST_PADDING = 32;

export function gridColumns(width: number): number {
  return Math.max(2, Math.floor((width - LIST_PADDING) / CARD_SLOT));
}

// The tablet's placeholder and control borders, from the brand colors that reach 4.5:1 and 3:1.
export const PLACEHOLDER = colors.textSecondary;
export const CONTROL_BORDER = colors.textMuted;

// Past this the header and the PIN screen no longer fit an 8 inch tablet.
export const MAX_FONT_SCALE = 1.3;

export const PAD = { dot: 20, dotsMargin: 8, gap: 16, errorLine: 22, errorLines: 3, padding: 16 } as const;

const HEADER_TEXT = 56;
const HEADER_REST = 17;
const WHO_STACKED = 284;

export function pinLayout(
  width: number,
  height: number,
  insets: { top: number; bottom: number } = { top: 0, bottom: 0 },
  fontScale = 1
) {
  const sideBySide = width > height;
  const scale = Math.min(Math.max(fontScale, 1), MAX_FONT_SCALE);
  const keyGap = sideBySide && height < 700 ? 12 : 16;
  const errorHeight = Math.ceil(PAD.errorLine * PAD.errorLines * scale);
  const header = Math.ceil(HEADER_TEXT * scale) + HEADER_REST;
  const pad = PAD.dot + PAD.dotsMargin + PAD.gap * 2 + keyGap * 3 + errorHeight + PAD.padding * 2;
  const stacked = sideBySide ? 0 : WHO_STACKED;
  const fit = Math.floor((height - insets.top - insets.bottom - header - pad - stacked) / 4);
  return { sideBySide, keyGap, errorHeight, keySize: Math.min(92, Math.max(64, fit)) };
}

export function skipLeavesPending(
  items: { kind: 'bulletin' | 'safety'; data: object }[],
  index: number,
  acknowledgmentFailed = false
): boolean {
  return (
    acknowledgmentFailed ||
    items
      .slice(index)
      .some((i) => i.kind === 'safety' && (i.data as { isAcknowledgmentRequired?: boolean }).isAcknowledgmentRequired === true)
  );
}

export function bulletinTone(priority: string): { color: string; labelKey: string } {
  if (priority === 'Urgent' || priority === 'Critical') {
    return { color: colors.danger, labelKey: 'kiosk_app.priority_urgent' };
  }
  if (priority === 'High') return { color: colors.warning, labelKey: 'kiosk_app.priority_high' };
  return { color: colors.primary, labelKey: 'kiosk_app.priority_normal' };
}

const SAFETY_TYPES: Record<string, string> = {
  ToolboxTalk: 'kiosk_app.safety_toolbox_talk',
  SafetyDataSheet: 'kiosk_app.safety_data_sheet',
  Orientation: 'kiosk_app.safety_orientation',
  InstructionalVideo: 'kiosk_app.safety_video',
  Training: 'kiosk_app.safety_training',
};

export function safetyTypeKey(type: string): string {
  return SAFETY_TYPES[type] ?? 'kiosk_app.safety_other';
}
