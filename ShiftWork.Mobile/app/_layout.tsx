import { Stack, useRouter, useSegments } from 'expo-router';
import { colors } from '@/styles/tokens';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { StatusBar } from 'expo-status-bar';
import { useEffect } from 'react';
import { Linking } from 'react-native';
import { GestureHandlerRootView } from 'react-native-gesture-handler';
import { useAuthStore } from '@/store/authStore';
import { useNotifications } from '@/hooks/useNotifications';
import { AppLock } from '@/components/AppLock';
import { ErrorBoundary } from '@/components/ErrorBoundary';
import { ToastContainer } from '@/components/ui';
import { logger } from '@/utils/logger';
import { LocaleProvider, translate } from '@/i18n';
import { useToastStore } from '@/hooks/useToast';
import { isTagLaunchUrl } from '@/utils/nfcTag';
import { startPunchSender } from '@/services/punch-sender';
import { onPunchSent, sentEvent } from '@/services/punch-outbox';
import { rememberPunch } from '@/hooks/punchCache';
import { UpdateGate } from '@/components/UpdateGate';
import { flushReports, installErrorReporting, setReportScreen } from '@/services/error-reporter';
import * as Network from 'expo-network';

// Before any screen: an error while the app starts counts too.
installErrorReporting();

// Create a client
const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 2,
      staleTime: 5 * 60 * 1000, // 5 minutes
    },
  },
});

export default function RootLayout() {
  const restore = useAuthStore((s) => s.restore);
  const router = useRouter();

  // The name of the route, never its values: "[id]" stays "[id]".
  const segments = useSegments();
  useEffect(() => { setReportScreen(`/${segments.join('/')}`); }, [segments]);
  useEffect(() => {
    void flushReports();
    const signal = Network.addNetworkStateListener(({ isConnected }) => { if (isConnected) void flushReports(); });
    return () => signal.remove();
  }, []);

  // Initialize push notifications
  const { expoPushToken, error: notificationError, isRegistered } = useNotifications();

  useEffect(() => {
    if (isRegistered && expoPushToken) {
      logger.log('[Notifications] Registered with token:', expoPushToken);
    }
    if (notificationError) {
      logger.error('[Notifications] Registration error:', notificationError);
    }
  }, [isRegistered, expoPushToken, notificationError]);

  // Punches kept without signal go out by themselves, and the screens learn of each one.
  useEffect(() => {
    const unlisten = onPunchSent(async (entry, result) => {
      if (!result.repeated) await rememberPunch(queryClient, entry.companyId, entry.personId, sentEvent(entry, result));
      // There is signal again, so what could not be read before is read now.
      queryClient.invalidateQueries();
      if (result.clockOffsetSeconds) {
        const minutes = Math.round(Math.abs(result.clockOffsetSeconds) / 60);
        useToastStore.getState().show(await translate('punch.clock_wrong', { minutes }), 'warning', 8_000);
      }
    });
    const stop = startPunchSender();
    return () => { stop(); unlisten(); };
  }, []);

  // Restore who was signed in, on cold start.
  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const [who, initialUrl] = await Promise.all([restore(), Linking.getInitialURL()]);
        // A tag tap cold-starts the app on /t/<key>; replacing it with the dashboard would drop the punch.
        if (cancelled || who === 'nobody' || isTagLaunchUrl(initialUrl)) return;
        router.replace((who === 'person' ? '/(tabs)/dashboard' : '/(auth)/company-select') as any);
      } catch (e) {
        logger.warn('[Auth] Failed to restore auth from storage:', e);
      }
    })();
    return () => { cancelled = true; };
  }, []);

  // What one person or company loaded must not show up for the next one.
  useEffect(() => useAuthStore.subscribe((now, before) => {
    if (before.personId && (now.personId !== before.personId || now.companyId !== before.companyId)) queryClient.clear();
  }), []);

  return (
    <GestureHandlerRootView style={{ flex: 1 }}>
      <LocaleProvider>
        <ErrorBoundary>
          <QueryClientProvider client={queryClient}>
            <Stack screenOptions={{ animation: 'slide_from_right', headerStyle: { backgroundColor: colors.header }, headerTintColor: colors.text, headerTitleStyle: { fontFamily: 'IBMPlexSans-SemiBold' }, headerShadowVisible: false }}>
              <Stack.Screen name="index" options={{ headerShown: false }} />
              <Stack.Screen name="(auth)" options={{ headerShown: false }} />
              <Stack.Screen name="(tabs)" options={{ headerShown: false }} />
              <Stack.Screen name="account" options={{ headerShown: false }} />
              <Stack.Screen name="safety/[id]" options={{ headerShown: false }} />
              <Stack.Screen name="documents/index" options={{ headerShown: false }} />
              <Stack.Screen name="documents/[id]" options={{ headerShown: false }} />
              <Stack.Screen name="t/[tagKey]" options={{ headerShown: false }} />
              {['people/index', 'people/new', 'people/[id]', 'sites/index', 'sites/new', 'sites/[id]'].map((name) => <Stack.Screen key={name} name={name} options={{ headerShown: false }} />)}
            </Stack>
            <AppLock />
            <UpdateGate />
            <ToastContainer />
            <StatusBar style="dark" />
          </QueryClientProvider>
        </ErrorBoundary>
      </LocaleProvider>
    </GestureHandlerRootView>
  );
}
