import { useCallback, useEffect, useRef } from 'react';
import { Alert } from 'react-native';
import { useNavigation } from 'expo-router';
import { useTranslation } from '@/i18n';

/** Asks before leaving a form with something typed. Call what it returns once the form is saved. */
export function useLeaveGuard(dirty: boolean) {
  const { t } = useTranslation();
  const navigation = useNavigation();
  const saved = useRef(false);
  useEffect(() => navigation.addListener('beforeRemove', (e: any) => {
    if (!dirty || saved.current) return;
    e.preventDefault();
    Alert.alert(t('leave.title'), t('leave.text'), [
      { text: t('leave.stay'), style: 'cancel' },
      { text: t('leave.discard'), style: 'destructive', onPress: () => navigation.dispatch(e.data.action) },
    ]);
  }), [navigation, dirty, t]);
  return useCallback(() => { saved.current = true; }, []);
}
