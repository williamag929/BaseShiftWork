import { useCallback, useRef, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import * as Device from 'expo-device';
import * as Haptics from 'expo-haptics';
import { getActiveClockInAt, getQuickLocation } from '@/utils';
import { rememberPunch } from '@/hooks/punchCache';
import { shiftEventsKey } from '@/hooks/queries';
import { outbox, punchNow, sentEvent } from '@/services/punch-outbox';
import { FINAL_CODES, type PunchEntry } from '@/services/punch-outbox.service';
import type { NfcPunchResult, ShiftEventDto } from '@/types/api';

export type NfcPunchErrorKind = 'offline' | 'unknown_tag' | 'signed_out' | 'second_step' | 'not_loqzen' | 'review' | 'already_in' | 'not_in' | 'rejected' | 'failed';

export type NfcPunchState =
  | { status: 'idle' }
  | { status: 'sending' }
  | { status: 'waiting'; eventDate: string; entry?: PunchEntry }
  | { status: 'success'; result: NfcPunchResult; entry?: PunchEntry }
  | { status: 'error'; kind: NfcPunchErrorKind; message?: string };

/** api-client rejects with { statusCode, message }; statusCode 0 means no response (offline). */
export function classifyNfcPunchError(error: unknown): NfcPunchErrorKind {
  const { statusCode, code } = (error ?? {}) as { statusCode?: number; code?: string };
  if (code === 'second_step_required') return 'second_step';
  if (statusCode === 0) return 'offline';
  if (code === 'ALREADY_ON_SHIFT') return 'already_in';
  if (code === 'NOT_ON_SHIFT') return 'not_in';
  if (code === 'TAG_NOT_FOUND') return 'unknown_tag';
  if (code && FINAL_CODES.includes(code)) return 'review';
  if (statusCode === 404) return 'unknown_tag';
  if (statusCode === 401) return 'signed_out';
  if (statusCode === 400 || statusCode === 403) return 'rejected';
  return 'failed';
}

export function useNfcPunch(companyId: string | null, personId: number | null) {
  const queryClient = useQueryClient();
  const [state, setState] = useState<NfcPunchState>({ status: 'idle' });
  const inFlight = useRef(false);

  const reset = useCallback(() => setState({ status: 'idle' }), []);

  const punch = useCallback(async (tagKey: string) => {
    if (!companyId || !personId || inFlight.current) return;
    inFlight.current = true;
    const eventDate = new Date().toISOString();
    setState({ status: 'sending' });

    try {
      const geoLocation = await getQuickLocation();
      // In or out is the server's to say. Until it does, the phone expects the opposite of the last punch.
      const events = queryClient.getQueryData<ShiftEventDto[]>(shiftEventsKey(companyId, personId)) ?? [];
      const waiting = outbox.getSnapshot().filter((p) => p.status === 'pending' && p.personId === personId);
      const last = waiting.at(-1)?.eventType ?? events[0]?.eventType ?? (await getActiveClockInAt() ? 'clockin' : 'clockout');

      // Written down first; tapping again within a minute finds the same one.
      const { entry, outcome } = await punchNow({
        companyId, personId, kind: 'tag', tagKey, eventDate, eventType: last === 'clockin' ? 'clockout' : 'clockin',
        geoLocation: geoLocation ?? undefined, device: Device.modelName ?? 'mobile-device',
      });

      if (outcome.status === 'sent') {
        const result = outcome.result as NfcPunchResult;
        if (!result.repeated) {
          await rememberPunch(queryClient, companyId, personId, sentEvent(entry, result));
          queryClient.invalidateQueries({ queryKey: ['dashboard', companyId, personId] });
        }
        Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
        setState({ status: 'success', result, entry });
        return;
      }

      const error = outcome.error;
      const kind = error ? classifyNfcPunchError(error) : 'offline';
      // These need the person to do something; anything else just waits.
      if (outcome.status === 'waiting' && kind !== 'signed_out' && kind !== 'second_step') {
        Haptics.notificationAsync(Haptics.NotificationFeedbackType.Success);
        setState({ status: 'waiting', eventDate: entry.eventDate, entry });
        return;
      }
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
      setState({ status: 'error', kind, message: (error as { message?: string })?.message });
    } catch (error) {
      Haptics.notificationAsync(Haptics.NotificationFeedbackType.Error);
      setState({ status: 'error', kind: 'failed', message: (error as { message?: string })?.message });
    } finally {
      inFlight.current = false;
    }
  }, [companyId, personId, queryClient]);

  return { state, punch, reset };
}
