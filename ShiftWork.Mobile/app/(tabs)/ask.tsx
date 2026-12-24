import { useEffect, useMemo, useRef, useState } from 'react';
import { StyleSheet, View } from 'react-native';
import { useLocalSearchParams, useRouter } from 'expo-router';
import { useQueryClient } from '@tanstack/react-query';
import { Draft, Fact, H2, Input, Page, Panel, Quiet, Row, Rows, Title } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { numberText } from '@/components/planning';
import { useMyHours } from '@/hooks/useMyHours';
import { useAccess } from '@/hooks/useAccess';
import { usePtoBalance } from '@/hooks/useContent';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { timeOffRequestService } from '@/services/time-off-request.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { apiError } from '@/utils/apiError';
import { understand, type Asked } from '@/utils/ask';
import { formatDay, localDay } from '@/utils/date.utils';
import { labelOf } from '@/utils/labels';

/** A person says what they need, the phone prepares it, and nothing leaves until they send it. */
export default function AskScreen() {
  const { t } = useTranslation();
  const router = useRouter();
  const { can, manages } = useAccess();
  const params = useLocalSearchParams<{ q?: string; at?: string; day?: string }>();
  const [asked, setAsked] = useState(params.q ?? '');
  const [text, setText] = useState('');
  useEffect(() => { setAsked(params.q ?? ''); }, [params.q, params.at]);

  const answer = useMemo<Asked | null>(() => {
    if (params.day && asked === params.q) {
      const [y, m, d] = params.day.split('-').map(Number);
      const day = new Date(y, m - 1, d);
      return { kind: 'time_off', type: 'PTO', start: day, end: day };
    }
    return asked ? understand(asked) : null;
  }, [asked, params.day, params.q]);

  const ask = (words: string) => { setAsked(words.trim()); setText(''); };
  return (
    <Page back={manages ? undefined : '/(tabs)/dashboard'}>
      {!asked && <Title title={t('ask.title')} text={t('ask.can')} />}
      {!!asked && <View style={s.bubble}><Text style={s.bubbleText}>{asked}</Text></View>}
      {answer?.kind === 'time_off' && <TimeOffDraft key={asked + (params.at ?? '')} asked={answer} onSent={() => { setAsked(''); router.navigate('/(tabs)/dashboard' as any); }} />}
      {answer?.kind === 'time_off_no_day' && <Panel><Text style={s.answer}>{t('ask.which_day')}</Text><Quiet>{t('ask.which_day_hint')}</Quiet></Panel>}
      {answer?.kind === 'hours' && <MyHours />}
      {answer?.kind === 'schedule' && <Panel><Text style={s.answer}>{t('ask.schedule')}</Text><Button label={t('ask.open_schedule')} onPress={() => router.navigate('/(tabs)/schedule' as any)} /></Panel>}
      {answer?.kind === 'add_person' && (can('people.create')
        ? <Prepared text={t('ask.person')} facts={[answer.name, answer.email, answer.phone]} missing={[!answer.name && t('staff.name'), !answer.email && t('staff.email')]} button={t('ask.check_add')} onPress={() => router.push({ pathname: '/people/new', params: { name: answer.name, email: answer.email, phone: answer.phone } } as any)} />
        : <Panel><Text style={s.answer}>{t('ask.person_not_allowed')}</Text></Panel>)}
      {answer?.kind === 'add_site' && (can('locations.create')
        ? <Prepared text={t('ask.site')} facts={[answer.name, answer.address ?? '']} missing={[!answer.name && t('sites.name')]} button={t('ask.check_add')} onPress={() => router.push({ pathname: '/sites/new', params: { name: answer.name, ...(answer.address ? { address: answer.address } : {}) } } as any)} />
        : <Panel><Text style={s.answer}>{t('ask.site_not_allowed')}</Text></Panel>)}
      {answer?.kind === 'unknown' && <Panel><Text style={s.answer}>{t('ask.unknown')}</Text><Quiet>{t('ask.can')}</Quiet></Panel>}
      <Input label={t(asked ? 'ask.again' : 'ask.yours')} placeholder={t('ask.example')} value={text} onChangeText={setText} onSubmitEditing={() => ask(text)} returnKeyType="send" />
      <Button variant={asked ? 'secondary' : 'primary'} label={t('ask.prepare')} onPress={() => ask(text)} disabled={!text.trim()} />
      {!asked && (
        <>
          <H2>{t('ask.try')}</H2>
          <Rows>
            {['ask.example', 'ask.example_sick', 'ask.example_hours', ...(can('people.create') ? ['ask.example_person'] : []), ...(can('locations.create') ? ['ask.example_site'] : [])].map((k) => <Row key={k} title={t(k)} onPress={() => ask(t(k))} />)}
          </Rows>
        </>
      )}
    </Page>
  );
}

function TimeOffDraft({ asked, onSent }: { asked: Extract<Asked, { kind: 'time_off' }>; onSent: () => void }) {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const client = useQueryClient();
  const { companyId, personId } = useAuthStore();
  const { data: balance } = usePtoBalance();
  const [sending, setSending] = useState(false);
  const { start, end, type } = asked;
  const hours = timeOffRequestService.calculateHoursRequested(start, end);
  const left = balance === undefined ? null : Math.round((balance - hours) * 100) / 100;
  const usesBalance = type === 'PTO' || type === 'Vacation';
  const days = start.getTime() === end.getTime() ? formatDay(start) : t('decide.days', { from: formatDay(start), to: formatDay(end) });

  const sent = useRef(false);
  const send = async () => {
    if (sent.current) return;
    sent.current = true;
    setSending(true);
    try {
      await timeOffRequestService.createTimeOffRequest(companyId, { personId: personId!, type, startDate: `${localDay(start)}T00:00:00Z`, endDate: `${localDay(end)}T00:00:00Z`, isPartialDay: false });
      client.invalidateQueries({ queryKey: ['timeOffRequests'] });
      toast.success(t('time_off.sent'));
      onSent();
    } catch (e: any) {
      toast.error(apiError(t, e, 'time_off.send_failed'));
      sent.current = false;
      setSending(false);
    }
  };

  return (
    <>
      <Draft>
        <Text style={s.answer}>{t('ask.draft', { type: labelOf(t, 'time_off_type', type), days })}</Text>
        {hours === 0 ? <Fact bad>{t('ask.weekend')}</Fact>
          : usesBalance && left !== null ? <Fact bad={left < 0}>{left < 0 ? t('ask.not_enough', { hours: numberText(hours), balance: numberText(balance ?? 0) }) : t('ask.left', { hours: numberText(hours), left: numberText(left) })}</Fact>
          : <Fact>{t('decide.hours', { hours: numberText(hours) })}</Fact>}
        <Fact>{t('ask.manager_gets')}</Fact>
        <Button label={t('ask.send')} onPress={send} loading={sending} />
        <Button variant="ghost" label={t('ask.by_hand')} disabled={sending}
          onPress={() => router.navigate({ pathname: '/(tabs)/time-off-request', params: { start: localDay(start), end: localDay(end), type } } as any)} />
      </Draft>
      <Quiet>{t('ask.nothing_sent')}</Quiet>
    </>
  );
}

/** A form the assistant filled in. Nothing is saved until the manager reads it and adds it there. */
function Prepared({ text, facts, missing, button, onPress }: {
  text: string; facts: string[]; missing: (string | false)[]; button: string; onPress: () => void;
}) {
  const { t } = useTranslation();
  const needed = missing.filter(Boolean).join(', ');
  return (
    <>
      <Draft>
        <Text style={s.answer}>{text}</Text>
        {facts.filter(Boolean).map((fact) => <Fact key={fact}>{fact}</Fact>)}
        {!!needed && <Fact bad>{t('ask.missing', { what: needed })}</Fact>}
        <Button label={button} onPress={onPress} />
      </Draft>
      <Quiet>{t('ask.nothing_sent')}</Quiet>
    </>
  );
}

function MyHours() {
  const { t } = useTranslation();
  const router = useRouter();
  const { week, savedAt, isLoading, lastKnownKey } = useMyHours();
  return (
    <Panel>
      <Text style={s.answer}>{week ? t('ask.hours', { hours: numberText(week.worked) }) : t(isLoading ? 'common.loading' : 'my_hours.not_read')}</Text>
      {!!week && <Quiet>{t('ask.hours_hint', { approved: numberText(week.approved), waiting: numberText(week.waiting) })}</Quiet>}
      {!!savedAt && <Quiet>{t(lastKnownKey, { when: formatDay(new Date(savedAt)) })}</Quiet>}
      <Button variant="secondary" label={t('my_hours.see')} onPress={() => router.navigate('/(tabs)/my-hours' as any)} />
    </Panel>
  );
}

const s = StyleSheet.create({
  bubble: { alignSelf: 'flex-end', maxWidth: '85%', backgroundColor: colors.primary, borderRadius: 12, borderBottomRightRadius: 2, paddingHorizontal: 16, paddingVertical: 12 },
  bubbleText: { fontSize: 16, lineHeight: 22, color: colors.onPrimary },
  answer: { fontSize: 19, lineHeight: 25, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text },
});
