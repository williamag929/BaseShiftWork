import { Redirect } from 'expo-router';
import { useDeviceStore } from '@/store/deviceStore';

// Boot gate: redirect to setup if not enrolled, otherwise go directly to kiosk.
export default function Index() {
  const isEnrolled = useDeviceStore((s) => s.isEnrolled);
  const isLoaded = useDeviceStore((s) => s.isLoaded);
  // Deciding before the saved enrollment is read would send an installed tablet to setup.
  if (!isLoaded) return null;
  return <Redirect href={isEnrolled ? '/(kiosk)' : '/(setup)'} />;
}
