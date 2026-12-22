/**
 * Pátina: the green that copper roofs take with the years, and copper itself for leaving.
 * Every pair a person has to read is checked in styles/__tests__/patina.test.ts.
 */
export const colors = {
  primary: '#12463F',
  primaryDark: '#0C342F',
  primaryLight: '#DCEFE7',

  background: '#F5F9F7',
  surface: '#FFFFFF',
  surfaceRaised: '#FFFFFF',

  // The band on top of each screen is light, so its text is dark.
  header: '#CFE6DC',
  onHeader: '#12322D',
  onHeaderMuted: '#36524C',
  headerLine: '#5E8C7F',

  text: '#12322D',
  textSecondary: '#36524C',
  muted: '#4A655F',

  neutralLight: '#EAF0ED',
  fill: '#EAF0ED',
  fillSecondary: '#F5F9F7',

  clockOut: '#A8481F',

  success: '#1B7A5A',
  successText: '#12634F',
  successLight: '#DCEFE7',
  warning: '#A8481F',
  warningText: '#7C3313',
  warningLight: '#FBE9DF',
  danger: '#B0123B',
  dangerLight: '#FBE6EB',
  info: '#0E6B62',

  border: '#D3E2DC',
  borderOpaque: '#D3E2DC',
  rowLine: '#E4EEEA',
  inputLine: '#5E7D74',
  publishedLine: '#8FC0AD',
  draftLine: '#B4572E',
  draftStripe: '#F0BE9F',

  onPrimary: '#FFFFFF',
  onDanger: '#FFFFFF',
  onSuccess: '#FFFFFF',
};

export const spacing = {
  xs: 4,
  sm: 8,
  md: 12,
  lg: 16,
  xl: 20,
  xxl: 24,
  xxxl: 32,
  section: 20,        // standard iOS grouped section padding
};

export const radius = {
  xs: 6,
  sm: 8,
  md: 8,
  lg: 12,
  xl: 12,
  xxl: 22,            // bottom sheet, large modals
  pill: 9999,
};

export const typography = {
  // iOS type scale
  largeTitle: { fontSize: 34, fontWeight: '700' as const, letterSpacing: 0.37 },
  title1:     { fontSize: 28, fontWeight: '700' as const, letterSpacing: 0.36 },
  title2:     { fontSize: 22, fontWeight: '700' as const, letterSpacing: 0.35 },
  title3:     { fontSize: 20, fontWeight: '600' as const, letterSpacing: 0.38 },
  headline:   { fontSize: 17, fontWeight: '600' as const, letterSpacing: -0.43 },
  body:       { fontSize: 17, fontWeight: '400' as const, letterSpacing: -0.43 },
  callout:    { fontSize: 16, fontWeight: '400' as const, letterSpacing: -0.32 },
  subhead:    { fontSize: 15, fontWeight: '400' as const, letterSpacing: -0.24 },
  footnote:   { fontSize: 13, fontWeight: '400' as const, letterSpacing: -0.08 },
  caption:    { fontSize: 12, fontWeight: '400' as const, letterSpacing: 0 },
  caption2:   { fontSize: 11, fontWeight: '400' as const, letterSpacing: 0.07 },

  // Legacy aliases so existing imports don't break
  title:    { fontSize: 22, fontWeight: '700' as const },
  subtitle: { fontSize: 17, fontWeight: '600' as const },
};

export const shadow = {
  // iOS-style shadow: very subtle, short offset
  card: {
    shadowColor: '#12322D',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.06,
    shadowRadius: 3,
    elevation: 2,
  },
  elevated: {
    shadowColor: '#12322D',
    shadowOffset: { width: 0, height: 4 },
    shadowOpacity: 0.12,
    shadowRadius: 12,
    elevation: 6,
  },
  inset: {
    shadowColor: '#12322D',
    shadowOffset: { width: 0, height: -1 },
    shadowOpacity: 0.05,
    shadowRadius: 0,
    elevation: 0,
  },
};
