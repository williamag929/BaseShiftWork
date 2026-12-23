import { useCallback, useRef } from 'react';
import { Alert } from 'react-native';
import { useNavigation } from 'expo-router';
import { usePreventRemove } from '@react-navigation/native';
import { useTranslation } from '@/i18n';

/** Asks before leaving a form with something typed. Call what it returns once the form is saved. */
export function useLeaveGuard(dirty: boolean) {
  const { t } = useTranslation();
  const navigation = useNavigation();
  const saved = useRef(false);
  // A "beforeRemove" listener can't hold back the swipe of a native stack; this can.
  usePreventRemove(dirty, ({ data }) => {
    // Saving moves on before the screen renders again, so the hook still says dirty.
    if (saved.current) {
      navigation.dispatch(data.action);
      return;
    }
    Alert.alert(t('leave.title'), t('leave.text'), [
      { text: t('leave.stay'), style: 'cancel' },
      { text: t('leave.discard'), style: 'destructive', onPress: () => navigation.dispatch(data.action) },
    ]);
  });
  return useCallback(() => { saved.current = true; }, []);
}
