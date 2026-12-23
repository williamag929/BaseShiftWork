import { apiError } from './apiError';

/** Why a person wasn't added or invited, in the person's language. */
export function peopleError(t: (key: string) => string, error: any, fallback: string): string {
  if (error?.code === 'person_email_taken') return t('staff.email_taken');
  if (error?.code === 'person_email_invalid') return t('staff.email_needed');
  if (error?.code === 'plan_limit_exceeded') return t('staff.plan_full');
  if (error?.statusCode === 403) return t('staff.more_access');
  return apiError(t, error, fallback);
}
