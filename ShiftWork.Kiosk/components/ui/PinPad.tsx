import React, { useCallback, useRef } from 'react';
import {
  View,
  Text,
  Pressable,
  StyleSheet,
  Animated,
  type ViewStyle,
} from 'react-native';
import * as Haptics from 'expo-haptics';
import { colors, spacing, radius } from '@/styles/tokens';
import { MAX_FONT_SCALE, PAD } from '@/services/look';
import { Ionicons } from '@expo/vector-icons';

// ─── Types ───────────────────────────────────────────────────────────────────
interface PinPadProps {
  value: string;
  maxLength?: number;
  onChange: (pin: string) => void;
  onSubmit?: (pin: string) => void;
  style?: ViewStyle;
  error?: boolean;
  keySize?: number;
  keyGap?: number;
  deleteLabel: string;
}

// ─── Constants ────────────────────────────────────────────────────────────────
const KEYS = ['1', '2', '3', '4', '5', '6', '7', '8', '9', '', '0', 'del'] as const;

// ─── AnimatedKey ──────────────────────────────────────────────────────────────
function AnimatedKey({
  keyValue,
  size,
  deleteLabel,
  onPress,
}: {
  keyValue: string;
  size: number;
  deleteLabel: string;
  onPress: (k: string) => void;
}) {
  const scale = useRef(new Animated.Value(1)).current;

  const handlePressIn = useCallback(() => {
    Animated.spring(scale, {
      toValue: 0.88,
      friction: 6,
      tension: 220,
      useNativeDriver: true,
    }).start();
  }, [scale]);

  const handlePressOut = useCallback(() => {
    Animated.spring(scale, {
      toValue: 1,
      friction: 6,
      tension: 220,
      useNativeDriver: true,
    }).start();
  }, [scale]);

  const isDel = keyValue === 'del';

  return (
    <Animated.View style={{ width: size, height: size, transform: [{ scale }] }}>
      <Pressable
        style={({ pressed }) => [
          styles.key,
          { width: size, height: size },
          pressed && styles.keyPressed,
          isDel && styles.keyDel,
        ]}
        onPress={() => onPress(keyValue)}
        onPressIn={handlePressIn}
        onPressOut={handlePressOut}
        accessible
        accessibilityRole="button"
        accessibilityLabel={isDel ? deleteLabel : keyValue}
      >
        {isDel ? (
          <Ionicons name="backspace-outline" size={32} color={colors.text} />
        ) : (
          <Text style={styles.keyDigit} maxFontSizeMultiplier={MAX_FONT_SCALE}>{keyValue}</Text>
        )}
      </Pressable>
    </Animated.View>
  );
}

// ─── Component ────────────────────────────────────────────────────────────────
export function PinPad({
  value,
  maxLength = 4,
  onChange,
  onSubmit,
  style,
  error = false,
  keySize = 82,
  keyGap = spacing.md,
  deleteLabel,
}: PinPadProps) {
  const shakeX = useRef(new Animated.Value(0)).current;

  const shake = useCallback(() => {
    Animated.sequence([
      Animated.timing(shakeX, { toValue: -12, duration: 50, useNativeDriver: true }),
      Animated.timing(shakeX, { toValue: 12, duration: 50, useNativeDriver: true }),
      Animated.timing(shakeX, { toValue: -8, duration: 50, useNativeDriver: true }),
      Animated.timing(shakeX, { toValue: 8, duration: 50, useNativeDriver: true }),
      Animated.timing(shakeX, { toValue: 0, duration: 50, useNativeDriver: true }),
    ]).start();
  }, [shakeX]);

  React.useEffect(() => {
    if (error) shake();
  }, [error, shake]);

  const handleKey = useCallback(
    async (key: string) => {
      await Haptics.impactAsync(Haptics.ImpactFeedbackStyle.Light);
      if (key === 'del') {
        onChange(value.slice(0, -1));
      } else if (key !== '' && value.length < maxLength) {
        const next = value + key;
        onChange(next);
        if (next.length === maxLength) {
          onSubmit?.(next);
        }
      }
    },
    [value, maxLength, onChange, onSubmit]
  );

  return (
    <View style={[styles.container, style]}>
      {/* PIN dots */}
      <Animated.View style={[styles.dotsRow, { transform: [{ translateX: shakeX }] }]}>
        {Array.from({ length: maxLength }).map((_, i) => (
          <View
            key={i}
            style={[
              styles.dot,
              i < value.length && styles.dotFilled,
              error && styles.dotError,
            ]}
          />
        ))}
      </Animated.View>

      {/* Key grid */}
      <View style={[styles.grid, { width: keySize * 3 + keyGap * 2, gap: keyGap }]}>
        {KEYS.map((key, idx) => {
          if (key === '') return <View key={idx} style={{ width: keySize, height: keySize }} />;
          return (
            <AnimatedKey key={idx} keyValue={key} size={keySize} deleteLabel={deleteLabel} onPress={handleKey} />
          );
        })}
      </View>
    </View>
  );
}

// ─── Styles ───────────────────────────────────────────────────────────────────
const styles = StyleSheet.create({
  container: { alignItems: 'center', gap: PAD.gap },
  dotsRow: {
    flexDirection: 'row',
    gap: spacing.xl,
    marginBottom: PAD.dotsMargin,
  },
  dot: { width: PAD.dot, height: PAD.dot, borderRadius: radius.full, borderWidth: 2, borderColor: colors.textSecondary, backgroundColor: 'transparent' },
  dotFilled: {
    backgroundColor: colors.primary,
    borderColor: colors.primary,
  },
  dotError: {
    borderColor: colors.danger,
    backgroundColor: colors.danger,
  },
  grid: { flexDirection: 'row', flexWrap: 'wrap', justifyContent: 'center' },
  key: { borderRadius: radius.full, backgroundColor: colors.surfaceElevated, borderWidth: 1, borderColor: colors.surfaceBorder, justifyContent: 'center', alignItems: 'center' },
  keyPressed: { backgroundColor: colors.surfaceBorder },
  keyDel: { backgroundColor: 'transparent', borderColor: 'transparent' },
  keyDigit: { fontSize: 34, fontWeight: '500' as const, color: colors.text },
});

