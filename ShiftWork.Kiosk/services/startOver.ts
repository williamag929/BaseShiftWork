import { Alert } from 'react-native';

interface Queue {
  getSnapshot(): { pendingCount: number };
  discardUnsent(): Promise<void>;
}

/** Starting over forgets the company, so unsent punches can only be lost, and only if the person says so. */
export async function startOver(
  queue: Queue,
  reset: () => Promise<void>,
  t: (key: string, vars?: Record<string, string | number>) => string,
  { always = false, allowed = () => true }: { always?: boolean; allowed?: () => boolean } = {}
): Promise<void> {
  const { pendingCount } = queue.getSnapshot();
  if (pendingCount === 0 && !always) return reset();
  const losing = pendingCount > 0;
  const message = losing ? t('kiosk_app.start_over_lose', { count: pendingCount }) : t('kiosk_app.reset_confirm');
  Alert.alert(t('kiosk_app.start_over_title'), message, [
    { text: t('kiosk_app.cancel'), style: 'cancel' },
    {
      text: t(losing ? 'kiosk_app.start_over_confirm' : 'kiosk_app.reset_device'),
      style: 'destructive',
      onPress: async () => {
        if (!allowed()) return;
        await queue.discardUnsent();
        await reset();
      },
    },
  ]);
}
