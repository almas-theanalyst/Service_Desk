import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { DxButtonModule } from 'devextreme-angular/ui/button';
import { DxLoadIndicatorModule } from 'devextreme-angular/ui/load-indicator';

import { ToastService } from '../../../../core/notifications/toast.service';
import type { BranchRow } from '../operational-hours/operational-hours.models';
import { HolidaysApi } from './holidays.api';
import type { HolidayRow, HolidayType, SaveHolidayRequest } from './holidays.models';

interface HolidayForm {
  name: string; date: string; type: HolidayType; recurring: boolean; remarks: string; branchIds: number[];
}

const TYPES: readonly HolidayType[] = ['Government', 'Festival', 'Regional', 'Optional'];

@Component({
  selector: 'ams-holidays',
  imports: [FormsModule, DxButtonModule, DxLoadIndicatorModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './holidays.page.html',
  styleUrl: './holidays.page.scss',
})
export class HolidaysPage implements OnInit {
  private readonly api = inject(HolidaysApi);
  private readonly toast = inject(ToastService);

  protected readonly years = [new Date().getFullYear() - 1, new Date().getFullYear(), new Date().getFullYear() + 1, new Date().getFullYear() + 2];
  protected readonly types = TYPES;
  protected readonly year = signal(new Date().getFullYear());
  protected readonly branchId = signal<number | null>(null);
  protected readonly searchText = signal('');
  protected readonly locationSearch = signal('');
  protected readonly branches = signal<readonly BranchRow[]>([]);
  protected readonly holidays = signal<readonly HolidayRow[]>([]);
  protected readonly selectedIds = signal<readonly number[]>([]);
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly modalOpen = signal(false);
  protected readonly editing = signal<HolidayRow | null>(null);
  protected readonly form = signal<HolidayForm>(this.emptyForm());

  protected readonly visibleHolidays = computed(() => {
    const term = this.searchText().trim().toLowerCase();
    return term ? this.holidays().filter((row) => `${row.holidayName} ${row.holidayType} ${row.remarks ?? ''}`.toLowerCase().includes(term)) : this.holidays();
  });
  protected readonly filteredBranches = computed(() => {
    const term = this.locationSearch().trim().toLowerCase();
    return term ? this.branches().filter((branch) => `${branch.branchCode} ${branch.branchName}`.toLowerCase().includes(term)) : this.branches();
  });
  protected readonly isRegional = computed(() => this.form().type === 'Regional');
  protected readonly allVisibleSelected = computed(() => this.visibleHolidays().length > 0 && this.visibleHolidays().every((row) => this.selectedIds().includes(row.id)));

  async ngOnInit(): Promise<void> {
    try {
      const branches = await firstValueFrom(this.api.branches());
      this.branches.set(branches.rows);
      await this.load();
    } catch {
      this.toast.error('Holiday calendar information could not be loaded.');
      this.loading.set(false);
    }
  }

  protected async changeYear(value: string): Promise<void> { this.year.set(Number(value)); await this.load(); }
  protected async changeBranch(value: string): Promise<void> { this.branchId.set(value ? Number(value) : null); await this.load(); }
  protected setSearch(value: string): void { this.searchText.set(value); }
  protected setLocationSearch(value: string): void { this.locationSearch.set(value); }

  protected openAdd(): void { this.editing.set(null); this.form.set(this.emptyForm()); this.locationSearch.set(''); this.modalOpen.set(true); }
  protected openEdit(row: HolidayRow): void {
    this.editing.set(row);
    this.form.set({ name: row.holidayName, date: row.holidayDate, type: row.holidayType, recurring: row.isRecurringAnnually, remarks: row.remarks ?? '', branchIds: [...row.branchIds] });
    this.locationSearch.set(''); this.modalOpen.set(true);
  }
  protected closeModal(): void { if (!this.saving()) this.modalOpen.set(false); }
  protected patchForm(patch: Partial<HolidayForm>): void { this.form.update((value) => ({ ...value, ...patch })); }
  protected changeType(type: HolidayType): void { this.patchForm({ type, branchIds: type === 'Regional' ? this.form().branchIds : [] }); }
  protected isLocationSelected(id: number): boolean { return this.form().branchIds.includes(id); }
  protected toggleLocation(id: number, selected: boolean): void {
    const ids = new Set(this.form().branchIds); selected ? ids.add(id) : ids.delete(id); this.patchForm({ branchIds: [...ids].sort((a, b) => a - b) });
  }
  protected selectAllLocations(): void { this.patchForm({ branchIds: this.branches().map((branch) => branch.id) }); }
  protected clearLocations(): void { this.patchForm({ branchIds: [] }); }
  protected branchName(id: number): string { return this.branches().find((branch) => branch.id === id)?.branchName ?? `Branch ${id}`; }
  protected holidayTypeLabel(type: HolidayType): string { return `${type} Holiday`; }
  protected dateParts(date: string): { day: string; month: string; detail: string } {
    const value = new Date(`${date}T00:00:00`);
    return { day: String(value.getDate()).padStart(2, '0'), month: value.toLocaleDateString('en-IN', { month: 'short' }), detail: value.toLocaleDateString('en-IN', { year: 'numeric', weekday: 'short' }) };
  }
  protected toggleRow(id: number, selected: boolean): void { const ids = new Set(this.selectedIds()); selected ? ids.add(id) : ids.delete(id); this.selectedIds.set([...ids]); }
  protected toggleAll(selected: boolean): void { this.selectedIds.set(selected ? this.visibleHolidays().map((row) => row.id) : []); }

  protected async save(): Promise<void> {
    const form = this.form();
    if (!form.name.trim() || !form.date) { this.toast.warning('Holiday name and date are required.'); return; }
    if (form.type === 'Regional' && form.branchIds.length === 0) { this.toast.warning('Select at least one location for a Regional Holiday.'); return; }
    const request = this.request(form); this.saving.set(true);
    try {
      const editing = this.editing();
      if (editing) {
        if (editing.appliesToAllBranches && !request.appliesToAllBranches) {
          await firstValueFrom(this.api.setBranches(editing.id, request.branchIds));
        }
        await firstValueFrom(this.api.update(editing, request));
        if (!editing.appliesToAllBranches || request.appliesToAllBranches) {
          await firstValueFrom(this.api.setBranches(editing.id, request.branchIds));
        }
      } else await firstValueFrom(this.api.create(request));
      this.modalOpen.set(false); this.toast.success(editing ? 'Holiday updated.' : 'Holiday added to the calendar.'); await this.load();
    } catch { this.toast.error('Holiday could not be saved. Review the details and retry.'); }
    finally { this.saving.set(false); }
  }

  protected async retireSelected(): Promise<void> {
    const rows = this.holidays().filter((row) => this.selectedIds().includes(row.id));
    if (rows.length === 0 || !confirm(`Remove ${rows.length} selected holiday${rows.length === 1 ? '' : 's'} from the active calendar?`)) return;
    this.saving.set(true);
    try {
      for (const row of rows) await firstValueFrom(this.api.update(row, this.request({ name: row.holidayName, date: row.holidayDate, type: row.holidayType, recurring: row.isRecurringAnnually, remarks: row.remarks ?? '', branchIds: [...row.branchIds] }), false));
      this.selectedIds.set([]); this.toast.success('Selected holidays removed from the active calendar.'); await this.load();
    } catch { this.toast.error('One or more holidays could not be removed.'); }
    finally { this.saving.set(false); }
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    try { const response = await firstValueFrom(this.api.search(this.year(), this.branchId())); this.holidays.set(response.rows); this.selectedIds.set([]); }
    catch { this.toast.error('Holiday calendar could not be loaded.'); }
    finally { this.loading.set(false); }
  }
  private request(form: HolidayForm): SaveHolidayRequest { const all = form.type !== 'Regional'; return { holidayName: form.name.trim(), holidayDate: form.date, holidayType: form.type, appliesToAllBranches: all, isRecurringAnnually: form.recurring, remarks: form.remarks.trim() || null, branchIds: all ? [] : form.branchIds }; }
  private emptyForm(): HolidayForm { return { name: '', date: `${this.year()}-01-01`, type: 'Government', recurring: false, remarks: '', branchIds: [] }; }
}
