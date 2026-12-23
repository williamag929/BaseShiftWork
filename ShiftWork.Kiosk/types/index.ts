// ─── Domain types shared across the kiosk app ────────────────────────────────

export interface KioskEmployee {
  personId: number;
  name: string;
  photoUrl?: string;
  statusShiftWork?: string; // "OnShift" | "OffShift" | etc.
  photoExempt?: boolean;
}

export interface KioskQuestion {
  questionId: number;
  companyId: string;
  questionText: string;
  questionType: 'text' | 'yes_no' | 'multiple_choice';
  options?: string[];
  isRequired: boolean;
  isActive: boolean;
  displayOrder: number;
}

export interface KioskAnswer {
  kioskQuestionId: number;
  answerText: string;
}

export interface KioskLocation {
  locationId: number;
  companyId: string;
  name: string;
  address?: string;
  isActive: boolean;
}

/** Per-site switches fetched from GET /api/kiosk/{companyId}/config. */
export interface KioskConfig {
  requirePin: boolean;
  requirePhoto: boolean;
  questionsOnClockOutOnly: boolean;
  /** The company's key to seal PINs with (RSA, base64). Missing from older servers. */
  pinPublicKey?: string;
  /** Missing from an older server or an older saved copy. */
  hasNfcTag?: boolean;
}

export type ClockEventType = 'ClockIn' | 'ClockOut';

export interface KioskClockRequest {
  personId: number;
  eventType: ClockEventType;
  locationId?: number;
  photoUrl?: string;
  geoLocation?: string;
  kioskDevice: string;
  answers?: KioskAnswer[];
  /** Client-generated GUID; a repeated id returns the original event. */
  eventLogId?: string;
  /** ISO timestamp of the real tap. */
  eventDate?: string;
  /** Only punches saved by earlier builds carry the PIN itself. */
  pin?: string;
  pinProof?: string;
}

export interface KioskClockResponse {
  eventLogId: string;
  eventType: ClockEventType;
  eventDate: string;
  personName: string;
}

// ─── Device enrollment stored in SecureStore ─────────────────────────────────

export interface DeviceEnrollment {
  companyId: string;
  locationId: number;
  locationName: string;
  kioskDeviceId: string;
  /** This tablet's own key, given in exchange for a one-time code. Missing until activated. */
  deviceKey?: string;
}

export interface KioskActivation {
  deviceKey: string;
  companyId: string;
  name: string;
}

// ─── Per-transaction kiosk session (reset after success) ─────────────────────

export interface KioskSession {
  employee: KioskEmployee | null;
  clockType: ClockEventType | null;
  capturedPhotoUri: string | null;
  geoLocation: string | null;
}
