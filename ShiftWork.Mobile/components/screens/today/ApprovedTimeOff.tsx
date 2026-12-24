import { Alert, View } from 'react-native';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { H2, Row, Rows } from '@/components/kit';
import { Button } from '@/components/ui';
import { useAccess } from '@/hooks/useAccess';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { timeOffRequestService, type TimeOffRequest } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';
import { apiError } from '@/utils/apiError';
import { formatDay, localDay } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';
import { labelOf } from '@/utils/labels';

/** Approved time off still ahead, each with a way back. */
export function ApprovedTimeOff() {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const { companyId, personId } = useAuthStore();
  const { can } = useAccess();
  const decides = can('timeoff-requests.approve') && can('timeoff-requests.read');
  const { data = [] } = useQuery({
    queryKey: ['decisions-approved', companyId, personId],
    enabled: decides,
    queryFn: async () => (await timeOffRequestService.getApproved(companyId!, localDay()))
      .filter((r) => r.status === 'Approved' && r.personId !== personId)
      .sort((a, b) => a.startDate.localeCompare(b.startDate)),
  });
  if (!data.length) return null;

  const undo = async (r: TimeOffRequest) => {
    try {
      const { givenAway } = await timeOffRequestService.undo(companyId!, r.timeOffRequestId);
      // The server writes shift times as the wall clock of the site, so the day is read as it stands.
      const gone = givenAway.map((s) => t('approved.given', { day: formatDay(requestDay(`${s.start.slice(0, 10)}T00:00:00Z`)), name: s.personName }));
      toast.success([t('approved.undone'), ...gone].join(' '), gone.length ? 10_000 : undefined);
    } catch (error) {
      toast.error(apiError(t, error, 'decide.failed'));
    } finally {
      await Promise.all(['decisions-approved', 'plan-history', 'cover-check', 'timeOffRequests'].map((key) => client.invalidateQueries({ queryKey: [key] })));
    }
  };

  return (
    <>
      <H2>{t('approved.title')}</H2>
      <Rows>
        {data.map((r) => {
          const [from, to] = [formatDay(requestDay(r.startDate)), formatDay(requestDay(r.endDate))];
          const days = from === to ? from : t('decide.days', { from, to });
          const who = r.personName ?? '';
          return (
            <View key={r.timeOffRequestId}>
              <Row title={who} text={`${days}, ${labelOf(t, 'time_off_type', r.type).toLowerCase()}`} />
              <Button
                variant="ghost"
                label={t('approved.undo')}
                onPress={() => Alert.alert(t('approved.confirm_title', { name: who }), t('approved.confirm_text', { days }), [
                  { text: t('time_off.keep'), style: 'cancel' },
                  { text: t('approved.undo'), style: 'destructive', onPress: () => undo(r) },
                ])}
              />
            </View>
          );
        })}
      </Rows>
    </>
  );
}
