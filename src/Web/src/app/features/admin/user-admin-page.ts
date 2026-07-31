import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  DxButtonModule,
  DxCheckBoxModule,
  DxPopupModule,
  DxSelectBoxModule,
  DxTagBoxModule,
  DxTextBoxModule,
} from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { IdentityAdminApi, OrganizationApi } from '../../core/api/api.contracts';
import type { UserRow } from '../../core/api/models';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';
import { AmsGridColumn, EntityGrid } from '../../shared/ui/entity-grid';
import { EmptyState } from '../../shared/ui/empty-state';
import { PageHeader } from '../../shared/ui/page-header';

const COLUMNS: readonly AmsGridColumn[] = [
  { dataField: 'username', caption: 'Username', width: 170, kind: 'mono' },
  { dataField: 'displayName', caption: 'Name', minWidth: 180, kind: 'strong' },
  { dataField: 'roleSummary', caption: 'Roles', minWidth: 200, kind: 'muted' },
  { dataField: 'branchSummary', caption: 'Branches', width: 140 },
  { dataField: 'stateLabel', caption: 'State', width: 120, kind: 'status' },
  { dataField: 'lastLoginOnUtc', caption: 'Last sign-in', width: 150, kind: 'date' },
];

/** A user row with the derived text the grid renders. */
interface AdminRow extends UserRow {
  readonly roleSummary: string;
  readonly branchSummary: string;
  readonly stateLabel: string;
}

/**
 * Who can sign in, what they may do, and where.
 *
 * Three things are edited here and they are deliberately different mechanisms.
 * **Roles** are the normal way to grant capability — a user holds several, and
 * the effective set is their union. **Branches** decide which rows the server
 * will even return; all-branches is a checkbox rather than an entry in the list
 * because it means "every branch, including ones created next year", which a
 * list of ids cannot express. **Overrides** are the escape hatch: one
 * capability granted or denied to one person regardless of their roles, with a
 * reason recorded, because the alternative is inventing a role for every
 * exception until nobody can say what any role means.
 *
 * A deny outranks a grant and both outrank roles. That precedence lives on the
 * server; this screen shows the inputs, never a computed answer, because a
 * client that recomputed it would eventually disagree with the thing enforcing
 * it.
 */
@Component({
  selector: 'ams-user-admin-page',
  imports: [
    DxButtonModule,
    DxCheckBoxModule,
    DxPopupModule,
    DxSelectBoxModule,
    DxTagBoxModule,
    DxTemplateModule,
    DxTextBoxModule,
    EmptyState,
    EntityGrid,
    PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-admin-page.html',
  styleUrl: './user-admin-page.scss',
})
export class UserAdminPage {
  private readonly identity = inject(IdentityAdminApi);
  private readonly organization = inject(OrganizationApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly columns = COLUMNS;

  private readonly usersResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.identity.users(),
  });

  private readonly rolesResource = rxResource({
    stream: () => this.identity.roles(),
  });

  private readonly capabilitiesResource = rxResource({
    stream: () => this.identity.capabilities(),
  });

  private readonly locationsResource = rxResource({
    stream: () => this.organization.locations(),
  });

  protected readonly selectedId = signal<number | null>(null);
  protected readonly createOpen = signal(false);
  protected readonly busy = signal(false);

  /** The temporary password, shown once. There is no way to retrieve it later. */
  protected readonly revealedPassword = signal<string | null>(null);

  protected readonly newUsername = signal('');
  protected readonly newDisplayName = signal('');
  protected readonly newPassword = signal('');
  protected readonly newAllBranches = signal(false);

  protected readonly overrideCapability = signal<string | null>(null);
  protected readonly overrideGranted = signal(true);
  protected readonly overrideReason = signal('');

  protected readonly rows = computed<readonly AdminRow[]>(() =>
    (this.usersResource.value() ?? []).map((user) => ({
      ...user,
      roleSummary: user.roles.length > 0 ? user.roles.join(', ') : 'No roles',
      branchSummary: user.hasAllBranches ? 'All branches' : `${user.branchIds.length} branch(es)`,
      stateLabel: user.isLocked ? 'Locked' : user.isActive ? 'Active' : 'Inactive',
    })),
  );

  protected readonly selected = computed<AdminRow | null>(
    () => this.rows().find((row) => row.id === this.selectedId()) ?? null,
  );

  protected readonly roleItems = computed(() => [...(this.rolesResource.value() ?? [])]);

  protected readonly locationItems = computed(() => [...(this.locationsResource.value() ?? [])]);

  protected readonly capabilityItems = computed(() => [
    ...(this.capabilitiesResource.value() ?? []),
  ]);

  protected readonly selectedRoleIds = computed(() => {
    const user = this.selected();

    if (user === null) {
      return [];
    }

    // The row carries role *names*; the endpoints take ids. Mapping here beats
    // asking the server for a second shape of the same thing.
    return this.roleItems()
      .filter((role) => user.roles.includes(role.roleName))
      .map((role) => role.id);
  });

  protected readonly canCreate = computed(
    () =>
      this.newUsername().trim().length > 0 &&
      this.newDisplayName().trim().length > 0 &&
      this.newPassword().trim().length >= 12,
  );

  protected select(row: AdminRow): void {
    this.selectedId.set(row.id);
    this.revealedPassword.set(null);
  }

  protected openCreate(): void {
    this.newUsername.set('');
    this.newDisplayName.set('');
    this.newPassword.set('');
    this.newAllBranches.set(false);
    this.createOpen.set(true);
  }

  protected create(): void {
    if (!this.canCreate()) {
      return;
    }

    this.busy.set(true);

    this.identity
      .createUser({
        username: this.newUsername().trim(),
        displayName: this.newDisplayName().trim(),
        temporaryPassword: this.newPassword(),
        employeeId: null,
        hasAllBranches: this.newAllBranches(),
      })
      .subscribe({
        next: () => {
          this.busy.set(false);
          this.createOpen.set(false);
          this.toast.success('Account created. They must change the password at first sign-in.');
          this.refresh.bump();
        },
        error: (error: unknown) => {
          this.busy.set(false);
          this.toast.failure(error, 'The account could not be created.');
        },
      });
  }

  protected toggleLock(user: AdminRow): void {
    const action = user.isLocked ? this.identity.unlock(user.id) : this.identity.lock(user.id);

    action.subscribe({
      next: () => {
        this.toast.success(user.isLocked ? 'Account unlocked.' : 'Account locked.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The account state could not change.'),
    });
  }

  /**
   * Resets a password and shows the new one once.
   *
   * Generated here rather than typed, so nobody picks a memorable one and
   * reuses it across accounts. It is displayed until the selection changes and
   * is never retrievable afterwards — the server stores only the hash.
   */
  protected resetPassword(user: AdminRow): void {
    const temporary = generatePassword();

    this.identity.resetPassword(user.id, temporary).subscribe({
      next: () => {
        this.revealedPassword.set(temporary);
        this.toast.success('Password reset. Copy it now — it is not shown again.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The password could not be reset.'),
    });
  }

  protected setRoles(roleIds: readonly number[]): void {
    const user = this.selected();

    if (user === null) {
      return;
    }

    const current = new Set(this.selectedRoleIds());
    const next = new Set(roleIds);

    // One call per change rather than a replace-all endpoint, because the
    // server has none: membership is added and removed a role at a time.
    for (const roleId of next) {
      if (!current.has(roleId)) {
        this.identity.addRole(user.id, roleId).subscribe({
          next: () => this.refresh.bump(),
          error: (error: unknown) => this.toast.failure(error, 'The role could not be added.'),
        });
      }
    }

    for (const roleId of current) {
      if (!next.has(roleId)) {
        this.identity.removeRole(user.id, roleId).subscribe({
          next: () => this.refresh.bump(),
          error: (error: unknown) => this.toast.failure(error, 'The role could not be removed.'),
        });
      }
    }
  }

  protected setBranches(branchIds: readonly number[]): void {
    const user = this.selected();

    if (user === null) {
      return;
    }

    this.identity
      .setBranches(user.id, { branchIds: [...branchIds], hasAllBranches: user.hasAllBranches })
      .subscribe({
        next: () => {
          this.toast.success('Branch scope updated.');
          this.refresh.bump();
        },
        error: (error: unknown) => this.toast.failure(error, 'The branches could not be changed.'),
      });
  }

  protected setAllBranches(hasAllBranches: boolean | null | undefined): void {
    const user = this.selected();

    if (user === null) {
      return;
    }

    this.identity.setBranches(user.id, { branchIds: [], hasAllBranches: hasAllBranches === true }).subscribe({
      next: () => {
        this.toast.success(hasAllBranches === true ? 'Given every branch.' : 'Branch scope cleared.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The branches could not be changed.'),
    });
  }

  protected addOverride(): void {
    const user = this.selected();
    const capability = this.overrideCapability();

    if (user === null || capability === null) {
      return;
    }

    this.identity
      .setOverride(user.id, {
        capability,
        isGranted: this.overrideGranted(),
        reason: this.overrideReason().trim() || null,
      })
      .subscribe({
        next: () => {
          this.overrideCapability.set(null);
          this.overrideReason.set('');
          this.toast.success('Override saved.');
          this.refresh.bump();
        },
        error: (error: unknown) => this.toast.failure(error, 'The override could not be saved.'),
      });
  }

  protected clearOverride(capability: string): void {
    const user = this.selected();

    if (user === null) {
      return;
    }

    this.identity.clearOverride(user.id, capability).subscribe({
      next: () => {
        this.toast.success('Override removed. The roles decide again.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The override could not be removed.'),
    });
  }
}

/**
 * A temporary password nobody will be tempted to reuse.
 *
 * Random rather than a pattern: a scheme like "Welcome@2026" gets typed into
 * every new account until it is effectively a shared credential.
 */
function generatePassword(): string {
  const alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789';
  const bytes = new Uint32Array(16);

  crypto.getRandomValues(bytes);

  return [...bytes].map((value) => alphabet[value % alphabet.length]).join('');
}
