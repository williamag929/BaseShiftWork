import { useState } from 'react';
import { Panel, Quiet } from '@/components/kit';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useWaitingPunches } from '@/hooks/useWaitingPunches';
import { useTranslation } from '@/i18n';
import { outbox } from '@/services/punch-outbox';
import type { PunchEntry } from '@/services/punch-outbox.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { formatDay, formatTime, localDay } from '@/utils/date.utils';
import { labelOf } from '@/utils/labels';

const title = { fontSize: 17, lineHeight: 23, fontFamily: 'IBMPlexSans-SemiBold', color: colors.text } as const;

/** Punches still on this phone. Shown in both modes, so nobody believes the office has what it doesn't. */
export function WaitingPunches() {
  const { t } = useTranslation();
  const { companyId, personId } = useAuthStore();
  const kept = useWaitingPunches(companyId, personId);
  const [sending, setSending] = useState(false);
  const waiting = kept.filter((p) => p.status === 'pending');
  const refused = kept.filter((p) => p.status === 'failed');

  // The day too when it isn't today: a punch can wait overnight.
  const when = (p: PunchEntry) => {
    const at = new Date(p.eventDate);
    const day = localDay(at) === localDay() ? '' : `${formatDay(at)}, `;
    return `${labelOf(t, 'event', p.eventType)}, ${day}${formatTime(at)}`;
  };
  const send = async () => {
    setSending(true);
    await outbox.retryNow().catch(() => {});
    setSending(false);
  };

  return (
    <>
      {waiting.length > 0 && (
        <Panel>
          <Text style={title} accessibilityRole="alert">{t(waiting.length === 1 ? 'punch.waiting_one' : 'punch.waiting', { count: waiting.length })}</Text>
          {waiting.map((p) => <Text key={p.eventLogId} style={{ fontSize: 16, color: colors.text }}>{when(p)}</Text>)}
          <Quiet>{t('punch.waiting_text')}</Quiet>
          <Button variant="secondary" label={t('punch.send_now')} loading={sending} onPress={send} />
        </Panel>
      )}
      {refused.map((p) => (
        <Panel key={p.eventLogId}>
          <Text style={[title, { color: colors.danger }]} accessibilityRole="alert">{t('punch.refused_title')}</Text>
          <Text style={{ fontSize: 16, color: colors.text }}>{when(p)}</Text>
          <Quiet>{t(p.errorCode === 'NFC_REQUIRED' ? 'punch.refused_nfc' : 'punch.refused_text')}</Quiet>
          <Button variant="secondary" label={t('punch.seen')} onPress={() => { outbox.dismiss(p.eventLogId); }} />
        </Panel>
      ))}
    </>
  );
}
