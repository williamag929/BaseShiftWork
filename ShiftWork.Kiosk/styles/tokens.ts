// Design tokens — single source of truth for the kiosk UI.
// Loqzen Patina colors (Docs/brand). Type is sized to be read at arm's length and further.

export const colors = {
  primary: '#8FD0B8',
  primaryDark: '#5FB396',
  primaryLight: 'rgba(143,208,184,0.15)',
  background: '#0C231F',
  surface: '#15362F',
  surfaceElevated: '#1D463D',
  surfaceBorder: '#2C5A4F',
  glass: 'rgba(29,70,61,0.92)',
  glassBorder: 'rgba(255,255,255,0.08)',
  separator: 'rgba(146,176,165,0.36)',
  text: '#FFFFFF',
  textSecondary: '#C3D9D0',
  textMuted: '#92B0A5',
  textOnPrimary: '#0C231F',
  success: '#8FD0B8',
  successLight: 'rgba(143,208,184,0.15)',
  warning: '#F0A377',
  warningLight: 'rgba(240,163,119,0.15)',
  danger: '#FF8FA8',
  dangerLight: 'rgba(255,143,168,0.15)',
  clockIn: '#8FD0B8',
  clockOut: '#F0A377',
  overlay: 'rgba(0,0,0,0.72)',
} as const;

export const spacing = {
  xs: 4,
  sm: 8,
  md: 16,
  lg: 24,
  xl: 32,
  xxl: 48,
  xxxl: 64,
} as const;

export const radius = {
  sm: 8,
  md: 12,
  lg: 16,
  xl: 22,
  full: 9999,
} as const;

export const typography = {
  display: { fontSize: 56, fontWeight: '700' as const, letterSpacing: -2 },
  h1:      { fontSize: 36, fontWeight: '700' as const, letterSpacing: 0.37 },
  h2:      { fontSize: 30, fontWeight: '700' as const, letterSpacing: 0.36 },
  h3:      { fontSize: 26, fontWeight: '600' as const, letterSpacing: 0.35 },
  title:   { fontSize: 22, fontWeight: '600' as const, letterSpacing: -0.41 },
  body:    { fontSize: 20, fontWeight: '400' as const, letterSpacing: -0.41 },
  callout: { fontSize: 18, fontWeight: '400' as const, letterSpacing: -0.32 },
  label:   { fontSize: 18, fontWeight: '500' as const, letterSpacing: -0.24 },
  footnote:{ fontSize: 16, fontWeight: '400' as const, letterSpacing: -0.08 },
  caption: { fontSize: 16, fontWeight: '400' as const, letterSpacing: 0 },
} as const;

export const shadow = {
  card: {
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 2 },
    shadowOpacity: 0.5,
    shadowRadius: 10,
    elevation: 6,
  },
  raised: {
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 8 },
    shadowOpacity: 0.6,
    shadowRadius: 24,
    elevation: 16,
  },
  subtle: {
    shadowColor: '#000',
    shadowOffset: { width: 0, height: 1 },
    shadowOpacity: 0.25,
    shadowRadius: 4,
    elevation: 2,
  },
} as const;

export const zIndex = {
  base: 0,
  card: 10,
  header: 20,
  overlay: 25,
  modal: 30,
  toast: 40,
} as const;
