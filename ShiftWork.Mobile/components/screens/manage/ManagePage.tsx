import { type ReactNode } from 'react';
import { View } from 'react-native';
import { Redirect, useRouter } from 'expo-router';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { Page } from '@/components/kit';
import { useAuthStore } from '@/store/authStore';

/** A manager's screen outside the tabs: it has no tab bar under it, and no guard above it. */
export function ManagePage({ back, toOpener, children }: { back: string; toOpener?: boolean; children: ReactNode }) {
  const personId = useAuthStore((s) => s.personId);
  const bottom = useSafeAreaInsets().bottom;
  const router = useRouter();
  if (!personId) return <Redirect href={'/(auth)/login' as any} />;
  // Back goes to the screen already under this one, never to a second copy of it.
  // A list is opened from more than one place, so it goes back to where the person was.
  const goBack = () => (toOpener && router.canGoBack() ? router.back() : router.dismissTo(back as any));
  return (
    <Page back={back} onBack={goBack}>
      {children}
      {bottom > 0 && <View style={{ height: bottom }} />}
    </Page>
  );
}
