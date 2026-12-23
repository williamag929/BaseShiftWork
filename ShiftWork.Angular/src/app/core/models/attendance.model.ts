export interface MissingPunch {
  personId: number;
  name: string;
  phoneNumber?: string | null;
  locationId?: number | null;
  locationName?: string | null;
  /** Start of the shift, or its end when the clock-out is missing. */
  since: string;
  /** False: still clocked in without a planned shift, and `since` is the clock-in. */
  planned: boolean;
  hasPhone: boolean;
  remindedAt?: string | null;
}

export interface AttendanceNow {
  notArrived: MissingPunch[];
  notOut: MissingPunch[];
  /** False: the company turned the reminders off, so nobody is being told. */
  remindersOn: boolean;
}
