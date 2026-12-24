import { useState } from 'react';
import { ActivityIndicator, Image, Pressable, StyleSheet, View } from 'react-native';
import { useRouter } from 'expo-router';
import { Ionicons } from '@expo/vector-icons';
import PhotoCapture from '@/components/PhotoCapture';
import { Chip, H1, Quiet } from '@/components/kit';
import { NfcClockPanel } from '@/components/screens/clock/NfcClockPanel';
import { SafetyQuestionnaire } from '@/components/screens/clock/SafetyQuestionnaire';
import { WaitingPunches } from '@/components/screens/today/WaitingPunches';
import { Button } from '@/components/ui';
import { Text } from '@/components/ui/Text';
import { useClockAction } from '@/hooks/useClockAction';
import { useCompanyTimeZone } from '@/hooks/queries';
import { useMyLeave } from '@/hooks/useMyLeave';
import { useNfcAvailability } from '@/hooks/useNfcAvailability';
import { useToast } from '@/hooks/useToast';
import { useTranslation } from '@/i18n';
import { nfcService } from '@/services/nfc.service';
import { useAuthStore } from '@/store/authStore';
import { colors } from '@/styles/tokens';
import { formatScheduleTime, formatTime, localDay } from '@/utils/date.utils';
import { hasStarted } from '@/utils/shift.utils';
import { leaveOn, offHours, offOf } from '@/utils/timeOff';

/** The clock lives inside Today: one round button, and only what this site asks for around it. */
export function ClockPanel() {
  const { t } = useTranslation();
  const router = useRouter();
  const toast = useToast();
  const companyId = useAuthStore((s) => s.companyId);
  const zone = useCompanyTimeZone(companyId) ?? undefined;
  const c = useClockAction();
  const nfc = useNfcAvailability();
  const [scanning, setScanning] = useState(false);
  const shift = c.todayShift;
  const site = shift?.locationName ?? c.shiftLocationName;
  const last = c.events[0];
  const left = !c.isClockedIn && last?.eventType === 'clockout' && localDay(new Date(last.eventDate)) === localDay();
  const minutes = Math.floor(c.elapsedSeconds / 60);
  const leaves = useMyLeave();
  const off = shift ? offOf(shift, leaves) : null;
  const leave = off ? off.leave : leaveOn(leaves, localDay())[0];
  const dayOff = off ? off.full : !!leave && leave.from === undefined;
  // Who came in anyway still needs to know where, and until when.
  const resting = dayOff && !c.isClockedIn && !left;

  const title = c.isClockedIn ? t('today.so_far', { h: Math.floor(minutes / 60), m: minutes % 60 })
    : left ? t('today.left', { time: formatTime(last.eventDate) })
    : dayOff ? t('today.day_off')
    : shift ? t(hasStarted(shift) ? 'today.started' : 'today.starts', { time: formatScheduleTime(shift.startDate, zone) })
    : c.shiftLoading ? t('common.loading')
    : t(c.shiftFailed ? 'today.shift_unknown' : 'today.no_shift');

  const scan = async () => {
    setScanning(true);
    try {
      const tagKey = await nfcService.readTagKey(t('nfc.scan_prompt'));
      if (tagKey) router.push(`/t/${tagKey}` as any);
      else toast.error(t('nfc.error_not_loqzen'));
    } catch {
      // Scan cancelled by the employee or timed out: nothing to report.
    } finally {
      setScanning(false);
    }
  };

  return (
    <View style={s.all}>
      <View style={s.row}>
        <View style={s.text}>
          {c.isClockedIn && <Chip tone="good">{t('clock.status_in')}</Chip>}
          <H1>{title}</H1>
          {!!site && !resting && <Quiet>{site}</Quiet>}
          {!!leave && !dayOff && leave.from !== undefined && <Quiet>{offHours(t, leave)}</Quiet>}
          {!!shift && !left && !resting && <Quiet>{t('today.until', { time: formatScheduleTime(shift.endDate, zone) })}</Quiet>}
        </View>
        {!c.siteRequiresNfc && !c.safetyQuestions && (
          <Pressable
            style={({ pressed }) => [s.button, c.isClockedIn && s.out, (pressed || c.loading) && s.pressed]}
            onPress={c.handleClock}
            disabled={c.loading || c.initializing}
            accessibilityRole="button"
            // Without a label Android keeps announcing "busy" after the punch is done.
            accessibilityLabel={t(c.isClockedIn ? 'clock.clock_out' : 'clock.clock_in')}
            accessibilityState={{ busy: c.loading }}
          >
            {c.loading ? <ActivityIndicator color={colors.onPrimary} size="large" /> : (
              <>
                <Ionicons name="time-outline" size={36} color={colors.onPrimary} />
                <Text style={s.label}>{t(c.isClockedIn ? 'clock.clock_out' : 'clock.clock_in')}</Text>
              </>
            )}
          </Pressable>
        )}
      </View>
      {(!!c.error || c.shiftFailed) && <Text style={s.error} accessibilityRole="alert">{t('today.offline')}</Text>}
      <WaitingPunches />
      {!!c.safetyQuestions && (
        <>
          <SafetyQuestionnaire questions={c.safetyQuestions} answers={c.answers} onAnswersChange={c.setAnswers} />
          {!!c.missingQuestion && <Text style={s.missing} accessibilityRole="alert" accessibilityLiveRegion="polite">{t('clock.answer_missing', { question: c.missingQuestion })}</Text>}
          <Button label={t('clock.clock_out')} onPress={c.handleClock} loading={c.loading} />
          <Button variant="ghost" label={t('clock.cancel')} onPress={c.cancelClock} disabled={c.loading} />
        </>
      )}
      {(c.siteRequiresNfc || c.siteHasNfcTag) && (
        <NfcClockPanel siteName={site ?? null} required={c.siteRequiresNfc} availability={nfc} scanning={scanning} onScan={scan} />
      )}
      {!c.siteRequiresNfc && (
        <View style={s.photo}>
          {!!c.photoUri && <Image source={{ uri: c.photoUri }} style={s.thumb} accessibilityIgnoresInvertColors />}
          <Pressable style={s.link} onPress={() => c.setCameraOpen(true)} disabled={c.loading} accessibilityRole="button">
            <Ionicons name="camera-outline" size={20} color={colors.info} />
            <Text style={s.linkText}>{t(c.photoUri ? 'clock.retake_photo' : 'clock.add_photo')}</Text>
          </Pressable>
          {!!c.photoUri && (
            <Pressable style={s.link} onPress={() => c.setPhotoUri(null)} accessibilityRole="button"><Text style={s.linkText}>{t('clock.remove_photo')}</Text></Pressable>
          )}
        </View>
      )}
      <PhotoCapture visible={c.cameraOpen} onClose={() => c.setCameraOpen(false)} onCaptured={c.setPhotoUri} />
    </View>
  );
}

const s = StyleSheet.create({
  all: { gap: 12 },
  row: { flexDirection: 'row', alignItems: 'center', gap: 16 },
  text: { flex: 1, gap: 6 },
  button: { width: 144, height: 144, borderRadius: 72, backgroundColor: colors.primary, alignItems: 'center', justifyContent: 'center', gap: 6, padding: 12, elevation: 4, shadowColor: colors.text, shadowOpacity: 0.16, shadowRadius: 12, shadowOffset: { width: 0, height: 8 } },
  out: { backgroundColor: colors.clockOut },
  pressed: { opacity: 0.85 },
  label: { fontSize: 17, lineHeight: 21, fontWeight: '600', color: colors.onPrimary, textAlign: 'center' },
  error: { fontSize: 15, color: colors.warningText },
  missing: { fontSize: 15, color: colors.danger },
  photo: { flexDirection: 'row', alignItems: 'center', gap: 16, marginVertical: -6 },
  thumb: { width: 48, height: 48, borderRadius: 8 },
  link: { flexDirection: 'row', alignItems: 'center', gap: 8, minHeight: 48 },
  linkText: { fontSize: 15, fontWeight: '500', color: colors.info },
});
