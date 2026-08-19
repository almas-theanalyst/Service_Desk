import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  OnInit,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { DxButtonModule } from 'devextreme-angular/ui/button';
import { DxLoadIndicatorModule } from 'devextreme-angular/ui/load-indicator';

import { AuthStore } from '../../../../core/auth/auth.store';
import { ToastService } from '../../../../core/notifications/toast.service';
import { OperationalHoursApi } from './operational-hours.api';
import type {
  BranchCalendar,
  BranchRow,
  CalendarDay,
  CalendarDayType,
  SetBranchCalendarRequest,
} from './operational-hours.models';
import { TimeClockPickerComponent } from './time-clock-picker.component';

interface EditableDay {
  readonly dayOfWeek: number;
  readonly dayName: string;
  isWorkingDay: boolean;
  dayType: CalendarDayType;
  startTime: string;
  endTime: string;
  breakStartTime: string;
  breakEndTime: string;
}

const DAY_SHORT_NAMES = ['SUN', 'MON', 'TUE', 'WED', 'THU', 'FRI', 'SAT'];

@Component({
  selector: 'ams-operational-hours',
  imports: [FormsModule, DxButtonModule, DxLoadIndicatorModule, TimeClockPickerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './operational-hours.page.html',
  styleUrl: './operational-hours.page.scss',
})
export class OperationalHoursPage implements OnInit {
  private readonly api = inject(OperationalHoursApi);
  private readonly auth = inject(AuthStore);
  private readonly toast = inject(ToastService);
  private readonly workingSaturdaysSection = viewChild<ElementRef<HTMLElement>>('workingSaturdaysSection');

  protected readonly branches = signal<readonly BranchRow[]>([]);
  protected readonly selectedBranchId = signal<number | null>(null);
  protected readonly configured = signal(false);
  protected readonly loadingBranches = signal(true);
  protected readonly loadingCalendar = signal(false);
  protected readonly saving = signal(false);
  protected readonly dirty = signal(false);

  protected readonly isRoundTheClock = signal(false);
  protected readonly standardStart = signal('08:00');
  protected readonly standardEnd = signal('17:30');
  protected readonly breakStart = signal('13:00');
  protected readonly breakEnd = signal('13:30');
  protected readonly days = signal<EditableDay[]>([]);
  protected readonly workingSaturdays = signal<readonly number[]>([]);

  protected readonly selectedBranch = computed(
    () => this.branches().find((branch) => branch.id === this.selectedBranchId()) ?? null,
  );
  protected readonly workingDayCount = computed(
    () => this.days().filter((day) => day.isWorkingDay).length,
  );
  protected readonly standardNetMinutes = computed(() =>
    this.netMinutes(
      this.standardStart(),
      this.standardEnd(),
      this.breakStart(),
      this.breakEnd(),
    ),
  );
  protected readonly saturdayEnabled = computed(
    () => this.days().find((day) => day.dayOfWeek === 6)?.isWorkingDay ?? false,
  );
  protected readonly dayShortNames = DAY_SHORT_NAMES;
  protected readonly supportName = computed(() => this.auth.displayName());

  async ngOnInit(): Promise<void> {
    try {
      const response = await firstValueFrom(this.api.branches());
      this.branches.set(response.rows);
    } catch {
      this.toast.error('Branch locations could not be loaded.');
    } finally {
      this.loadingBranches.set(false);
    }
  }

  protected async selectBranch(rawValue: string): Promise<void> {
    const branchId = Number(rawValue);
    if (!Number.isInteger(branchId) || branchId <= 0) {
      this.selectedBranchId.set(null);
      return;
    }

    this.selectedBranchId.set(branchId);
    this.loadingCalendar.set(true);
    try {
      const calendar = await firstValueFrom(this.api.calendar(branchId));
      this.loadCalendar(calendar);
      this.dirty.set(false);
    } catch {
      this.toast.error('Operational hours could not be loaded for this branch.');
    } finally {
      this.loadingCalendar.set(false);
    }
  }

  protected setStandard(field: 'start' | 'end' | 'breakStart' | 'breakEnd', value: string): void {
    const target = {
      start: this.standardStart,
      end: this.standardEnd,
      breakStart: this.breakStart,
      breakEnd: this.breakEnd,
    }[field];
    target.set(value);
    this.markDirty();
  }

  protected setRoundTheClock(value: boolean): void {
    this.isRoundTheClock.set(value);
    this.markDirty();
  }

  protected toggleDay(index: number, enabled: boolean): void {
    const isSaturday = this.days()[index]?.dayOfWeek === 6;
    this.days.update((days) =>
      days.map((day, current) => (current === index ? { ...day, isWorkingDay: enabled } : day)),
    );
    this.markDirty();

    if (isSaturday && enabled) {
      requestAnimationFrame(() =>
        this.workingSaturdaysSection()?.nativeElement.scrollIntoView({
          behavior: 'smooth',
          block: 'center',
        }),
      );
    }
  }

  protected changeDayType(index: number, type: string): void {
    this.days.update((days) =>
      days.map((day, current) =>
        current === index ? { ...day, dayType: type as CalendarDayType } : day,
      ),
    );
    this.markDirty();
  }

  protected changeDayTime(
    index: number,
    field: 'startTime' | 'endTime' | 'breakStartTime' | 'breakEndTime',
    value: string,
  ): void {
    this.days.update((days) =>
      days.map((day, current) => (current === index ? { ...day, [field]: value } : day)),
    );
    this.markDirty();
  }

  protected applyStandardHours(): void {
    this.days.update((days) =>
      days.map((day) =>
        day.isWorkingDay
          ? {
              ...day,
              dayType: 'Standard',
              startTime: this.standardStart(),
              endTime: this.standardEnd(),
              breakStartTime: this.breakStart(),
              breakEndTime: this.breakEnd(),
            }
          : day,
      ),
    );
    this.markDirty();
    this.toast.info('Standard hours applied to all selected working days.');
  }

  protected toggleSaturday(occurrence: number, selected: boolean): void {
    const next = new Set(this.workingSaturdays());
    selected ? next.add(occurrence) : next.delete(occurrence);
    this.workingSaturdays.set([...next].sort());
    this.markDirty();
  }

  protected isSaturdaySelected(occurrence: number): boolean {
    return this.workingSaturdays().includes(occurrence);
  }

  protected displayNetHours(day: EditableDay): string {
    if (!day.isWorkingDay) {
      return '—';
    }
    if (this.isRoundTheClock() || day.dayType === 'TwentyFourHour') {
      return '24 hrs';
    }
    const minutes =
      day.dayType === 'Custom'
        ? this.netMinutes(day.startTime, day.endTime, day.breakStartTime, day.breakEndTime)
        : this.standardNetMinutes();
    return this.formatMinutes(minutes);
  }

  protected formatMinutes(minutes: number): string {
    if (minutes <= 0) {
      return 'Invalid';
    }
    const hours = Math.floor(minutes / 60);
    const remainder = minutes % 60;
    return remainder === 0 ? `${hours} hrs` : `${hours}h ${remainder}m`;
  }

  protected async save(): Promise<void> {
    const branchId = this.selectedBranchId();
    if (branchId === null || !this.validate()) {
      return;
    }

    this.saving.set(true);
    try {
      await firstValueFrom(this.api.save(branchId, this.toRequest()));
      this.configured.set(true);
      this.dirty.set(false);
      this.toast.success(`${this.selectedBranch()?.branchName ?? 'Branch'} operational hours saved.`);
    } catch {
      this.toast.error('Operational hours could not be saved. Check the entered times and retry.');
    } finally {
      this.saving.set(false);
    }
  }

  private loadCalendar(calendar: BranchCalendar): void {
    this.configured.set(calendar.isConfigured);
    this.isRoundTheClock.set(calendar.isRoundTheClock);
    this.standardStart.set(this.time(calendar.standardStartTime));
    this.standardEnd.set(this.time(calendar.standardEndTime));
    this.breakStart.set(this.time(calendar.breakStartTime ?? ''));
    this.breakEnd.set(this.time(calendar.breakEndTime ?? ''));
    this.days.set(
      [...calendar.days]
        .sort((left, right) => this.dayOrder(left.dayOfWeek) - this.dayOrder(right.dayOfWeek))
        .map((day) => this.editableDay(day)),
    );
    this.workingSaturdays.set(
      calendar.saturdays.filter((item) => item.isWorking).map((item) => item.occurrence),
    );
  }

  private editableDay(day: CalendarDay): EditableDay {
    return {
      dayOfWeek: day.dayOfWeek,
      dayName: day.dayName,
      isWorkingDay: day.isWorkingDay,
      dayType: day.dayType,
      startTime: this.time(day.startTime ?? this.standardStart()),
      endTime: this.time(day.endTime ?? this.standardEnd()),
      breakStartTime: this.time(day.breakStartTime ?? this.breakStart()),
      breakEndTime: this.time(day.breakEndTime ?? this.breakEnd()),
    };
  }

  private dayOrder(dayOfWeek: number): number {
    return dayOfWeek === 0 ? 7 : dayOfWeek;
  }

  private toRequest(): SetBranchCalendarRequest {
    return {
      isRoundTheClock: this.isRoundTheClock(),
      standardStartTime: this.standardStart(),
      standardEndTime: this.standardEnd(),
      breakStartTime: this.breakStart() || null,
      breakEndTime: this.breakEnd() || null,
      deferFinalMinutes: 0,
      deferNewTicketsOnFriday: false,
      days: this.days().map((day) => ({
        dayOfWeek: day.dayOfWeek,
        isWorkingDay: day.isWorkingDay,
        dayType: day.dayType,
        startTime: day.dayType === 'Custom' ? day.startTime : null,
        endTime: day.dayType === 'Custom' ? day.endTime : null,
        breakStartTime:
          day.dayType === 'Custom' && day.breakStartTime ? day.breakStartTime : null,
        breakEndTime: day.dayType === 'Custom' && day.breakEndTime ? day.breakEndTime : null,
      })),
      workingSaturdays: this.saturdayEnabled() ? this.workingSaturdays() : [],
    };
  }

  private validate(): boolean {
    if (!this.isRoundTheClock() && this.standardNetMinutes() <= 0) {
      this.toast.warning('End time must be after start time and the break must be valid.');
      return false;
    }
    const invalidCustom = this.days().some(
      (day) =>
        day.isWorkingDay &&
        day.dayType === 'Custom' &&
        this.netMinutes(day.startTime, day.endTime, day.breakStartTime, day.breakEndTime) <= 0,
    );
    if (invalidCustom) {
      this.toast.warning('One or more custom working-day schedules are invalid.');
      return false;
    }
    if (this.saturdayEnabled() && this.workingSaturdays().length === 0) {
      this.toast.warning('Select at least one working Saturday, or switch Saturday off.');
      return false;
    }
    return true;
  }

  private netMinutes(start: string, end: string, breakStart: string, breakEnd: string): number {
    const startMinutes = this.minutes(start);
    const endMinutes = this.minutes(end);
    if (startMinutes === null || endMinutes === null || endMinutes <= startMinutes) {
      return 0;
    }
    if (!breakStart && !breakEnd) {
      return endMinutes - startMinutes;
    }
    const breakStartMinutes = this.minutes(breakStart);
    const breakEndMinutes = this.minutes(breakEnd);
    if (
      breakStartMinutes === null ||
      breakEndMinutes === null ||
      breakStartMinutes < startMinutes ||
      breakEndMinutes > endMinutes ||
      breakEndMinutes <= breakStartMinutes
    ) {
      return 0;
    }
    return endMinutes - startMinutes - (breakEndMinutes - breakStartMinutes);
  }

  private minutes(value: string): number | null {
    const match = /^(\d{2}):(\d{2})/.exec(value);
    if (match === null) {
      return null;
    }
    return Number(match[1]) * 60 + Number(match[2]);
  }

  private time(value: string): string {
    return value.slice(0, 5);
  }

  private markDirty(): void {
    this.dirty.set(true);
  }
}
