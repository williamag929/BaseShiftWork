import * as BackgroundTask from 'expo-background-task';
import * as Network from 'expo-network';
import * as TaskManager from 'expo-task-manager';
import { AppState, Platform } from 'react-native';
import { outbox } from './punch-outbox';
import { unlockForBackground } from './session';
import { logger } from '@/utils/logger';

const TASK = 'send-kept-punches';
const EVERY_MS = 15_000;

const send = () => outbox.drain().catch((error) => logger.warn('[Punches] not sent yet:', error?.message));

// Defined when the app's code loads: the system can start it with no screen at all.
if (Platform.OS !== 'web') {
  TaskManager.defineTask(TASK, async () => {
    await send();
    return BackgroundTask.BackgroundTaskResult.Success;
  });
}

/**
 * Sends what waits: at start, when the app comes to the front, when the signal returns, every few seconds while open,
 * and from time to time while it is closed (the system decides when). Returns a stop function.
 */
export function startPunchSender(): () => void {
  void unlockForBackground();
  void send();
  const every = setInterval(send, EVERY_MS);
  const front = AppState.addEventListener('change', (state) => { if (state === 'active') void send(); });
  const signal = Network.addNetworkStateListener(({ isConnected }) => {
    if (isConnected) void outbox.retryNow().catch(() => {});
  });
  if (Platform.OS !== 'web') {
    // Minutes; the system keeps it after a restart of the phone on Android.
    BackgroundTask.registerTaskAsync(TASK, { minimumInterval: 15 })
      .catch((error) => logger.warn('[Punches] no background sending:', error?.message));
  }
  return () => {
    clearInterval(every);
    front.remove();
    signal.remove();
  };
}
