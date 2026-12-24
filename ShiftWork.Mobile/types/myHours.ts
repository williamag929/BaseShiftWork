export type MyDayStatus = 'approved' | 'waiting' | 'working' | 'fix' | 'not_paid';

export interface MyDay {
  /** yyyy-MM-dd */
  day: string;
  status: MyDayStatus;
  worked: number;
  regular: number;
  overtime: number;
  breakMinutes: number;
  breakAutoDeducted: boolean;
  issue: 'missing-clock-out' | 'missing-clock-in' | 'auto-clock-out' | null;
}

/** Hours after breaks. worked = approved + waiting = regular + overtime; days not paid are in none of them. */
export interface MyPeriod {
  start: string;
  end: string;
  worked: number;
  approved: number;
  waiting: number;
  regular: number;
  overtime: number;
  days: MyDay[];
}

export interface MyHours {
  employeeNumber: string | null;
  week: MyPeriod;
  current: MyPeriod;
  previous: MyPeriod;
}
