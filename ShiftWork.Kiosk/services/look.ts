import { colors } from '@/styles/tokens';

const CARD_SLOT = 232;
const LIST_PADDING = 32;

export function gridColumns(width: number): number {
  return Math.max(2, Math.floor((width - LIST_PADDING) / CARD_SLOT));
}

const HEADER = 90;
const DOTS_AND_GAPS = 104;

export function pinLayout(width: number, height: number) {
  const sideBySide = width > height;
  const beside = sideBySide ? 32 : 320;
  const fit = Math.floor((height - HEADER - beside - DOTS_AND_GAPS) / 4);
  return { sideBySide, keySize: Math.min(92, Math.max(64, fit)) };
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
