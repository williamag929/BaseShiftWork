import { useEffect, useState } from 'react';
import { Stack, useLocalSearchParams, useRouter } from 'expo-router';
import { TagClockOutQuestions } from '@/components/screens/clock/TagClockOutQuestions';
import { NfcPunchResultView } from '@/components/screens/nfc/NfcPunchResultView';
import { useNfcPunch } from '@/hooks/useNfcPunch';
import { useTagRelaunch } from '@/hooks/useTagRelaunch';
import { usePendingTagStore } from '@/store/pendingTagStore';
import { isValidTagKey } from '@/utils/nfcTag';
import { hasSession } from '@/services/session';
import { getCompanyId, getUserData } from '@/utils/storage.utils';
import type { PunchEntry } from '@/services/punch-outbox.service';

type Session = { companyId: string; personId: number };

/** Opened by a tag link (https://t.loqzen.com/t/<key>) or by the in-app scan button. */
export default function NfcTapScreen() {
  const router = useRouter();
  const { tagKey: rawKey } = useLocalSearchParams<{ tagKey: string }>();
  const tagKey = typeof rawKey === 'string' && isValidTagKey(rawKey) ? rawKey : null;
  // undefined = still reading storage; null = signed out.
  const [session, setSession] = useState<Session | null | undefined>(undefined);
  const { state, punch, reset } = useNfcPunch(session?.companyId ?? null, session?.personId ?? null);

  // Read the stored sign-in directly: a tag can cold-start the app before the root layout restores it.
  useEffect(() => {
    let cancelled = false;
    (async () => {
      const [signedIn, user, companyId] = await Promise.all([hasSession(), getUserData(), getCompanyId()]);
      if (cancelled) return;
      setSession(signedIn && user?.personId && companyId ? { companyId, personId: Number(user.personId) } : null);
    })();
    return () => { cancelled = true; };
  }, []);

  useEffect(() => {
    if (session === null && tagKey) {
      usePendingTagStore.getState().setTagKey(tagKey);
      router.replace('/(auth)/login' as any);
    }
  }, [session, tagKey, router]);

  useEffect(() => {
    if (!session || !tagKey) return;
    reset();
    punch(tagKey);
  }, [session, tagKey, punch, reset]);

  // Same tag tapped again while this result is showing (end-of-day tap): the route and params are unchanged,
  // so the effect above will not re-run. The server's repeat guard covers a genuine double dispatch.
  useTagRelaunch(tagKey, () => {
    if (!session || !tagKey) return;
    reset();
    punch(tagKey);
  });

  const done = () => router.replace('/(tabs)/dashboard' as any);

  const view = (
    <NfcPunchResultView
      state={tagKey ? state : { status: 'error', kind: 'not_loqzen' }}
      onRetry={() => { if (tagKey) punch(tagKey); }}
      onDone={done}
    />
  );
  // Without signal the phone only expects a clock-out; with it, the server has said so.
  const out = state.status === 'success' ? !state.result.repeated && state.result.eventType === 'clockout'
    : state.status === 'waiting' && state.entry?.eventType === 'clockout';
  const entry = state.status === 'success' || state.status === 'waiting' ? state.entry : undefined;
  const sentAs = state.status === 'success' ? state.result.eventLogId : undefined;
  const clockedIn = state.status === 'success' && !state.result.repeated && state.result.eventType === 'clockin';
  // The questions stay, with what was typed, when the same tag is read again.
  const [asking, setAsking] = useState<{ entry: PunchEntry; sentAs?: string } | null>(null);
  useEffect(() => {
    if (out && entry) setAsking((now) => (now?.entry.eventLogId === entry.eventLogId ? now : { entry, sentAs }));
    else if (clockedIn) setAsking(null);
  }, [out, entry, sentAs, clockedIn]);

  return (
    <>
      <Stack.Screen options={{ headerShown: false, gestureEnabled: false }} />
      {asking && session ? (
        <TagClockOutQuestions key={asking.entry.eventLogId} companyId={session.companyId} entry={asking.entry} sentAs={asking.sentAs}>
          {view}
        </TagClockOutQuestions>
      ) : view}
    </>
  );
}
