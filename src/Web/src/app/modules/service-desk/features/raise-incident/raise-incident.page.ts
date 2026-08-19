import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';

import { AuthStore } from '../../../../core/auth/auth.store';
import { ToastService } from '../../../../core/notifications/toast.service';
import { IncidentApi } from '../../data/incident.api';
import type {
  AssetRow,
  BranchRow,
  EmployeeRow,
  RaiseIncidentRequest,
} from '../../data/incident.models';

type Priority = 'Low' | 'Medium' | 'High';

@Component({
  selector: 'ams-raise-incident',
  imports: [ReactiveFormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './raise-incident.page.html',
  styleUrl: './raise-incident.page.scss',
})
export class RaiseIncidentPage {
  private readonly api = inject(IncidentApi);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastService);

  protected readonly requester = this.auth.displayName;
  protected readonly organization = 'Fujitec India Pvt Ltd';
  protected readonly priorities: readonly Priority[] = ['Low', 'Medium', 'High'];
  protected readonly employees = signal<readonly EmployeeRow[]>([]);
  protected readonly assets = signal<readonly AssetRow[]>([]);
  protected readonly branch = signal<BranchRow | null>(null);
  protected readonly loading = signal(true);
  protected readonly loadingAssets = signal(false);
  protected readonly submitting = signal(false);
  protected readonly files = signal<readonly File[]>([]);
  protected readonly submittedTicket = signal<string | null>(null);
  protected readonly siteName = computed(() => {
    const branchName = this.branch()?.branchName;
    return branchName?.replace(/^Fujitec\s+/i, '').trim() || 'Branch unavailable';
  });

  protected readonly form = new FormGroup({
    employeeId: new FormControl<number | null>(null, {
      validators: [Validators.required],
    }),
    assetId: new FormControl<number | null>(null),
    manualAsset: new FormControl('', {
      nonNullable: true,
      validators: [Validators.maxLength(200)],
    }),
    mobileNumber: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^[0-9+()\-\s]{7,20}$/)],
    }),
    category: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
    subCategory: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(100)],
    }),
    priority: new FormControl<Priority>('Low', { nonNullable: true }),
    subject: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(300)],
    }),
    description: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(3600)],
    }),
  });

  constructor() {
    void this.loadContext();
  }

  protected async employeeChanged(): Promise<void> {
    const employeeId = this.form.controls.employeeId.value;
    this.form.controls.assetId.setValue(null);
    this.assets.set([]);

    const employee = this.employees().find((item) => item.id === employeeId);
    this.form.controls.mobileNumber.setValue(employee?.phone ?? '');

    const branchId = this.branch()?.id;
    if (employeeId === null || branchId === undefined) {
      return;
    }

    this.loadingAssets.set(true);
    try {
      const response = await firstValueFrom(this.api.assets(branchId, employeeId));
      this.assets.set(response.rows);
    } catch (error) {
      this.toast.error(this.errorMessage(error, 'Unable to load the employee assets.'));
    } finally {
      this.loadingAssets.set(false);
    }
  }

  protected filesChanged(event: Event): void {
    const input = event.target as HTMLInputElement;
    const selected = Array.from(input.files ?? []);
    const allowedExtensions = /\.(png|jpe?g|pdf|docx?|xlsx?|txt)$/i;
    const valid = selected.filter(
      (file) => file.size <= 10 * 1024 * 1024 && allowedExtensions.test(file.name),
    );

    if (selected.length > 5) {
      this.toast.warning('You can attach a maximum of 5 files.');
    } else if (valid.length !== selected.length) {
      this.toast.warning('Use PNG, JPG, PDF, Word, Excel, or text files up to 10 MB each.');
    }

    this.files.set(valid.slice(0, 5));
    input.value = '';
  }

  protected removeFile(index: number): void {
    this.files.update((items) => items.filter((_, itemIndex) => itemIndex !== index));
  }

  protected fileSize(size: number): string {
    return size < 1024 * 1024
      ? `${Math.max(1, Math.round(size / 1024))} KB`
      : `${(size / (1024 * 1024)).toFixed(1)} MB`;
  }

  protected reset(): void {
    this.form.reset({
      employeeId: null,
      assetId: null,
      manualAsset: '',
      mobileNumber: '',
      category: '',
      subCategory: '',
      priority: 'Low',
      subject: '',
      description: '',
    });
    this.assets.set([]);
    this.files.set([]);
    this.submittedTicket.set(null);
  }

  protected cancel(): void {
    void this.router.navigate(['/service-desk/report-a-service']);
  }

  protected async submit(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid) {
      this.toast.warning('Complete the required fields before adding the request.');
      return;
    }

    const branchId = this.branch()?.id;
    const employeeId = this.form.controls.employeeId.value;
    if (branchId === undefined || employeeId === null) {
      this.toast.error('This login is not linked to an assigned branch.');
      return;
    }

    // Some operational Branch Admin accounts are deliberately not personal
    // employee logins. In that case the selected employee is the requester of
    // record, while CreatedBy on the API still audits the Branch Admin account.
    const requestedByEmployeeId = this.auth.employeeId() ?? employeeId;

    const value = this.form.getRawValue();
    const attachmentNames = this.files()
      .map((file) => file.name)
      .join(', ');
    const contextualDescription = [
      `Category: ${value.category}`,
      `Subcategory: ${value.subCategory}`,
      `Mobile number: ${value.mobileNumber}`,
      attachmentNames ? `Selected attachments: ${attachmentNames}` : null,
      '',
      value.description,
    ]
      .filter((line): line is string => line !== null)
      .join('\n')
      .slice(0, 4000);

    const request: RaiseIncidentRequest = {
      requestKind: 'AssetIssue',
      subject: value.subject,
      description: contextualDescription,
      priority: value.priority,
      requestCategoryId: null,
      requestSubCategoryId: null,
      serviceTemplateId: null,
      assetId: value.assetId,
      manualAssetText: value.manualAsset.trim() || null,
      requestedByEmployeeId,
      onBehalfOfEmployeeId: employeeId,
      branchId,
      newService: null,
    };

    if (request.assetId === null && request.manualAssetText === null) {
      this.toast.warning('Select an asset or enter the asset manually.');
      return;
    }

    this.submitting.set(true);
    try {
      const response = await firstValueFrom(this.api.raise(request));
      this.submittedTicket.set(response.requestNumber);
      this.toast.success(`${response.requestNumber} was raised successfully.`);
    } catch (error) {
      this.toast.error(this.errorMessage(error, 'The incident could not be raised.'));
    } finally {
      this.submitting.set(false);
    }
  }

  protected invalid(controlName: keyof RaiseIncidentPage['form']['controls']): boolean {
    const control = this.form.controls[controlName];
    return control.invalid && (control.dirty || control.touched);
  }

  private async loadContext(): Promise<void> {
    const branchId = this.auth.branchIds()[0];
    if (branchId === undefined) {
      this.loading.set(false);
      this.toast.error('No branch is assigned to this login.');
      return;
    }

    const [branchesResult, employeesResult] = await Promise.allSettled([
      firstValueFrom(this.api.branches()),
      firstValueFrom(this.api.employees(branchId)),
    ]);

    if (branchesResult.status === 'fulfilled') {
      this.branch.set(branchesResult.value.rows.find((item) => item.id === branchId) ?? null);
    } else {
      this.toast.error(this.errorMessage(branchesResult.reason, 'Unable to load the branch name.'));
    }

    if (employeesResult.status === 'fulfilled') {
      this.employees.set(employeesResult.value.rows);
      if (employeesResult.value.rows.length === 0) {
        this.toast.warning('No active employees are assigned to this branch.');
      }
    } else {
      this.toast.error(
        this.errorMessage(employeesResult.reason, 'Unable to load employees for this branch.'),
      );
    }

    this.loading.set(false);
  }

  private errorMessage(error: unknown, fallback: string): string {
    if (error instanceof HttpErrorResponse) {
      const detail = error.error as { detail?: unknown; title?: unknown } | null;
      if (typeof detail?.detail === 'string') {
        return detail.detail;
      }
      if (typeof detail?.title === 'string') {
        return detail.title;
      }
    }
    return fallback;
  }
}
