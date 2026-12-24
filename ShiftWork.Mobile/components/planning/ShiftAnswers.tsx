import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Draft, H2, Row, Rows } from '@/components/kit';
import { answerText, Conflicts, refusalText } from '@/components/planning';
import { Button } from '@/components/ui';
import { useAccess } from '@/hooks/useAccess';
import { useOnce, useShiftsChanged } from '@/hooks/usePlanning';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { planningService } from '@/services/planning.service';
import { shiftOfferService, type ShiftOfferAnswer } from '@/services/shift-offer.service';
import { useAuthStore } from '@/store/authStore';
import type { PlanShift } from '@/utils/shiftPlan';

/** Who was asked about this shift, what each one said, and the yes that waits for a manager. */
export function ShiftAnswers({ shift }: { shift: PlanShift }) {
  const { t } = useTranslation();
  const toast = useToast();
  const { companyId } = useAuthStore();
  const { can } = useAccess();
  const changed = useShiftsChanged();
  const [busy, once] = useOnce();
  const [reviewing, setReviewing] = useState<ShiftOfferAnswer | null>(null);
  const { data } = useQuery({
    queryKey: ['shift-offer-answers', companyId, shift.scheduleId],
    enabled: !!companyId && can('replacement-requests.read'),
    staleTime: 0,
    queryFn: () => shiftOfferService.forShift(companyId, shift.scheduleId!),
  });
  const check = useQuery({
    queryKey: ['shift-checks', companyId, 'offer', shift.scheduleId, reviewing?.personId],
    enabled: !!reviewing,
    gcTime: 0,
    queryFn: () => planningService.check(companyId, [{ ...shift, personId: reviewing!.personId }]),
  });
  if (!data?.offers.length) return null;

  const conflicts = check.data?.shifts[0]?.conflicts ?? [];
  const give = () => once(async () => {
    try {
      await shiftOfferService.confirm(companyId, data.requestId!, reviewing!.personId);
      toast.success(t('offers.given', { name: reviewing!.name }));
      setReviewing(null);
    } catch (error: any) {
      toast.error(refusalText(t, error));
      // What was reviewed is not the shift any more.
      if (error?.code === 'changed') setReviewing(null);
    }
    await changed();
  });

  return (
    <>
      <H2>{t('offers.asked_title')}</H2>
      <Rows>
        {data.offers.map((o) => <Row key={o.personId} title={o.name} text={answerText(t, o)} done={o.answer === 'accepted'} />)}
      </Rows>
      {!reviewing && can('replacement-requests.update') && data.offers.filter((o) => o.answer === 'asked').map((o) => (
        <Button key={o.personId} variant="secondary" label={t('offers.review', { name: o.name })} onPress={() => setReviewing(o)} />
      ))}
      {!!reviewing && (
        <Draft>
          <H2>{reviewing.name}</H2>
          <Conflicts conflicts={conflicts} />
          <Button label={t('offers.give')} onPress={give} loading={busy} disabled={!check.data || conflicts.some((c) => c.blocking)} />
          <Button variant="ghost" label={t('plan.not_yet')} onPress={() => setReviewing(null)} disabled={busy} />
        </Draft>
      )}
    </>
  );
}
