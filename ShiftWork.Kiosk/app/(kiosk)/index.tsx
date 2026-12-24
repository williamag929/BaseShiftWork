import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  View,
  Text,
  Pressable,
  TextInput,
  StyleSheet,
  ActivityIndicator,
  RefreshControl,
  useWindowDimensions,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { FlashList } from '@shopify/flash-list';
import { Image } from 'expo-image';
import { useQuery } from '@tanstack/react-query';
import { Ionicons } from '@expo/vector-icons';

import * as Haptics from 'expo-haptics';
import { kioskService } from '@/services/kiosk.service';
import { useDeviceStore } from '@/store/deviceStore';
import { useSessionStore } from '@/store/sessionStore';
import { useConfigStore } from '@/store/configStore';
import { usePunchNavigator } from '@/hooks/usePunchNavigator';
import { RefusedNotice } from '@/components/RefusedNotice';
import { VersionNotice } from '@/components/VersionNotice';
import { gridColumns, CONTROL_BORDER, PLACEHOLDER } from '@/services/look';
import { nextEventType, shouldShowLoadError } from '@/services/punchFlow';
import { applyPendingStatus, RECENT_MARGIN_MS } from '@/services/outbox.service';
import { useOutboxStatus } from '@/services/outbox';
import { colors, spacing, radius, typography, shadow } from '@/styles/tokens';
import { useTranslation } from '@/i18n';
import type { KioskEmployee } from '@/types';

const AVATAR_SIZE = 88;

function EmployeeCard({
  employee,
  index,
  onPress,
}: {
  employee: KioskEmployee;
  index: number;
  onPress: () => void;
}) {
  const { t } = useTranslation();

  return (
    <View style={styles.cell}>
      <Pressable
        style={({ pressed }) => [styles.card, pressed && styles.cardPressed]}
        onPress={onPress}
        accessible
        accessibilityRole="button"
        accessibilityLabel={t('kiosk_app.clock_aria', { name: employee.name })}
      >
        <View style={[
          styles.avatarRing,
          employee.statusShiftWork === 'OnShift' && styles.avatarRingActive,
        ]}>
          {employee.photoUrl ? (
            <Image
              source={{ uri: employee.photoUrl }}
              style={styles.avatar}
              contentFit="cover"
              transition={200}
            />
          ) : (
            <View style={[styles.avatar, styles.avatarPlaceholder]}>
              <Text style={styles.avatarInitial}>
                {employee.name.charAt(0).toUpperCase()}
              </Text>
            </View>
          )}
        </View>
        <Text style={styles.name} numberOfLines={3}>
          {employee.name}
        </Text>
        {employee.statusShiftWork === 'OnShift' && (
          <View style={styles.onShiftBadge}>
            <Text style={styles.onShiftText}>{t('kiosk_app.on_shift')}</Text>
          </View>
        )}
      </Pressable>
    </View>
  );
}

export default function EmployeeListScreen() {
  const { t } = useTranslation();
  const companyId = useDeviceStore((s) => s.companyId);
  const locationId = useDeviceStore((s) => s.locationId);
  const startPunch = useSessionStore((s) => s.startPunch);
  const refreshConfig = useConfigStore((s) => s.refresh);
  const goNext = usePunchNavigator();
  const hasNfcTag = useConfigStore((s) => s.config.hasNfcTag);
  const columns = gridColumns(useWindowDimensions().width);
  const { entries, recentSent } = useOutboxStatus();
  const [search, setSearch] = useState('');
  const busyRef = useRef(false);

  const { data, isLoading, error, refetch, isRefetching, dataUpdatedAt } = useQuery({
    queryKey: ['kiosk-employees', companyId],
    queryFn: () => kioskService.getEmployees(companyId),
    refetchInterval: 45_000, // auto-refresh every 45 s
    staleTime: 30_000,
  });

  // Keep the site's PIN/photo switches fresh on the same 45 s cadence.
  useQuery({
    queryKey: ['kiosk-config', companyId, locationId],
    queryFn: async () => {
      await refreshConfig(companyId, locationId);
      return true;
    },
    refetchInterval: 45_000,
    staleTime: 30_000,
  });

  // Server status with this tablet's own unsent punches applied, so In/Out stays right offline.
  // Recently sent punches stay applied until the fetched list is newer than the send.
  const employees = useMemo(
    () => applyPendingStatus(data ?? [], entries, recentSent, dataUpdatedAt),
    [data, entries, recentSent, dataUpdatedAt]
  );

  // After a send, refetch once the server has surely applied it (past the overlay margin).
  const lastSentAt = recentSent.reduce((max, r) => Math.max(max, r.sentAt), 0);
  useEffect(() => {
    if (!lastSentAt) return undefined;
    const id = setTimeout(() => void refetch(), RECENT_MARGIN_MS + 500);
    return () => clearTimeout(id);
  }, [lastSentAt, refetch]);
  const filtered = employees.filter((e) =>
    e.name.toLowerCase().includes(search.toLowerCase())
  );

  const handleSelectEmployee = useCallback(
    async (employee: KioskEmployee) => {
      // A second tap while the first is still being processed must not punch twice.
      if (busyRef.current) return;
      busyRef.current = true;
      try {
        await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Medium);
        startPunch(employee, nextEventType(employee.statusShiftWork));
        await goNext('start');
      } finally {
        setTimeout(() => {
          busyRef.current = false;
        }, 1000);
      }
    },
    [startPunch, goNext]
  );

  if (isLoading) {
    return (
      <View style={styles.center}>
        <ActivityIndicator size="large" color={colors.primary} />
      </View>
    );
  }

  if (shouldShowLoadError({ error, data })) {
    return (
      <View style={styles.center}>
        <Text style={styles.errorText}>{t('kiosk_app.load_employees_error')}</Text>
        <Pressable style={styles.retryBtn} onPress={() => refetch()} accessibilityRole="button">
          <Text style={styles.retryText}>{t('kiosk_app.retry')}</Text>
        </Pressable>
      </View>
    );
  }

  return (
    <SafeAreaView style={styles.safe} edges={['bottom', 'left', 'right']}>
      <RefusedNotice names={new Map(employees.map((e) => [e.personId, e.name]))} />
      <View style={styles.searchRow}>
        <View style={styles.searchInputWrapper}>
          <Ionicons name="search" size={22} color={colors.textMuted} style={styles.searchIcon} />
          <TextInput
            style={styles.searchInput}
            placeholder={t('kiosk_app.search_placeholder')}
            placeholderTextColor={PLACEHOLDER}
            value={search}
            onChangeText={setSearch}
            clearButtonMode="while-editing"
          />
        </View>
        <Text style={styles.tap}>{t('kiosk_app.tap_hint')}</Text>
      </View>

      {hasNfcTag && (
        <View style={styles.tagRow}>
          <Ionicons name="phone-portrait-outline" size={24} color={colors.primary} />
          <Text style={styles.tagHint}>{t('kiosk_app.nfc_hint')}</Text>
        </View>
      )}

      {filtered.length === 0 ? (
        <View style={styles.center}>
          <Text style={styles.emptyText}>{t('kiosk_app.no_employees')}</Text>
        </View>
      ) : (
        <FlashList
          data={filtered}
          keyExtractor={(item) => String(item.personId)}
          key={columns}
          numColumns={columns}
          renderItem={({ item, index }) => (
            <EmployeeCard
              employee={item}
              index={index}
              onPress={() => handleSelectEmployee(item)}
            />
          )}
          refreshControl={
            <RefreshControl
              refreshing={isRefetching}
              onRefresh={refetch}
              tintColor={colors.primary}
            />
          }
          contentContainerStyle={styles.list}
        />
      )}
      <VersionNotice place="idle" />
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  safe: { flex: 1, backgroundColor: colors.background },
  searchRow: {
    flexDirection: 'row',
    alignItems: 'center',
    paddingHorizontal: spacing.xl,
    paddingVertical: spacing.md,
    gap: spacing.lg,
  },
  searchInputWrapper: { flex: 1, flexDirection: 'row', alignItems: 'center', backgroundColor: colors.surface, borderWidth: 1, borderColor: CONTROL_BORDER, borderRadius: radius.full, paddingHorizontal: spacing.md },
  searchIcon: { marginRight: spacing.sm },
  searchInput: { flex: 1, minHeight: 56, paddingVertical: spacing.sm, color: colors.text, ...typography.body },
  tap: { ...typography.callout, color: colors.textSecondary, flexShrink: 1, maxWidth: '40%' },
  tagRow: {
    flexDirection: 'row',
    alignItems: 'center',
    justifyContent: 'center',
    gap: spacing.sm,
    paddingHorizontal: spacing.xl,
    paddingBottom: spacing.sm,
  },
  tagHint: { ...typography.callout, color: colors.text, flexShrink: 1, textAlign: 'center' },
  list: { padding: spacing.md },
  cell: { flex: 1 },
  card: { flex: 1, minHeight: 208, margin: spacing.sm, backgroundColor: colors.surface, borderWidth: 1, borderColor: colors.surfaceBorder, borderRadius: radius.xl, alignItems: 'center', padding: spacing.md, gap: spacing.sm, ...shadow.card },
  cardPressed: { backgroundColor: colors.surfaceElevated },
  avatarRing: {
    padding: 3,
    borderRadius: radius.full,
    borderWidth: 2.5,
    borderColor: 'transparent',
  },
  avatarRingActive: {
    borderColor: colors.clockIn,
  },
  avatar: {
    width: AVATAR_SIZE,
    height: AVATAR_SIZE,
    borderRadius: radius.full,
  },
  avatarPlaceholder: {
    backgroundColor: colors.primary,
    justifyContent: 'center',
    alignItems: 'center',
  },
  avatarInitial: { fontSize: 34, fontWeight: '700' as const, color: colors.textOnPrimary },
  name: { ...typography.body, fontWeight: '600' as const, color: colors.text, textAlign: 'center' },
  onShiftBadge: {
    backgroundColor: colors.clockIn + '22',
    borderRadius: radius.full,
    paddingHorizontal: spacing.sm,
    paddingVertical: 2,
    borderWidth: 1,
    borderColor: colors.clockIn + '55',
  },
  onShiftText: { ...typography.caption, fontWeight: '700' as const, color: colors.clockIn },
  center: { flex: 1, justifyContent: 'center', alignItems: 'center', gap: spacing.md, padding: spacing.xl, backgroundColor: colors.background },
  errorText: { ...typography.body, color: colors.danger, textAlign: 'center' },
  emptyText: { ...typography.body, color: colors.textSecondary },
  retryBtn: { minHeight: 56, justifyContent: 'center', backgroundColor: colors.primary, paddingHorizontal: spacing.xxl, borderRadius: radius.md },
  retryText: { ...typography.title, color: colors.textOnPrimary },
});
