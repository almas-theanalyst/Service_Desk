import type { BranchRow } from '../operational-hours/operational-hours.models';

export type HolidayType = 'Government' | 'Festival' | 'Regional' | 'Optional';

export interface HolidayRow {
  readonly id: number;
  readonly holidayName: string;
  readonly holidayDate: string;
  readonly holidayYear: number;
  readonly holidayType: HolidayType;
  readonly appliesToAllBranches: boolean;
  readonly isRecurringAnnually: boolean;
  readonly recurrenceMonth: number | null;
  readonly recurrenceDay: number | null;
  readonly remarks: string | null;
  readonly isActive: boolean;
  readonly branchIds: readonly number[];
}

export interface SearchHolidaysResponse { readonly rows: readonly HolidayRow[]; }
export interface SearchBranchesResponse { readonly rows: readonly BranchRow[]; }

export interface SaveHolidayRequest {
  readonly holidayName: string;
  readonly holidayDate: string;
  readonly holidayType: HolidayType;
  readonly appliesToAllBranches: boolean;
  readonly isRecurringAnnually: boolean;
  readonly remarks: string | null;
  readonly branchIds: readonly number[];
}

