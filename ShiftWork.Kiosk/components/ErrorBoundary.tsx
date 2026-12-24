import React from 'react';
import { View, Text, Pressable, StyleSheet } from 'react-native';
import { colors, spacing, typography } from '@/styles/tokens';
import en from '@/i18n/translations/en';
import es from '@/i18n/translations/es';
import { reportError } from '@/services/error-reporter';

interface Props {
  children: React.ReactNode;
  fallback?: React.ReactNode;
}

interface State {
  hasError: boolean;
  error: Error | null;
}

export class ErrorBoundary extends React.Component<Props, State> {
  state: State = { hasError: false, error: null };

  static getDerivedStateFromError(error: Error): State {
    return { hasError: true, error };
  }

  componentDidCatch(error: Error) {
    void reportError(error, true);
  }

  render() {
    if (!this.state.hasError) return this.props.children;
    if (this.props.fallback) return this.props.fallback;

    return (
      <View style={styles.container}>
        <Text style={styles.title}>{en.kiosk_app.crash_title}</Text>
        <Text style={styles.title}>{es.kiosk_app.crash_title}</Text>
        <Text style={styles.message}>{this.state.error?.message}</Text>
        <Pressable
          style={styles.button}
          onPress={() => this.setState({ hasError: false, error: null })}
          accessible
          accessibilityRole="button"
          accessibilityLabel={`${en.kiosk_app.retry} / ${es.kiosk_app.retry}`}
        >
          <Text style={styles.buttonText}>
            {en.kiosk_app.retry} / {es.kiosk_app.retry}
          </Text>
        </Pressable>
      </View>
    );
  }
}

const styles = StyleSheet.create({
  container: {
    flex: 1,
    backgroundColor: colors.background,
    justifyContent: 'center',
    alignItems: 'center',
    padding: spacing.xxl,
    gap: spacing.lg,
  },
  title: {
    ...typography.h2,
    color: colors.text,
    textAlign: 'center',
  },
  message: {
    ...typography.body,
    color: colors.textSecondary,
    textAlign: 'center',
  },
  button: {
    backgroundColor: colors.primary,
    paddingHorizontal: spacing.xl,
    paddingVertical: spacing.md,
    borderRadius: 12,
    marginTop: spacing.md,
  },
  buttonText: {
    ...typography.title,
    color: colors.textOnPrimary,
  },
});
