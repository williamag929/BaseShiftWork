import { create } from 'zustand';
import type { DeviceEnrollment } from '@/types';
import { loadEnrollment, saveEnrollment, clearEnrollment } from '@/utils/storage';

/** What the server said about this tablet's key: switched off, or not activated where that is required. */
export type KeyProblem = 'refused' | 'required';

interface DeviceState extends DeviceEnrollment {
  isEnrolled: boolean;
  /** False until the saved enrollment has been read. */
  isLoaded: boolean;
  keyProblem: KeyProblem | null;
  // Actions
  enroll: (data: DeviceEnrollment) => Promise<void>;
  /** Gives an already installed tablet its key, without touching its company or site. */
  activate: (deviceKey: string) => Promise<void>;
  reportKeyProblem: (problem: KeyProblem) => void;
  resetDevice: () => Promise<void>;
  loadFromStorage: () => Promise<void>;
}

export const useDeviceStore = create<DeviceState>((set, get) => ({
  isEnrolled: false,
  isLoaded: false,
  keyProblem: null,
  companyId: '',
  locationId: 0,
  locationName: '',
  kioskDeviceId: '',
  deviceKey: undefined,

  loadFromStorage: async () => {
    try {
      const saved = await loadEnrollment();
      if (saved) set({ ...saved, isEnrolled: true });
    } finally {
      set({ isLoaded: true });
    }
  },

  enroll: async (data: DeviceEnrollment) => {
    const enrollment = { ...data, deviceKey: data.deviceKey ?? get().deviceKey };
    await saveEnrollment(enrollment);
    set({ ...enrollment, isEnrolled: true });
  },

  activate: async (deviceKey: string) => {
    const { companyId, locationId, locationName, kioskDeviceId } = get();
    await saveEnrollment({ companyId, locationId, locationName, kioskDeviceId, deviceKey });
    set({ deviceKey, keyProblem: null });
  },

  reportKeyProblem: (keyProblem) => set({ keyProblem }),

  resetDevice: async () => {
    await clearEnrollment();
    set({
      isEnrolled: false,
      companyId: '',
      locationId: 0,
      locationName: '',
      kioskDeviceId: '',
      deviceKey: undefined,
      keyProblem: null,
    });
  },
}));
