import { Alert } from 'react-native';

interface Queue {
  getSnapshot(): { pendingCount: number };
  discardUnsent(): Promise<void>;
}

/** Starting over forgets the company, so unsent punches can only be lost, and only if the person says so. */
export async function startOver(
  queue: Queue,
  reset: () => Promise<void>,
  t: (key: string, vars?: Record<string, string | number>) => string
): Promise<void> {
  const { pendingCount } = queue.getSnapshot();
  if (pendingCount === 0) return reset();
  Alert.alert(t('kiosk_app.start_over_title'), t('kiosk_app.start_over_lose', { count: pendingCount }), [
    { text: t('kiosk_app.cancel'), style: 'cancel' },
    {
      text: t('kiosk_app.start_over_confirm'),
      style: 'destructive',
      onPress: async () => {
        await queue.discardUnsent();
        await reset();
      },
    },
  ]);
}
