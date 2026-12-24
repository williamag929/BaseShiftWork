import { type ComponentProps, useEffect } from 'react';
import { Redirect, Tabs, useRouter } from 'expo-router';
import { View } from 'react-native';
import { Ionicons } from '@expo/vector-icons';
import { useSafeAreaInsets } from 'react-native-safe-area-context';
import { colors } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import { useAccess } from '@/hooks/useAccess';
import { useServerLocale } from '@/hooks/useServerLocale';
import { usePendingTagStore } from '@/store/pendingTagStore';
import { useAuthStore } from '@/store/authStore';

const icon = (name: ComponentProps<typeof Ionicons>['name']) => function TabIcon({ focused, color }: { focused: boolean; color: string }) {
  return (
    <View style={{ width: 56, height: 30, borderRadius: 15, alignItems: 'center', justifyContent: 'center', backgroundColor: focused ? colors.header : 'transparent' }}>
      <Ionicons name={name} size={24} color={color} />
    </View>
  );
};

/** Screens reached from the three tabs. The bar stays, so going back to the start is always one tap. */
const INSIDE = ['approvals', 'bulletins', 'correct-day', 'daily-report', 'documents', 'my-data', 'my-hours', 'plan-week', 'safety', 'shift', 'shift-edit', 'time-off-request'];

export default function TabsLayout() {
  const { t } = useTranslation();
  useServerLocale();
  // Android draws the app behind its own buttons, so the bar has to stand above them.
  const bottom = useSafeAreaInsets().bottom;
  const router = useRouter();
  const personId = useAuthStore((s) => s.personId);
  const companyId = useAuthStore((s) => s.companyId);
  const { manages } = useAccess();
  // Finish a tag tap that had to wait for sign-in; keyed on the identity so a re-login while mounted resumes it too.
  useEffect(() => {
    if (!personId || !companyId) return;
    const pending = usePendingTagStore.getState().take();
    if (pending) router.push(`/t/${pending}` as any);
  }, [router, personId, companyId]);

  // Android's back button brings here somebody who has just signed out.
  if (!personId) return <Redirect href={'/(auth)/login' as any} />;
  const only = (show: boolean) => (show ? {} : { href: null });
  return (
    <Tabs
      backBehavior="history"
      screenOptions={{
        headerShown: false,
        tabBarActiveTintColor: colors.text,
        tabBarInactiveTintColor: colors.muted,
        tabBarStyle: { backgroundColor: colors.surface, borderTopWidth: 1, borderTopColor: colors.border, height: 66 + bottom, paddingTop: 6, paddingBottom: 6 + bottom, elevation: 0 },
        tabBarLabelStyle: { fontSize: 13, fontFamily: 'IBMPlexSans-Medium' },
      }}
    >
      <Tabs.Screen name="dashboard" options={{ title: t('tabs.today'), tabBarIcon: icon('home-outline') }} />
      <Tabs.Screen name="schedule" options={{ title: t('tabs.schedule'), tabBarIcon: icon('calendar-outline'), ...only(!manages) }} />
      <Tabs.Screen name="team" options={{ title: t('tabs.team'), tabBarIcon: icon('calendar-outline'), ...only(manages) }} />
      <Tabs.Screen name="ask" options={{ title: t('tabs.ask'), tabBarIcon: icon('chatbox-outline'), ...only(manages) }} />
      <Tabs.Screen name="profile" options={{ title: t('tabs.profile'), tabBarIcon: icon('person-outline'), ...only(!manages) }} />
      {INSIDE.map((name) => <Tabs.Screen key={name} name={name} options={{ href: null }} />)}
    </Tabs>
  );
}
