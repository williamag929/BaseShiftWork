import { useRef, useState } from 'react';
import { StyleSheet } from 'react-native';
import { useQueryClient } from '@tanstack/react-query';
import { Draft, Fact, Panel } from '@/components/kit';
import { numberText } from '@/components/planning';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useShiftOffers } from '@/hooks/useContent';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { shiftOfferService, type ShiftOffer } from '@/services/shift-offer.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { formatDay, formatTime } from '@/utils/date.utils';
import { requestDay } from '@/utils/hours';

const OVER = ['taken', 'closed', 'cannot', 'changed'];

/** Offers of a shift waiting for this person. */
export function ShiftOffers() {
  const { t } = useTranslation();
  const toast = useToast();
  const client = useQueryClient();
  const { companyId } = useAuthStore();
  const { data = [] } = useShiftOffers();
  const [why, setWhy] = useState<{ code: string; offerId: number } | null>(null);
  const [busy, setBusy] = useState(false);
  const inFlight = useRef(false);

  const answer = async (offer: ShiftOffer, yes: boolean) => {
    if (inFlight.current) return;
    inFlight.current = true;
    setBusy(true);
    setWhy(null);
    try {
      if (!yes) await shiftOfferService.decline(companyId!, offer.offerId);
      else if ((await shiftOfferService.accept(companyId!, offer)).status === 'accepted') {
        toast.success(t('offers.accepted'), 6000);
        // The new shift belongs in every list that was already read.
        client.invalidateQueries();
      }
    } catch (error: any) {
      if (OVER.includes(error?.code)) setWhy({ code: error.code, offerId: offer.offerId });
      else toast.error(error?.statusCode === 0 ? t('offers.signal') : apiError(t, error, 'decide.failed'));
    } finally {
      await client.invalidateQueries({ queryKey: ['shift-offers'] });
      inFlight.current = false;
      setBusy(false);
    }
  };

  const day = (value: string) => formatDay(requestDay(`${value.slice(0, 10)}T00:00:00Z`));
  // The site's wall clock, written as Schedule writes it.
  const time = (value: string) => formatTime(new Date(2000, 0, 1, Number(value.slice(11, 13)), Number(value.slice(14, 16))));

  return (
    <>
      {!!why && (
        <Panel>
          {/* A shift that was edited is no longer on offer; one that only started is, with new hours. */}
          <Fact bad>{t(`offers.${why.code === 'changed' && !data.some((o) => o.offerId === why.offerId) ? 'changed_gone' : why.code}`)}</Fact>
          <Button variant="ghost" label={t('offers.ok')} onPress={() => setWhy(null)} />
        </Panel>
      )}
      {data.map((offer) => (
        <Draft key={offer.offerId}>
          <Text style={s.title}>{t('offers.title')}</Text>
          <Text style={s.when}>{`${day(offer.start)}, ${t('offers.hours', { from: time(offer.start), to: time(offer.end) })}`}</Text>
          {!!offer.locationName && <Fact>{offer.locationName}</Fact>}
          <Fact>{t('offers.week_hours', { hours: numberText(offer.weekHours) })}</Fact>
          {offer.end.slice(0, 10) !== offer.start.slice(0, 10) && <Fact note>{t('offers.next_day', { day: day(offer.end) })}</Fact>}
          {offer.isRest && <Fact note>{t('offers.rest')}</Fact>}
          {offer.needsManager
            ? <Fact note>{t('offers.needs_manager')}</Fact>
            : <Button label={t('offers.accept')} onPress={() => answer(offer, true)} loading={busy} />}
          <Button variant="ghost" label={t('offers.decline')} onPress={() => answer(offer, false)} disabled={busy} />
        </Draft>
      ))}
    </>
  );
}

const s = StyleSheet.create({
  title: { fontSize: 19, lineHeight: 25, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text },
  when: { fontSize: 16, lineHeight: 22, fontWeight: '600', color: colors.text },
});
