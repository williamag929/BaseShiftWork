export interface CompanySettings {
  settingsId: number;
  companyId: string;

  // ==================== Time & Regional Settings ====================
  defaultTimeZone: string;
  defaultLanguage: string;
  firstDayOfWeek: string;
  dateFormat: string;
  timeFormat: string;
  currencySymbol: string;

  // ==================== Pay & Overtime Settings ====================
  minimumHourlyRate: number;
  regularOvertimePercentage: number;
  nightShiftOvertimePercentage: number;
  holidayOvertimePercentage: number;
  weekendOvertimePercentage: number;
  nightShiftStartTime: string; // HH:mm:ss format
  nightShiftEndTime: string; // HH:mm:ss format
  dailyOvertimeThreshold: number;
  weeklyOvertimeThreshold: number;

  // ==================== PTO/Leave Settings ====================
  defaultPtoAccrualRate: number;
  maximumPtoBalance: number | null;
  ptoRolloverAllowed: boolean;
  maximumPtoRollover: number | null;
  sickLeaveAccrualRate: number;
  sickLeaveMaximumBalance: number | null;
  requireManagerApprovalForPto: boolean;
  minimumNoticeDaysForPto: number;

  // ==================== Scheduling Settings ====================
  autoApproveShifts: boolean;
  allowEmployeeShiftSwaps: boolean;
  requireManagerApprovalForSwaps: boolean;
  maximumConsecutiveWorkDays: number | null;
  minimumHoursBetweenShifts: number | null;
  maximumDailyHours: number | null;
  maximumWeeklyHours: number | null;
  allowOverlappingShifts: boolean;

  // ==================== Clock-In/Out Settings ====================
  gracePeriodLateClockIn: number;
  autoClockOutAfter: number;
  requireGeoLocationForClockIn: boolean;
  geoFenceRadius: number;
  allowEarlyClockIn: number;
  requireBreakClocks: boolean;
  minimumBreakDuration: number;
  autoDeductBreakMinutes: number;
  autoDeductBreakOnceADay?: boolean;
  /** Taken only from a day, or shift, longer than this. 0 = always. */
  autoDeductBreakMinHours?: number;
  /** Sent only when a first day was chosen; otherwise the server takes the next pay period. */
  autoDeductBreakFrom?: string | null;
  /** Read only. */
  breakRule?: BreakRuleDates;
  /** Time off types that go in the payroll file. */
  paidTimeOffTypes?: string[];

  // ==================== Notification Settings ====================
  emailNotificationsEnabled: boolean;
  smsNotificationsEnabled: boolean;
  pushNotificationsEnabled: boolean;
  notifyOnShiftAssignment: boolean;
  notifyOnShiftChanges: boolean;
  notifyOnTimeOffApproval: boolean;
  notifyOnReplacementRequest: boolean;
  /** Minutes after a planned start or end before reminding who didn't clock. 0 = never. */
  clockReminderMinutes?: number;
  reminderHoursBeforeShift: number;

  // ==================== System Settings ====================
  fiscalYearStartMonth: number;
  payrollPeriod: string;
  /** A day on which a two-week period started, as yyyy-MM-dd. */
  payPeriodStart: string | null;
  employeeIdPrefix: string;
  requireTwoFactorAuth: boolean;
  sessionTimeout: number;
  passwordExpirationDays: number;
  minimumPasswordLength: number;

  // ==================== Kiosk Settings ====================
  kioskModeEnabled: boolean;
  /** The password itself is never returned. */
  kioskAdminPasswordSet?: boolean;
  kioskPinLength: number;
  requirePhotoOnClockIn: boolean;
  showEmployeePhotosOnKiosk: boolean;
  kioskTimeout: number;
  allowQuestionResponsesOnClockIn: boolean;
  kioskAdminPassword?: string; // Only used when updating, never returned from GET
}

export interface BreakRule { minutes: number; onceADay: boolean; minHours: number; }
export interface BreakRuleDates { from: string | null; earliest: string; suggested: string; today: BreakRule; }
