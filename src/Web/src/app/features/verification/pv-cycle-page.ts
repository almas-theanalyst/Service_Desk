import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxDateBoxModule,
  DxPopupModule,
  DxProgressBarModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';
import { of } from 'rxjs';

import { VerificationApi } from '../../core/api/api.contracts';
import type { WorkingCondition, VerificationRow } from '../../core/api/models';
import { Capabilities } from '../../core/auth/capabilities';
import { SessionService } from '../../core/auth/session.service';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { ConfirmDialog } from '../../shared/ui/confirm-dialog';
import { PageHeader } from '../../shared/ui/page-header';
import { StatusChip } from '../../shared/ui/status-chip';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'assetNumber', caption: 'Asset #', width: 105, kind: 'mono' },
  { dataField: 'assetName', caption: 'Name', kind: 'strong' },
  { dataField: 'holderName', caption: 'Holder', width: 130 },
  { dataField: 'locationName', caption: 'Location', width: 130 },
];

/** The history strip: what ran, when, and how much it covered. */
const CYCLE_COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'cycleName', caption: 'Cycle', minWidth: 180, kind: 'strong' },
  { dataField: 'startDate', caption: 'Started', width: 120, kind: 'date' },
  { dataField: 'endDate', caption: 'Ended', width: 120, kind: 'date' },
  { dataField: 'verifiedCount', caption: 'Verified', width: 100, alignment: 'right', kind: 'number' },
  { dataField: 'stateLabel', caption: 'State', width: 100, kind: 'status' },
];

const CONDITIONS: readonly WorkingCondition[] = ['Good', 'Repair', 'Scrap', 'Missing'];

/**
 * The desktop fallback for the physical verification cycle.
 *
 * Real capture — the photo and the GPS fix `PhysicalVerifications` actually
 * stores — happens in the Flutter app, on a phone standing next to the asset,
 * because that is the only way either piece of evidence is genuine. This screen
 * exists for the rows a phone has not reached yet: it records the condition
 * call and nothing else. An already-verified row here still reads "GPS + photo"
 * because that evidence came from the app, not from a click on this list.
 *
 * The condition column carries the row's only real decision — call it, or read
 * what was already called — so it rides `ams-entity-grid`'s `[actions]` slot
 * rather than a hand-laid card layout. The other four columns are exactly the
 * identifier/name/holder/location shape every other register in the app uses;
 * forking that into a bespoke card grid just to fit one stateful cell would
 * make this screen read as a different product for a reason that has nothing
 * to do with what the cell does.
 *
 * The four condition buttons only render for `verification.record` — the route
 * itself only requires `verification.view`, so someone who can see the cycle
 * but not act on it would otherwise see four buttons that 403 on click.
 */
@Component({
  selector: 'ams-pv-cycle-page',
  imports: [
    ConfirmDialog,
    DatePipe,
    DxButtonModule,
    DxDateBoxModule,
    DxPopupModule,
    DxProgressBarModule,
    DxTemplateModule,
    DxTextBoxModule,
    EntityGrid,
    PageHeader,
    StatusChip,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pv-cycle-page.html',
  styleUrl: './pv-cycle-page.scss',
})
export class PvCyclePage {
  private readonly verification = inject(VerificationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly session = inject(SessionService);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  protected readonly conditions = CONDITIONS;

  protected readonly canRecord = computed(() => this.session.has(Capabilities.verificationRecord));

  /**
   * Opening and closing a round is a separate permission from recording in one.
   *
   * A technician walking the floor records conditions all day; deciding that a
   * count is finished — which freezes what the completion report says forever —
   * is a different decision by a different person.
   */
  protected readonly canManageCycles = computed(() =>
    this.session.has(Capabilities.verificationCycleManage),
  );

  protected readonly cycleColumns = CYCLE_COLUMNS;

  protected readonly newOpen = signal(false);
  protected readonly closeOpen = signal(false);
  protected readonly busy = signal(false);
  protected readonly newName = signal('');
  protected readonly newStart = signal<Date | null>(null);
  protected readonly newEnd = signal<Date | null>(null);

  private readonly cyclesResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.verification.cycles(),
  });

  protected readonly pastCycles = computed(() =>
    (this.cyclesResource.value() ?? []).map((row) => ({
      ...row,
      stateLabel: row.isActive ? 'Active' : 'Closed',
    })),
  );

  protected readonly canOpenCycle = computed(
    () => this.newName().trim().length > 0 && this.newStart() !== null && this.newEnd() !== null,
  );

  protected readonly closeMessage = computed(() => {
    const active = this.cycle();

    return active === null
      ? ''
      : `${active.cycleName} has ${active.verifiedCount} of ${active.totalCount} assets verified. Closing freezes those numbers — anything unverified stays unverified in the record.`;
  });

  protected openNewCycle(): void {
    this.newName.set('');
    this.newStart.set(new Date());
    this.newEnd.set(null);
    this.newOpen.set(true);
  }

  protected setStart(value: string | number | Date | null): void {
    this.newStart.set(value === null ? null : new Date(value));
  }

  protected setEnd(value: string | number | Date | null): void {
    this.newEnd.set(value === null ? null : new Date(value));
  }

  protected createCycle(): void {
    const start = this.newStart();
    const end = this.newEnd();

    if (!this.canOpenCycle() || start === null || end === null) {
      return;
    }

    this.busy.set(true);

    this.verification
      .createCycle({
        cycleName: this.newName().trim(),
        startDate: start.toISOString().slice(0, 10),
        endDate: end.toISOString().slice(0, 10),
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.newOpen.set(false);
          this.toast.success('Cycle opened. Verifications now count towards it.');
          this.refresh.bump();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.toast.failure(error, 'The cycle could not be opened.');
        },
      });
  }

  protected closeCycle(): void {
    const active = this.cycle();

    if (active === null) {
      return;
    }

    this.verification.closeCycle(active.cycleId).subscribe({
      next: () => {
        this.toast.success('Cycle closed. Its numbers are now final.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The cycle could not be closed.'),
    });
  }

  private readonly cycleResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.verification.currentCycle(),
  });

  protected readonly cycle = computed(() => this.cycleResource.value() ?? null);

  private readonly rowsResource = rxResource({
    params: () => ({ id: this.cycle()?.cycleId ?? null, version: this.refresh.version() }),
    stream: ({ params }) => (params.id === null ? of([]) : this.verification.rows()),
  });

  protected readonly rows = computed<readonly VerificationRow[]>(
    () => this.rowsResource.value() ?? [],
  );

  protected readonly progressLabel = computed(() => {
    const cycle = this.cycle();
    return cycle ? `${cycle.verifiedCount}/${cycle.totalCount} verified` : '—';
  });

  protected readonly progressPercent = computed(() => {
    const cycle = this.cycle();

    if (!cycle || cycle.totalCount === 0) {
      return 0;
    }

    return Math.round((cycle.verifiedCount / cycle.totalCount) * 100);
  });

  protected record(row: VerificationRow, condition: WorkingCondition): void {
    const cycleId = this.cycle()?.cycleId;

    if (cycleId === undefined) {
      return;
    }

    this.verification
      .record({
        assetId: row.assetId,
        cycleId,
        condition,
        // The evidence fields the mobile capture fills. This screen is the
        // desktop fallback and takes none of them, and says so rather than
        // sending a zero GPS fix that would read as a real location.
        scannedQrValue: null,
        gpsLatitude: null,
        gpsLongitude: null,
        photoPath: null,
        serialVerified: false,
        remarks: null,
      })
      .subscribe({
      next: () => {
        this.toast.success(`${row.assetNumber} recorded as ${condition}`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That condition could not be recorded.'),
    });
  }
}
