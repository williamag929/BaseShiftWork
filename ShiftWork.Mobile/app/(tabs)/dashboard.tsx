import { useState } from 'react';
import { ActivityIndicator } from 'react-native';
import { useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { H2, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { SitesNotice } from '@/components/screens/SitesNotice';
import { AskBox } from '@/components/screens/today/AskBox';
import { ClockPanel } from '@/components/screens/today/ClockPanel';
import { OddDays } from '@/components/screens/today/OddDays';
import { ShiftOffers } from '@/components/screens/today/ShiftOffers';
import { DecisionCard } from '@/components/screens/today/DecisionCard';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { numberText } from '@/components/planning';
import { useShiftEvents } from '@/hooks/queries';
import { useMyHours } from '@/hooks/useMyHours';
import { useAccess } from '@/hooks/useAccess';
import { useKeepFresh, usePendingSafety, usePtoBalance, useUnreadBulletins } from '@/hooks/useContent';
import { useDecisions } from '@/hooks/useDecisions';
import { useTranslation } from '@/i18n';
import { useAuthStore } from '@/store/authStore';
import { useModeStore } from '@/store/modeStore';
import { colors } from '@/styles/tokens';
import { formatDay, formatTime, localDay } from '@/utils/date.utils';
import { labelOf } from '@/utils/labels';

const go = (screen: string) => `/(tabs)/${screen}` as any;

export default function TodayScreen() {
  const client = useQueryClient();
  const [refreshing, setRefreshing] = useState(false);
  const mode = useModeStore((s) => s.mode);
  const { manages } = useAccess();
  useKeepFresh();
  const refresh = async () => {
    setRefreshing(true);
    // Asked for by hand: who is free is checked again too.
    client.removeQueries({ queryKey: ['cover-check'] });
    await client.invalidateQueries().catch(() => {});
    setRefreshing(false);
  };
  return (
    <Page refreshing={refreshing} onRefresh={refresh}>
      <SitesNotice />
      <ShiftOffers />
      {mode === 'hand' ? <ByHand /> : manages ? <ManagerToday /> : <EmployeeToday />}
    </Page>
  );
}

function EmployeeToday() {
  const { t } = useTranslation();
  const router = useRouter();
  const talk = usePendingSafety().data?.[0];
  const bulletins = useUnreadBulletins().data ?? [];
  // Who may correct hours need not be a manager.
  const { odd } = useDecisions();
  return (
    <>
      <OddDays days={odd} />
      <ClockPanel />
      {!!talk && (
        <Panel>
          <Text style={{ fontSize: 19, lineHeight: 25, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text }}>{t('today.sign')}</Text>
          <Quiet>{talk.durationMinutes ? t('today.talk_minutes', { title: talk.title, count: talk.durationMinutes }) : talk.title}</Quiet>
          <Button label={t('today.read_sign')} onPress={() => router.push(`/safety/${talk.safetyContentId}` as any)} />
        </Panel>
      )}
      {bulletins.length > 0 && (
        <Rows>
          <Row icon="megaphone-outline" title={t(bulletins.length === 1 ? 'today.bulletin' : 'today.bulletins', { count: bulletins.length })} text={bulletins[0].title} onPress={() => router.navigate(go('bulletins'))} />
        </Rows>
      )}
      <MyDay />
      <Rows><HoursRow /></Rows>
      <AskBox />
    </>
  );
}

/** The same number of hours as on every other screen; the days and what is approved are one tap away. */
function HoursRow() {
  const { t } = useTranslation();
  const router = useRouter();
  const { week } = useMyHours();
  return <Row icon="time-outline" title={t('my_hours.title')} text={week ? t('my_hours.this_week', { hours: numberText(week.worked) }) : null} onPress={() => router.navigate(go('my-hours'))} />;
}

/** The punches of today. Nothing is listed that hasn't happened. */
function MyDay() {
  const { t } = useTranslation();
  const { companyId, personId } = useAuthStore();
  const { data = [] } = useShiftEvents(companyId, personId);
  const today = data.filter((e) => localDay(new Date(e.eventDate)) === localDay()).reverse();
  if (!today.length) return null;
  return (
    <>
      <H2>{t('today.my_day')}</H2>
      <Rows>
        {today.map((e) => (
          <Row
            key={e.eventLogId}
            icon={e.pending ? 'time-outline' : e.geofenceStatus === 'Outside' ? 'alert-circle-outline' : 'checkmark-circle-outline'}
            title={`${labelOf(t, 'event', e.eventType)}, ${formatTime(e.eventDate)}`}
            text={e.pending ? t('punch.row_waiting') : e.geofenceStatus === 'Inside' ? t('today.at_site') : e.geofenceStatus === 'Outside' ? t('today.away') : null}
          />
        ))}
      </Rows>
    </>
  );
}

function ManagerToday() {
  const { t } = useTranslation();
  const router = useRouter();
  const [later, setLater] = useState<string[]>([]);
  const { list, busy, loading, failed, toReview, odd, ownWaiting } = useDecisions(later);
  const open = list.filter((d) => !later.includes(d.id));
  const [first] = open;
  // A day to correct waits for this person too.
  const waiting = open.length + odd.length;
  return (
    <>
      <Title
        title={loading ? t('common.loading') : waiting ? t(waiting === 1 ? 'decide.one' : 'decide.many', { count: waiting }) : t(failed ? 'decide.not_read' : 'decide.none')}
        text={waiting || loading ? formatDay(new Date()) : failed ? t('decide.part_not_read') : t('decide.none_text')}
      />
      {loading && <ActivityIndicator color={colors.primary} />}
      {!!first && <DecisionCard decision={first} busy={busy} onLater={() => setLater((ids) => [...ids, first.id])} />}
      {later.length > 0 && !first && <Button variant="secondary" label={t('decide.show_later')} onPress={() => setLater([])} />}
      {failed && waiting > 0 && <Quiet>{t('decide.part_not_read')}</Quiet>}
      {ownWaiting > 0 && <Quiet>{t(ownWaiting === 1 ? 'decide.own_one' : 'decide.own', { count: ownWaiting })}</Quiet>}
      <OddDays days={odd} />
      {!odd.length && toReview > 0 && <Quiet>{t(toReview === 1 ? 'decide.review_one' : 'decide.review', { count: toReview })}</Quiet>}
      <H2>{t('today.your_shift')}</H2>
      <ClockPanel />
      <MyDay />
      <Rows>
        <Row icon="calendar-outline" title={t('schedule.mine')} onPress={() => router.navigate(go('schedule'))} />
        <HoursRow />
        <Row icon="person-outline" title={t('tabs.profile')} onPress={() => router.navigate(go('profile'))} />
      </Rows>
    </>
  );
}

function ByHand() {
  const { t } = useTranslation();
  const router = useRouter();
  const { can, manages } = useAccess();
  const adds = can('people.create') || can('people.update');
  const builds = can('locations.create') || can('locations.update');
  const talks = usePendingSafety();
  const bulletins = useUnreadBulletins();
  const balance = usePtoBalance();
  const decisions = useDecisions();
  const { confirms, data: yeses, isError: yesesUnread } = decisions.waiting;
  const count = (n?: number) => (n ? String(n) : null);
  const say = (q: { data?: unknown[]; isError: boolean }, some: string, none: string) =>
    q.data ? (q.data.length ? t(some, { count: q.data.length }) : t(none)) : q.isError ? t('today.not_read') : null;
  const waiting = (kind: 'time_off' | 'hours') => {
    const n = decisions.list.filter((d) => d.kind === kind).length;
    const { isError, data } = decisions.state[kind];
    const all = n + (kind === 'hours' ? decisions.odd.length : 0);
    return { text: isError ? t('today.not_read') : data && !all ? t('hand.nothing') : null, chip: count(all) };
  };
  return (
    <>
      <ClockPanel />
      {(manages || confirms || decisions.correctsHours) && (
        <>
          <H2>{t('hand.waiting')}</H2>
          <Rows>
            {confirms && (
              <Row
                icon="swap-horizontal-outline" title={t('yeses.row')} chip={count(yeses?.length)}
                text={yesesUnread ? t('today.not_read') : yeses && !yeses.length ? t('hand.nothing') : null}
                // The soonest one; confirming it brings the next to the front.
                onPress={yeses?.length ? () => router.push({ pathname: go('shift-edit'), params: { id: yeses[0].shiftId } }) : undefined}
              />
            )}
            {can('timeoff-requests.approve') && <Row icon="sunny-outline" title={t('hand.time_off')} {...waiting('time_off')} onPress={() => router.navigate({ pathname: go('approvals'), params: { kind: 'time_off' } })} />}
            {(can('shift-summary-approvals.update') || can('shift-events.update')) && <Row icon="time-outline" title={t('hand.hours')} {...waiting('hours')} onPress={() => router.navigate({ pathname: go('approvals'), params: { kind: 'hours' } })} />}
          </Rows>
          <H2>{t('hand.for_you')}</H2>
        </>
      )}
      <Rows>
        <Row icon="shield-checkmark-outline" title={t('tabs.safety')} text={say(talks, 'hand.talks', 'hand.talks_none')} chip={count(talks.data?.length)} onPress={() => router.navigate(go('safety'))} />
        <Row icon="megaphone-outline" title={t('tabs.bulletins')} text={say(bulletins, 'hand.unread', 'hand.unread_none')} chip={count(bulletins.data?.length)} onPress={() => router.navigate(go('bulletins'))} />
        <HoursRow />
        <Row icon="sunny-outline" title={t('hand.time_off_mine')} text={balance.data === undefined ? null : t('hand.balance', { hours: Math.round(balance.data * 100) / 100 })} onPress={() => router.navigate(go('time-off-request'))} />
        <Row icon="document-text-outline" title={t('documents.title')} text={t('hand.documents')} onPress={() => router.navigate(go('documents'))} />
        {(can('reports.submit') || can('reports.approve')) && <Row icon="clipboard-outline" title={t('daily_report.title')} text={t('hand.report')} onPress={() => router.navigate(go('daily-report'))} />}
        {manages && <Row icon="calendar-outline" title={t('schedule.mine')} onPress={() => router.navigate(go('schedule'))} />}
        {manages && <Row icon="person-outline" title={t('tabs.profile')} onPress={() => router.navigate(go('profile'))} />}
      </Rows>
      {(adds || builds) && (
        <>
          <H2>{t('profile.company')}</H2>
          <Rows>
            {adds && <Row icon="people-outline" title={t('staff.title')} onPress={() => router.push('/people' as any)} />}
            {builds && <Row icon="location-outline" title={t('sites.title')} onPress={() => router.push('/sites' as any)} />}
          </Rows>
        </>
      )}
    </>
  );
}
