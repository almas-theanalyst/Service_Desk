import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { DxButtonModule } from 'devextreme-angular/ui/button';
import { DxTextBoxModule } from 'devextreme-angular/ui/text-box';

interface ServiceOption {
  readonly id: 'incident' | 'new-service';
  readonly title: string;
  readonly description: string;
  readonly action: string;
  readonly icon: string;
  readonly type: 'danger' | 'success';
  readonly response: string;
  readonly examples: readonly string[];
}

@Component({
  selector: 'ams-report-a-service',
  imports: [DxButtonModule, DxTextBoxModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './report-a-service.page.html',
  styleUrl: './report-a-service.page.scss',
})
export class ReportAServicePage {
  private readonly router = inject(Router);
  protected readonly search = signal('');
  protected readonly selectedId = signal<ServiceOption['id'] | null>(null);

  private readonly options: readonly ServiceOption[] = [
    {
      id: 'incident',
      title: 'Raise Incident',
      description: 'Report an asset or IT-related issue.',
      action: 'Report a Service',
      icon: 'warning',
      type: 'danger',
      response: 'Priority-based support',
      examples: ['Device issue', 'Software error', 'Access problem'],
    },
    {
      id: 'new-service',
      title: 'New Service',
      description: 'Request a new IT service, access, or equipment.',
      action: 'I Need a New Service',
      icon: 'plus',
      type: 'success',
      response: 'Guided service request',
      examples: ['New equipment', 'Application access', 'IT service'],
    },
  ];

  protected readonly visibleOptions = computed(() => {
    const term = this.search().trim().toLowerCase();
    return term.length === 0
      ? this.options
      : this.options.filter((option) =>
          `${option.title} ${option.description}`.toLowerCase().includes(term),
        );
  });

  protected readonly selectedOption = computed(
    () => this.options.find((option) => option.id === this.selectedId()) ?? null,
  );

  protected selectOption(option: ServiceOption): void {
    this.selectedId.set(option.id);
    if (option.id === 'incident') {
      void this.router.navigate(['/service-desk/report-a-service/incident']);
    }
  }
}
