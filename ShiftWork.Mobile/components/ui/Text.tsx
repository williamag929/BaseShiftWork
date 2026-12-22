import { StyleSheet, Text as NativeText, type TextProps } from 'react-native';

const BOLD = ['600', '700', '800', '900', 'bold', 'semibold'];

/**
 * Loqzen's letters: Sora for titles, IBM Plex Sans for the rest. The files carry the weight, so it is taken off the
 * style: Android would thicken an already bold letter.
 */
export function Text({ style, ...props }: TextProps) {
  const { fontWeight, fontSize, fontFamily } = StyleSheet.flatten(style) ?? {};
  // A piece inside another text without size or weight takes the letter of the one around it.
  if (fontFamily || (!fontWeight && !fontSize)) return <NativeText {...props} style={style} />;
  const weight = String(fontWeight ?? '400');
  const bold = BOLD.includes(weight);
  const family = bold && (fontSize ?? 0) >= 20 ? 'Sora-SemiBold' : bold ? 'IBMPlexSans-SemiBold' : weight === '500' ? 'IBMPlexSans-Medium' : 'IBMPlexSans-Regular';
  return <NativeText {...props} style={[style, { fontFamily: family, fontWeight: 'normal' }]} />;
}
