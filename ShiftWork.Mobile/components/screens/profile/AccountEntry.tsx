import { useEffect, useState } from 'react';
import { useRouter } from 'expo-router';
import { Row } from '@/components/kit';
import { useTranslation } from '@/i18n';
import { accountService } from '@/services/account.service';
import { isAccountSession } from '@/services/session';
import { useAuthStore } from '@/store/authStore';

/** Hidden with the older sign-in: its token can't use the account routes, and trying would sign the person out. */
export function AccountRows() {
  const { t } = useTranslation();
  const router = useRouter();
  const companies = useAuthStore((s) => s.companies);
  const [show, setShow] = useState(false);
  useEffect(() => {
    (async () => {
      if (!(await isAccountSession())) return;
      setShow(true);
      // Somebody may have invited them to another company since they signed in.
      const me = await accountService.me().catch(() => null);
      if (me) useAuthStore.setState({ companies: me.companies });
    })();
  }, []);
  if (!show) return null;
  return (
    <>
      <Row icon="shield-outline" title={t('account.security.entry')} onPress={() => router.push('/account' as any)} />
      {companies.length > 1 && <Row icon="business-outline" title={t('account.company.change')} onPress={() => router.push('/(auth)/company-select' as any)} />}
    </>
  );
}
