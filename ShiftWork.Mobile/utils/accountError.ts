import type { useTranslation } from '@/i18n';

type Translate = ReturnType<typeof useTranslation>['t'];
const KNOWN = ['wrong_password', 'wrong_code', 'ticket_expired', 'too_short', 'too_common', 'same_as_email', 'email_not_verified', 'invalid_time_zone', 'code_required', 'clocked_in', 'only_admin', 'subscription_not_cancelled', 'try_again'];

/** What went wrong with an account request, in words the person can act on. */
export const accountError = (t: Translate, error: any): string => {
  if (KNOWN.includes(error?.code)) return t(`account.error.${error.code}`);
  switch (error?.statusCode) {
    case 401: return t('account.error.wrong_sign_in');
    case 429: return t('account.error.locked');
    case 0: return t('account.error.offline');
    default: return t('account.error.unknown');
  }
};

export const passwordProblem = (t: Translate, password: string, repeated: string): string | null =>
  password.length < 10 ? t('account.error.too_short') : password !== repeated ? t('account.error.mismatch') : null;
