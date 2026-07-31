import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxPopupModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { IdentityAdminApi } from '../../core/api/api.contracts';
import type { CapabilityDetail, RoleDetail } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';

/** Capabilities grouped by the module they belong to, for a readable matrix. */
interface CapabilityGroup {
  readonly module: string;
  readonly capabilities: readonly CapabilityDetail[];
}

/**
 * What each role can do.
 *
 * A matrix rather than a per-role form: the question people actually arrive
 * with is "who can scrap an asset", which reads down a column, and a form per
 * role can only answer it by opening every role in turn.
 *
 * Grouped by module because the flat list is thirty rows of near-identical
 * strings, and `asset.scrap` sitting between `app-access.manage` and
 * `contract.manage` is alphabetical rather than meaningful.
 *
 * System roles are editable. They are seeded rather than sacred — an
 * organisation that never wants its technicians scrapping assets should be able
 * to say so — but the fact is shown, because unpicking a capability from
 * SuperAdmin is a different kind of decision from unpicking one from a role
 * somebody made last week.
 */
@Component({
  selector: 'ams-role-admin-page',
  imports: [
    DxButtonModule,
    DxCheckBoxModule,
    DxPopupModule,
    DxTemplateModule,
    DxTextBoxModule,
    EmptyState,
    PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './role-admin-page.html',
  styleUrl: './role-admin-page.scss',
})
export class RoleAdminPage {
  private readonly identity = inject(IdentityAdminApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  private readonly rolesResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.identity.roles(),
  });

  private readonly capabilitiesResource = rxResource({
    stream: () => this.identity.capabilities(),
  });

  protected readonly createOpen = signal(false);
  protected readonly busy = signal(false);
  protected readonly newRoleName = signal('');
  protected readonly newDescription = signal('');

  protected readonly roles = computed<readonly RoleDetail[]>(
    () => this.rolesResource.value() ?? [],
  );

  protected readonly groups = computed<readonly CapabilityGroup[]>(() => {
    const byModule = new Map<string, CapabilityDetail[]>();

    for (const capability of this.capabilitiesResource.value() ?? []) {
      const module = capability.module || 'Other';

      byModule.set(module, [...(byModule.get(module) ?? []), capability]);
    }

    return [...byModule.entries()]
      .map(([module, capabilities]) => ({ module, capabilities }))
      .sort((a, b) => a.module.localeCompare(b.module));
  });

  protected readonly canCreate = computed(() => this.newRoleName().trim().length > 0);

  protected holds(role: RoleDetail, capability: string): boolean {
    return role.capabilities.includes(capability);
  }

  /**
   * Grants or revokes one capability on one role.
   *
   * Sent as the single change it is. A save-the-whole-matrix button would post
   * thirty grants and thirty revokes to record one tick, and every one of those
   * is an audit row somebody has to read past later.
   */
  protected toggle(role: RoleDetail, capability: string, granted: boolean | null | undefined): void {
    const action =
      granted === true
        ? this.identity.grantRoleCapability(role.id, capability)
        : this.identity.revokeRoleCapability(role.id, capability);

    action.subscribe({
      next: () => {
        this.toast.success(
          granted === true
            ? `${role.roleName} can now ${capability}.`
            : `${role.roleName} can no longer ${capability}.`,
        );
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'That change could not be saved.'),
    });
  }

  protected openCreate(): void {
    this.newRoleName.set('');
    this.newDescription.set('');
    this.createOpen.set(true);
  }

  protected create(): void {
    if (!this.canCreate()) {
      return;
    }

    this.busy.set(true);

    this.identity
      .createRole({
        roleName: this.newRoleName().trim(),
        description: this.newDescription().trim() || null,
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.createOpen.set(false);
          // Deliberately empty: a new role grants nothing until somebody ticks
          // a box, which is safer than copying another role's set by default.
          this.toast.success('Role created. It grants nothing until you tick something.');
          this.refresh.bump();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.toast.failure(error, 'The role could not be created.');
        },
      });
  }
}
