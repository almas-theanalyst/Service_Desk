export interface BranchRow {
  readonly id: number;
  readonly branchCode: string;
  readonly branchName: string;
  readonly regionId: number | null;
  readonly regionName: string | null;
  readonly timeZoneId: string;
  readonly isHeadOffice: boolean;
  readonly isActive: boolean;
}

export interface SearchBranchesResponse {
  readonly rows: readonly BranchRow[];
}

export type CalendarDayType = 'Standard' | 'Custom' | 'TwentyFourHour';

export interface CalendarDay {
  readonly dayOfWeek: number;
  readonly dayName: string;
  readonly isWorkingDay: boolean;
  readonly dayType: CalendarDayType;
  readonly startTime: string | null;
  readonly endTime: string | null;
  readonly breakStartTime: string | null;
  readonly breakEndTime: string | null;
}

export interface BranchCalendar {
  readonly branchId: number;
  readonly isConfigured: boolean;
  readonly isRoundTheClock: boolean;
  readonly standardStartTime: string;
  readonly standardEndTime: string;
  readonly breakStartTime: string | null;
  readonly breakEndTime: string | null;
  readonly deferFinalMinutes: number;
  readonly deferNewTicketsOnFriday: boolean;
  readonly days: readonly CalendarDay[];
  readonly saturdays: readonly { readonly occurrence: number; readonly isWorking: boolean }[];
}

export interface SetBranchCalendarRequest {
  readonly isRoundTheClock: boolean;
  readonly standardStartTime: string;
  readonly standardEndTime: string;
  readonly breakStartTime: string | null;
  readonly breakEndTime: string | null;
  readonly deferFinalMinutes: number;
  readonly deferNewTicketsOnFriday: boolean;
  readonly days: readonly Omit<CalendarDay, 'dayName'>[];
  readonly workingSaturdays: readonly number[];
}

export interface SetBranchCalendarResponse {
  readonly branchId: number;
  readonly workingDayCount: number;
  readonly workingSaturdayCount: number;
}
