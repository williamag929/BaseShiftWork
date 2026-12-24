import { Stack } from 'expo-router';
import { useTranslation } from '@/i18n';
import { colors } from '@/styles/tokens';

export default function AccountLayout() {
  const { t } = useTranslation();
  const back = t('account.security.title');
  return (
    <Stack screenOptions={{ headerTitle: '', headerBackTitle: back, headerShadowVisible: false, headerStyle: { backgroundColor: colors.background }, headerTintColor: colors.primary }}>
      <Stack.Screen name="index" />
      <Stack.Screen name="password" />
      <Stack.Screen name="second-step" />
      <Stack.Screen name="devices" />
      <Stack.Screen name="delete" />
    </Stack>
  );
}
