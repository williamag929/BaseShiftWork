import { AppState } from 'react-native';

export const ADMIN_IDLE_MS = 60_000;

/** Closes the admin menu of a tablet left alone: after a minute without a touch, or when the app leaves the screen. */
export function watchAdminIdle(lock: () => void, idleMs = ADMIN_IDLE_MS) {
  let timer = setTimeout(lock, idleMs);
  const appState = AppState.addEventListener('change', (state) => {
    if (state === 'background') lock();
  });
  return {
    touched() {
      clearTimeout(timer);
      timer = setTimeout(lock, idleMs);
    },
    stop() {
      clearTimeout(timer);
      appState.remove();
    },
  };
}
