import { useQuery } from '@tanstack/react-query';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useAuthStore } from '@/store/authStore';
import { useClockOutQuestions } from '@/hooks/useClockOutQuestions';
import { missingAnswer, toAnswers } from '@/utils/clockOutQuestions';
import { scheduleService } from '@/services/schedule.service';
import { peopleService } from '@/services/people.service';
import { getActiveClockInAt } from '@/utils';
import { logger } from '@/utils/logger';
import { apiError } from '@/utils/apiError';
import { localDay } from '@/utils/date.utils';
import { addDays } from '@/utils/hours';
import { isDraft, siteMidnight } from '@/utils/shift.utils';
import { dbService } from '@/services/db';
import { useTranslation } from '@/i18n';
import { useToast } from '@/hooks/useToast';
import { useShiftEvents, useClockMutation } from './queries';
import type { KioskQuestionDto, ScheduleShiftDto } from '@/types/api';
import type { ShiftEventDto } from '@/types/api';
import { useLocationName, useLocationDetails } from './queries';
import type { QuestionAnswers } from '@/components/screens/clock/SafetyQuestionnaire';

const EMPTY_EVENTS: ShiftEventDto[] = [];

export interface ClockActionData {
  events: ShiftEventDto[];
  loading: boolean;
  initializing: boolean;
  error: string | null;
  photoUri: string | null;
  cameraOpen: boolean;
  activeClockInAt: Date | null;
  elapsedSeconds: number;
  todayShift: ScheduleShiftDto | null;
  shiftLoading: boolean;
  shiftFailed: boolean;
  /** The questions being asked before this clock-out; null when nothing is asked. */
  safetyQuestions: KioskQuestionDto[] | null;
  missingQuestion: string | null;
  cancelClock: () => void;
  shiftLocationName: string | null;
  isClockedIn: boolean;
  siteRequiresNfc: boolean;
  siteHasNfcTag: boolean;
  answers: QuestionAnswers;
  setPhotoUri: (uri: string | null) => void;
  setCameraOpen: (open: boolean) => void;
  setAnswers: (answers: QuestionAnswers) => void;
  handleClock: () => Promise<void>;
}

export const useClockAction = (): ClockActionData => {
  const toast = useToast();
  const { t } = useTranslation();
  const { companyId, personId, name } = useAuthStore();
  const setPersonProfile = useAuthStore((s) => s.setPersonProfile);

  const [photoUri, setPhotoUri] = useState<string | null>(null);
  const [cameraOpen, setCameraOpen] = useState(false);
  const [activeClockInAt, setActiveClockInAt] = useState<Date | null>(null);
  const [elapsedSeconds, setElapsedSeconds] = useState(0);
  const [answers, setAnswers] = useState<QuestionAnswers>({});
  const [asking, setAsking] = useState<KioskQuestionDto[] | null>(null);
  const [missingQuestion, setMissingQuestion] = useState<string | null>(null);
  const finding = useRef(false);
  const [lookingUp, setLookingUp] = useState(false);

  // ── Shift events via React Query (replaces loadEvents useEffect chain) ──
  const {
    data: events = EMPTY_EVENTS,
    isLoading: initializing,
    isError,
    error: eventsError,
    fromPhone,
  } = useShiftEvents(companyId, personId);

  const lastEvent = useMemo(() => (events.length ? events[0] : null), [events]);
  const isClockedIn = lastEvent?.eventType === 'clockin' || !!activeClockInAt;

  // ── Today's shift query ──
  const today = localDay();
  const { data: todayShiftData, isLoading: shiftLoading, isError: shiftFailed } = useQuery({
    queryKey: ['todayShift', companyId, personId, today],
    queryFn: async (): Promise<ScheduleShiftDto | null> => {
      const from = siteMidnight(today);
      const mine = (shifts: ScheduleShiftDto[]) => shifts.find((s) => !isDraft(s) && new Date(s.startDate).toISOString().slice(0, 10) === today) ?? null;
      try {
        // Two days, for a night shift that ends tomorrow.
        return mine(await scheduleService.getPersonShifts(companyId!, personId!, from, siteMidnight(localDay(addDays(new Date(), 2)))));
      } catch (e) {
        // What this phone kept says where to go; if it kept nothing, that is not the same as having no shift.
        const kept = mine(await dbService.getUpcomingShifts(personId!, from, siteMidnight(localDay(addDays(new Date(), 1)))).catch(() => []));
        if (!kept) throw e;
        return kept;
      }
    },
    retry: 1,
    enabled: !!companyId && !!personId,
    staleTime: 5 * 60_000,
  });
  const todayShift = todayShiftData ?? null;

  // ── Location name for today's shift (dependent query) ──
  const { data: shiftLocationName = null } = useLocationName(companyId, todayShift?.locationId);

  // ── NFC settings of today's shift site ──
  const { data: shiftLocation = null } = useLocationDetails(companyId, todayShift?.locationId);
  const siteRequiresNfc = !!shiftLocation?.requireNfc;
  const siteHasNfcTag = !!shiftLocation?.nfcTagKey;

  const questions = useClockOutQuestions(companyId);
  const cancelClock = () => { setAsking(null); setAnswers({}); setMissingQuestion(null); };
  // Clocked out some other way, by a tag or the tablet: there is nothing left to ask.
  useEffect(() => { if (!isClockedIn) cancelClock(); }, [isClockedIn]);

  // ── Hydrate person name if missing ──
  useEffect(() => {
    if (!companyId || !personId || name) return;
    (async () => {
      try {
        const person = await peopleService.getPersonById(companyId, personId);
        if (person) setPersonProfile({ name: person.name ?? null, email: person.email ?? null });
      } catch { /* non-critical */ }
    })();
  }, [companyId, personId, name, setPersonProfile]);

  // ── Derive activeClockInAt from events ──
  useEffect(() => {
    const latest = events[0];
    let cancelled = false;

    (async () => {
      if (latest?.eventType === 'clockin') {
        const nextActiveClockInAt = new Date(latest.eventDate);
        if (cancelled) return;

        setActiveClockInAt((previous) => {
          const previousTime = previous?.getTime() ?? null;
          const nextTime = nextActiveClockInAt.getTime();
          return previousTime === nextTime ? previous : nextActiveClockInAt;
        });
      } else {
        const saved = await getActiveClockInAt();
        if (cancelled) return;

        const nextSavedClockInAt = saved ? new Date(saved) : null;
        setActiveClockInAt((previous) => {
          const previousTime = previous?.getTime() ?? null;
          const nextTime = nextSavedClockInAt?.getTime() ?? null;
          return previousTime === nextTime ? previous : nextSavedClockInAt;
        });
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [events]);

  // ── Elapsed timer ──
  useEffect(() => {
    const start = activeClockInAt
      || (lastEvent?.eventType === 'clockin' ? new Date(lastEvent.eventDate) : null);
    if (!isClockedIn || !start) { setElapsedSeconds(0); return; }
    const update = () => setElapsedSeconds(Math.max(0, Math.floor((Date.now() - start.getTime()) / 1000)));
    update();
    const id = setInterval(update, 1000);
    return () => clearInterval(id);
  }, [isClockedIn, activeClockInAt, lastEvent?.eventDate]);

  // ── Clock-in/out mutation ──
  const clockMutation = useClockMutation();

  const handleClock = async () => {
    if (!companyId) { toast.error(t('clock.please_login')); return; }
    if (!personId) { toast.error(t('clock.please_login')); return; }
    if (isClockedIn && !asking) {
      if (finding.current) return;
      finding.current = true;
      setLookingUp(true);
      const found = await questions.ready();
      finding.current = false;
      setLookingUp(false);
      if (found.length) { setAsking(found); return; }
    }
    const open = asking ? missingAnswer(asking, answers) : undefined;
    if (open) { setMissingQuestion(open.questionText); return; }
    try {
      // The answers travel with the punch, so they arrive even when it is sent later.
      const result = await clockMutation.mutateAsync({
        companyId, personId, isClockedIn, photoUri, locationId: todayShift?.locationId,
        answers: asking ? toAnswers(asking, answers) : [],
      });

      cancelClock();
      setPhotoUri(null);

      if (result?.status === 'waiting') toast.info(t('punch.saved'));
      else toast.success(isClockedIn ? t('clock.out_done') : t('clock.in_done'));
    } catch (e: any) {
      logger.error('[useClockAction] handleClock error:', e?.message);
      toast.error(apiError(t, e, 'clock.failed'));
    }
  };

  return {
    events,
    loading: clockMutation.isPending || lookingUp,
    initializing,
    error: isError ? ((eventsError as Error)?.message ?? t('errors.load_failed')) : fromPhone ? t('today.offline') : null,
    photoUri,
    cameraOpen,
    activeClockInAt,
    elapsedSeconds,
    todayShift,
    shiftLoading,
    shiftFailed,
    safetyQuestions: asking,
    missingQuestion,
    cancelClock,
    shiftLocationName,
    isClockedIn,
    siteRequiresNfc,
    siteHasNfcTag,
    answers,
    setPhotoUri,
    setCameraOpen,
    setAnswers: (next: QuestionAnswers) => { setAnswers(next); setMissingQuestion(null); },
    handleClock,
  };
};

