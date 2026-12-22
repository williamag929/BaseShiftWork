import { Image } from 'react-native';

/** The mark alone; where the name goes too, it is written beside it as text. */
export function Logo({ size }: { size: number }) {
  return <Image source={require('@/assets/logo-mark.png')} style={{ width: size, height: size }} accessibilityIgnoresInvertColors />;
}
