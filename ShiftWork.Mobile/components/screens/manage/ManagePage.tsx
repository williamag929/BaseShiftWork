import { type ReactNode } from 'react';
import { View } from 'react-native';
import { Redirect } from 'expo-router';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { Page } from '@/components/kit';
import { useAuthStore } from '@/store/authStore';

/** A manager's screen outside the tabs: it has no tab bar under it, and no guard above it. */
export function ManagePage({ back, children }: { back: string; children: ReactNode }) {
  const personId = useAuthStore((s) => s.personId);
  const bottom = useSafeAreaInsets().bottom;
  if (!personId) return <Redirect href={'/(auth)/login' as any} />;
  return (
    <Page back={back}>
      {children}
      {bottom > 0 && <View style={{ height: bottom }} />}
    </Page>
  );
}
