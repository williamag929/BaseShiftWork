export const colors = {
  primary: '#12463F',
  primaryDark: '#12322D',
  primaryLight: '#CFE6DC',
  background: '#F5F9F7',
  surface: '#FFFFFF',
  surfaceRaised: '#FFFFFF',
  text: '#12322D',
  textSecondary: '#36524C',
  muted: '#4A655F',
  fill: 'rgba(18,50,45,0.08)',
  fillSecondary: 'rgba(18,50,45,0.05)',
  success: '#12634F',
  successLight: '#DCEFE7',
  warning: '#7C3313',
  warningLight: '#FBE9DF',
  danger: '#B0123B',
  dangerLight: '#FBE6EB',
  info: '#0B5960',
  border: '#D3E2DC',
  borderOpaque: '#B5CCC3',
  onPrimary: '#FFFFFF',
  onDanger: '#FFFFFF',
  onSuccess: '#FFFFFF',
};

export const gradients = {
  primary: ['#12463F', '#12463F'] as const,
  success: ['#12634F', '#12634F'] as const,
  danger: ['#B0123B', '#B0123B'] as const,
  surface: ['#FFFFFF', '#FFFFFF'] as const,
} as const;

export const clock = { in: '#12463F', out: '#A8481F' } as const;
