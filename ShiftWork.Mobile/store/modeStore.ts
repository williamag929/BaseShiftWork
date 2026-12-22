import AsyncStorage from '@react-native-async-storage/async-storage';
import { create } from 'zustand';

export type Mode = 'assistant' | 'hand';
const KEY = '@work_mode';

/** How this person likes to work. It stays on the phone until they change it. */
export const useModeStore = create<{ mode: Mode; setMode: (mode: Mode) => void }>((set) => ({
  mode: 'assistant',
  setMode: (mode) => {
    set({ mode });
    AsyncStorage.setItem(KEY, mode).catch(() => {});
  },
}));

AsyncStorage.getItem(KEY).then((saved) => {
  if (saved === 'hand') useModeStore.setState({ mode: 'hand' });
}).catch(() => {});
