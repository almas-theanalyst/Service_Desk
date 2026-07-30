import { Injectable, inject } from '@angular/core';
import { Observable, defer, delay, of, throwError } from 'rxjs';

import { environment } from '../../../../environments/environment';
import { Capabilities } from '../../auth/capabilities';
import {
  AcknowledgementsApi,
  AllocationsApi,
  AppAccessApi,
  AssetsApi,
  ContractsApi,
  CustomFieldsApi,
  DashboardApi,
  DevicesApi,
  IdentityApi,
  MovementsApi,
  NotificationsApi,
  OrganizationApi,
  SapApi,
  ServiceDeskApi,
  SettingsApi,
  TransfersApi,
  VerificationApi,
} from '../api.contracts';
import type {
  AcknowledgementListItem,
  AllocationListItem,
  AppGrantListItem,
  ApplicationListItem,
  AssetDetail,
  AssetEventItem,
  AssetListItem,
  AssetListPage,
  AssetQuery,
  ContractListItem,
  CreateAssetRequest,
  CreateContractRequest,
  CreateCustomFieldRequest,
  CreateRequestRequest,
  CreateTransferRequest,
  CustomFieldDefinition,
  CustomerSite,
  DashboardSummary,
  DepartmentListItem,
  DeviceHealthItem,
  DiscoveredDeviceItem,
  EmployeeListItem,
  GrantAppAccessRequest,
  LocationListItem,
  MfaConfirmRequest,
  MfaEnrollmentResponse,
  MfaVerifyRequest,
  MovementListItem,
  NavBadges,
  NotificationItem,
  PendingApproval,
  PhotoUploadResponse,
  RecordVerificationRequest,
  RecoveryCodesResponse,
  ReportSeries,
  RequestAllocationRequest,
  RequestCategory,
  RequestHistoryEntry,
  RequestListItem,
  SapSyncLogItem,
  SignInRequest,
  SignInResponse,
  SmtpProfile,
  TransferListItem,
  VendorListItem,
  VerificationCycle,
  VerificationRow,
} from '../models';
import { ASSET_CATEGORIES, MockStore } from './mock-store';

/**
 * The demo implementations.
 *
 * They exist to make the client operable before the database does, and they are
 * held to one standard: **behave the way the server behaves, including when it
 * refuses.** A mock that only succeeds trains screens that never handle the
 * conflict, the empty list or the second approval — which are the cases the
 * real system spends its time on. So `approve` rejects a second active
 * allocation, `mine` reads the caller from the session rather than a parameter,
 * and every state change appends to the asset timeline through the store.
 *
 * Latency is simulated so loading states are exercised on a demo instead of
 * being invisible until the API is real.
 */

function respond<T>(produce: () => T): Observable<T> {
  return defer(() => of(produce())).pipe(delay(environment.mockLatencyMs));
}

function fail<T>(message: string): Observable<T> {
  return defer(() => throwError(() => new Error(message))).pipe(delay(environment.mockLatencyMs));
}

/* ------------------------------------------------------------------ identity */

interface MockUser {
  readonly username: string;
  readonly password: string;
  readonly displayName: string;
  readonly roles: readonly string[];
  readonly capabilities: readonly string[];
  readonly branchIds: readonly number[];
  readonly hasAllBranches: boolean;
  /** Demonstrates the second factor; the code is `MOCK_MFA_CODE`. */
  readonly mfaEnabled: boolean;
}

const C = Capabilities;

const ADMIN_CAPABILITIES: readonly string[] = [
  C.assetView, C.assetEdit, C.assetScrap,
  C.allocationView, C.allocationApprove, C.allocationRequestReturn,
  C.requestView, C.requestCreate, C.requestAssign,
  C.movementView, C.movementReceive,
  C.transferView, C.transferApprove,
  C.verificationView, C.verificationRecord,
  C.organizationView, C.organizationEdit,
  C.appAccessManage, C.reportView, C.qrLabelPrint, C.acknowledgementManage,
];

/** Everything, which is what "SuperAdmin" resolves to once roles are unioned. */
const SUPER_ADMIN_CAPABILITIES: readonly string[] = [
  ...ADMIN_CAPABILITIES,
  C.contractManage, C.customFieldManage, C.sapManage,
  C.deviceView, C.deviceManage, C.settingsManage, C.userManage,
];

/**
 * Technician holds `report.view`.
 *
 * The prototype gated the dashboard on the role name; capabilities are the
 * model here, and `report.view` is the only read capability the Reporting
 * module publishes — the dashboard *is* a reporting view. The consequence is
 * visible and accepted: a technician who can see the dashboard can also open
 * Reports, because they are the same permission.
 */
const TECHNICIAN_CAPABILITIES: readonly string[] = [
  C.assetView, C.requestView, C.requestCreate, C.requestAssign,
  C.movementView, C.verificationView, C.verificationRecord,
  C.qrLabelPrint, C.reportView,
];

const EMPLOYEE_CAPABILITIES: readonly string[] = [
  C.allocationView, C.allocationRequestReturn, C.requestView, C.requestCreate,
];

const MOCK_USERS: readonly MockUser[] = [
  {
    username: 'vikram', password: 'demo', displayName: 'Vikram Singh',
    roles: ['SuperAdmin'], capabilities: SUPER_ADMIN_CAPABILITIES,
    branchIds: [], hasAllBranches: true, mfaEnabled: true,
  },
  {
    username: 'anita', password: 'demo', displayName: 'Anita Desai',
    roles: ['BranchAdmin'], capabilities: ADMIN_CAPABILITIES,
    branchIds: [2, 3], hasAllBranches: false, mfaEnabled: false,
  },
  {
    username: 'suresh', password: 'demo', displayName: 'Suresh Kumar',
    roles: ['Technician'], capabilities: TECHNICIAN_CAPABILITIES,
    branchIds: [1, 2], hasAllBranches: false, mfaEnabled: false,
  },
  {
    username: 'kavitha', password: 'demo', displayName: 'Kavitha Raman',
    roles: ['Employee'], capabilities: EMPLOYEE_CAPABILITIES,
    branchIds: [1], hasAllBranches: false, mfaEnabled: false,
  },
];

/** Any six digits the demo accepts. A real TOTP window is ±1 step of 30s. */
export const MOCK_MFA_CODE = '123456';

@Injectable()
export class MockIdentityApi extends IdentityApi {
  private readonly store = inject(MockStore);

  private pendingChallenge: MockUser | null = null;

  override signIn(request: SignInRequest): Observable<SignInResponse> {
    const user = MOCK_USERS.find(
      (candidate) =>
        candidate.username.toLowerCase() === request.username.trim().toLowerCase() &&
        candidate.password === request.password,
    );

    if (!user) {
      // Same answer for an unknown username as for a wrong password: which of
      // the two it was is itself information.
      return fail<SignInResponse>('Those credentials were not recognised.');
    }

    if (user.mfaEnabled) {
      this.pendingChallenge = user;

      // A challenge token, not an access token. It is useful only at the verify
      // endpoint, which is why nothing else in the app can be reached with it.
      return respond<SignInResponse>(() => ({
        ...this.tokenFor(user, ''),
        token: '',
        mfaRequired: true,
        challengeToken: `mock-challenge-${user.username}`,
      }));
    }

    return respond(() => this.accept(user));
  }

  override verifyMfa(request: MfaVerifyRequest): Observable<SignInResponse> {
    const user =
      this.pendingChallenge?.username &&
      request.challengeToken === `mock-challenge-${this.pendingChallenge.username}`
        ? this.pendingChallenge
        : null;

    if (!user) {
      return fail<SignInResponse>('That sign-in attempt has expired. Start again.');
    }

    if (request.code.trim() !== MOCK_MFA_CODE) {
      return fail<SignInResponse>('That code is not right. Check your authenticator and retry.');
    }

    this.pendingChallenge = null;
    return respond(() => this.accept(user));
  }

  override enrollMfa(): Observable<MfaEnrollmentResponse> {
    const secret = 'JBSWY3DPEHPK3PXP';
    const account = encodeURIComponent(this.store.signedInName());

    return respond(() => ({
      secret,
      provisioningUri: `otpauth://totp/AMS:${account}?secret=${secret}&issuer=AMS&digits=6&period=30`,
    }));
  }

  override confirmMfa(request: MfaConfirmRequest): Observable<RecoveryCodesResponse> {
    // Enrollment is two steps on purpose: the secret is stored, but MFA is not
    // enabled until the user proves they can produce a code from it. Enabling on
    // generation locks out everyone whose QR scan silently failed.
    if (request.code.trim() !== MOCK_MFA_CODE) {
      return fail<RecoveryCodesResponse>('That code did not match. Nothing was enabled.');
    }

    return respond(() => ({
      codes: [
        '4T7K-9QW2', 'M3XP-8ZR6', 'H2LN-5VC1', 'D9BR-3KF7',
        'S6QT-1XM4', 'P8WJ-7NH2', 'Z1CD-4GY9', 'R5FV-6BT3',
      ],
    }));
  }

  private accept(user: MockUser): SignInResponse {
    this.store.signedInName.set(user.displayName);
    return this.tokenFor(user, `mock-token-${user.username}`);
  }

  private tokenFor(user: MockUser, token: string): SignInResponse {
    return {
      token,
      expiresOnUtc: new Date(Date.now() + 60 * 60 * 1000).toISOString(),
      displayName: user.displayName,
      roles: user.roles,
      capabilities: user.capabilities,
      branchIds: user.branchIds,
      hasAllBranches: user.hasAllBranches,
      mustChangePassword: false,
      mfaRequired: false,
      challengeToken: null,
    };
  }
}

/* -------------------------------------------------------------------- assets */

@Injectable()
export class MockAssetsApi extends AssetsApi {
  private readonly store = inject(MockStore);

  override list(query: AssetQuery): Observable<AssetListPage> {
    return respond(() => {
      const search = (query.search ?? '').trim().toLowerCase();

      const matched = this.store
        .assets()
        .filter((asset) => !query.status || asset.statusName === query.status)
        .filter((asset) => {
          if (!search) {
            return true;
          }

          const holder = this.store.employeeName(asset.holderEmployeeId) ?? '';
          const haystack = [
            asset.assetNumber, asset.assetName, asset.categoryName, asset.serialNumber,
            this.store.locationName(asset.locationId) ?? '', holder,
          ]
            .join(' ')
            .toLowerCase();

          return haystack.includes(search);
        });

      const skip = query.skip ?? 0;
      const take = query.take ?? 50;

      return {
        items: matched.slice(skip, skip + take).map((asset) => this.project(asset.id)),
        totalCount: matched.length,
      };
    });
  }

  override get(assetId: number): Observable<AssetDetail> {
    return respond(() => {
      const asset = this.store.asset(assetId);

      if (!asset) {
        throw new Error('That asset could not be found.');
      }

      const verification = this.store.verifications().find((row) => row.assetId === assetId);

      return {
        ...this.project(assetId),
        purchaseCost: asset.purchaseCost,
        qrCodeValue: asset.assetNumber,
        verificationCondition: verification?.condition ?? null,
        verifiedBy: verification?.verifiedBy ?? null,
      };
    });
  }

  override events(assetId: number): Observable<readonly AssetEventItem[]> {
    return respond(() => [...(this.store.asset(assetId)?.events ?? [])].reverse());
  }

  override create(request: CreateAssetRequest): Observable<void> {
    return respond(() => {
      const id = this.store.nextId('asset');
      const assetNumber = `AST-${id}`;

      this.store.assets.update((assets) => [
        ...assets,
        {
          id,
          assetNumber,
          assetName: request.assetName,
          categoryName: request.categoryName,
          locationId: request.locationId,
          statusName: 'In Stock',
          serialNumber: request.serialNumber ?? '—',
          holderEmployeeId: null,
          purchaseCost: request.purchaseCost ?? 0,
          events: [this.store.event('Created', 'Asset registered')],
        },
      ]);

      this.store.notify(`Asset ${assetNumber} (${request.assetName}) registered`, '/assets');
    });
  }

  override scrap(assetId: number): Observable<void> {
    const asset = this.store.asset(assetId);

    // The same guard the endpoint carries: an allocated asset is somebody's
    // responsibility, and scrapping it would leave an active allocation
    // pointing at a disposed row.
    if (asset?.statusName === 'Allocated') {
      return fail<void>('That asset is allocated. Receive the return before scrapping it.');
    }

    return respond(() => {
      this.store.patchAsset(assetId, { statusName: 'Scrapped' }, this.store.event('Scrapped', 'Scrapped'));
    });
  }

  private project(assetId: number): AssetListItem {
    const asset = this.store.asset(assetId)!;

    return {
      id: asset.id,
      assetNumber: asset.assetNumber,
      assetName: asset.assetName,
      categoryName: asset.categoryName,
      locationName: this.store.locationName(asset.locationId),
      holderName: this.store.employeeName(asset.holderEmployeeId),
      statusName: asset.statusName,
      serialNumber: asset.serialNumber,
    };
  }
}

/* -------------------------------------------------------------- custom fields */

@Injectable()
export class MockCustomFieldsApi extends CustomFieldsApi {
  private readonly store = inject(MockStore);

  override list(categoryName: string): Observable<readonly CustomFieldDefinition[]> {
    return respond(() =>
      this.store
        .customFields()
        .filter((field) => field.isActive && field.categoryName === categoryName)
        .map(({ id, categoryName: category, fieldName, fieldType, isRequired }) => ({
          id,
          categoryName: category,
          fieldName,
          fieldType,
          isRequired,
        })),
    );
  }

  override create(request: CreateCustomFieldRequest): Observable<void> {
    return respond(() => {
      this.store.customFields.update((fields) => [
        ...fields,
        { id: this.store.nextId('generic'), ...request, isActive: true },
      ]);
    });
  }

  override retire(fieldId: number): Observable<void> {
    // Retire, never delete: values already captured against this definition
    // would become orphans nobody can explain.
    return respond(() => {
      this.store.customFields.update((fields) =>
        fields.map((field) => (field.id === fieldId ? { ...field, isActive: false } : field)),
      );
    });
  }
}

/* --------------------------------------------------------------- allocations */

@Injectable()
export class MockAllocationsApi extends AllocationsApi {
  private readonly store = inject(MockStore);

  override list(): Observable<readonly AllocationListItem[]> {
    return respond(() =>
      this.store
        .allocations()
        .filter((allocation) => allocation.status !== 'Pending')
        .map((allocation) => this.project(allocation.id)),
    );
  }

  override mine(): Observable<readonly AllocationListItem[]> {
    return respond(() => {
      // The caller's identity comes from the session, never a parameter.
      const me = this.store.signedInName();

      return this.store
        .allocations()
        .filter(
          (allocation) =>
            this.store.employeeName(allocation.employeeId) === me &&
            (allocation.status === 'Active' || allocation.status === 'ReturnRequested'),
        )
        .map((allocation) => this.project(allocation.id));
    });
  }

  override pending(): Observable<readonly PendingApproval[]> {
    return respond(() =>
      this.store
        .allocations()
        .filter((allocation) => allocation.status === 'Pending')
        .map((allocation) => {
          const asset = this.store.asset(allocation.assetId)!;

          return {
            id: allocation.id,
            assetNumber: asset.assetNumber,
            assetName: asset.assetName,
            employeeName: this.store.employeeName(allocation.employeeId) ?? '—',
            requestedOnUtc: allocation.allocatedOnUtc,
          };
        }),
    );
  }

  override request(request: RequestAllocationRequest): Observable<void> {
    return respond(() => {
      const id = this.store.nextId('allocation');

      this.store.allocations.update((allocations) => [
        ...allocations,
        {
          id,
          assetId: request.assetId,
          employeeId: request.employeeId,
          allocatedOnUtc: new Date().toISOString(),
          expectedReturnDate: request.expectedReturnDate,
          status: 'Pending',
        },
      ]);

      this.store.notify(
        `Allocation request: ${this.store.assetLabel(request.assetId)} → ${this.store.employeeName(request.employeeId)}`,
        '/allocations',
      );
    });
  }

  override approve(approvalId: number): Observable<void> {
    const allocation = this.store.allocations().find((candidate) => candidate.id === approvalId);

    if (!allocation) {
      return fail<void>('That request could not be found.');
    }

    // UX_AssetAllocation_OneActivePerAsset, read from the client side. Two
    // admins approving the same spare laptop both pass a read-then-write check;
    // only this refusal stops the second.
    if (this.store.hasActiveAllocation(allocation.assetId)) {
      return fail<void>('That asset is already allocated to somebody else.');
    }

    return respond(() => {
      const employeeName = this.store.employeeName(allocation.employeeId) ?? '—';

      this.store.allocations.update((allocations) =>
        allocations.map((candidate) =>
          candidate.id === approvalId
            ? { ...candidate, status: 'Active' as const, allocatedOnUtc: new Date().toISOString() }
            : candidate,
        ),
      );

      // The asset row and the timeline entry move together — one transaction.
      this.store.patchAsset(
        allocation.assetId,
        { statusName: 'Allocated', holderEmployeeId: allocation.employeeId },
        this.store.event('Allocated', `Allocated to ${employeeName}`),
      );

      this.store.notify(
        `${this.store.assetLabel(allocation.assetId)} allocated to ${employeeName}`,
        '/allocations',
      );
    });
  }

  override reject(approvalId: number): Observable<void> {
    return respond(() => {
      this.store.allocations.update((allocations) =>
        allocations.map((candidate) =>
          candidate.id === approvalId ? { ...candidate, status: 'Rejected' as const } : candidate,
        ),
      );
    });
  }

  override requestReturn(allocationId: number): Observable<void> {
    return respond(() => {
      const allocation = this.store.allocations().find((candidate) => candidate.id === allocationId);

      this.store.allocations.update((allocations) =>
        allocations.map((candidate) =>
          candidate.id === allocationId
            ? { ...candidate, status: 'ReturnRequested' as const }
            : candidate,
        ),
      );

      if (allocation) {
        this.store.patchAsset(
          allocation.assetId,
          {},
          this.store.event('ReturnRequested', 'Return requested by holder'),
        );

        this.store.notify(
          `${this.store.employeeName(allocation.employeeId)} requested return of ${this.store.assetLabel(allocation.assetId)}`,
          '/allocations',
        );
      }
    });
  }

  override receiveReturn(allocationId: number): Observable<void> {
    return respond(() => {
      const allocation = this.store.allocations().find((candidate) => candidate.id === allocationId);

      if (!allocation) {
        return;
      }

      const employeeName = this.store.employeeName(allocation.employeeId) ?? '—';

      this.store.allocations.update((allocations) =>
        allocations.map((candidate) =>
          candidate.id === allocationId ? { ...candidate, status: 'Returned' as const } : candidate,
        ),
      );

      this.store.patchAsset(
        allocation.assetId,
        { statusName: 'In Stock', holderEmployeeId: null },
        this.store.event('Returned', `Returned by ${employeeName} — back in stock`),
      );
    });
  }

  private project(allocationId: number): AllocationListItem {
    const allocation = this.store.allocations().find((candidate) => candidate.id === allocationId)!;
    const asset = this.store.asset(allocation.assetId)!;
    const expected = allocation.expectedReturnDate;

    return {
      id: allocation.id,
      assetId: allocation.assetId,
      assetNumber: asset.assetNumber,
      assetName: asset.assetName,
      employeeName: this.store.employeeName(allocation.employeeId) ?? '—',
      allocatedOnUtc: allocation.allocatedOnUtc,
      expectedReturnDate: expected,
      status: allocation.status,
      isOverdue:
        expected !== null && allocation.status !== 'Returned' && Date.parse(expected) < Date.now(),
    };
  }
}

/* ------------------------------------------------------- acknowledgements */

const ACK_NEXT: Readonly<Record<string, { status: AcknowledgementListItem['status']; note: string }>> =
  {
    NotGenerated: { status: 'PendingSignature', note: 'Consent PDF generated and sent for signature' },
    PendingSignature: { status: 'PendingManagerApproval', note: 'Signature captured — awaiting manager approval' },
    PendingManagerApproval: { status: 'Completed', note: 'Acknowledgement completed' },
  };

@Injectable()
export class MockAcknowledgementsApi extends AcknowledgementsApi {
  private readonly store = inject(MockStore);

  override list(): Observable<readonly AcknowledgementListItem[]> {
    return respond(() =>
      this.store.acknowledgements().map(({ id, assetLabel, employeeName, status }) => ({
        id,
        assetLabel,
        employeeName,
        status,
      })),
    );
  }

  override advance(acknowledgementId: number): Observable<void> {
    return respond(() => {
      const current = this.store
        .acknowledgements()
        .find((candidate) => candidate.id === acknowledgementId);

      const next = current ? ACK_NEXT[current.status] : undefined;

      if (!current || !next) {
        return;
      }

      this.store.acknowledgements.update((items) =>
        items.map((item) =>
          item.id === acknowledgementId ? { ...item, status: next.status } : item,
        ),
      );

      this.store.notify(`${current.assetLabel}: ${next.note}`, '/acknowledgements');
    });
  }

  override sites(): Observable<readonly CustomerSite[]> {
    return respond(() => this.store.sites().map((site) => ({ ...site })));
  }

  override mapAsset(siteId: number): Observable<void> {
    return respond(() => {
      this.store.sites.update((sites) =>
        sites.map((site) =>
          site.id === siteId ? { ...site, mappedAssetCount: site.mappedAssetCount + 1 } : site,
        ),
      );
    });
  }
}

/* ------------------------------------------------------------- service desk */

const CLOSED_STATUSES = ['Closed', 'Resolved', 'Rejected'];

/** RequestStatuses transition map — the same one the endpoint enforces. */
export const NEXT_STATUS: Readonly<Record<string, string>> = {
  Open: 'Assigned',
  Assigned: 'InProgress',
  InProgress: 'Resolved',
  OnHold: 'InProgress',
};

@Injectable()
export class MockServiceDeskApi extends ServiceDeskApi {
  private readonly store = inject(MockStore);

  override list(openOnly: boolean): Observable<readonly RequestListItem[]> {
    return respond(() =>
      this.store
        .tickets()
        .filter((ticket) => !openOnly || !CLOSED_STATUSES.includes(ticket.status))
        .map((ticket) => ({
          id: ticket.id,
          requestNumber: ticket.requestNumber,
          kind: ticket.kind,
          subject: ticket.subject,
          priority: ticket.priority,
          requesterName: ticket.requesterName,
          assigneeName: ticket.assigneeName,
          status: ticket.status,
          isClosed: CLOSED_STATUSES.includes(ticket.status),
          createdOnUtc: ticket.createdOnUtc,
          ageInHours: (Date.now() - Date.parse(ticket.createdOnUtc)) / 3_600_000,
        })),
    );
  }

  override history(requestId: number): Observable<readonly RequestHistoryEntry[]> {
    return respond(
      () => this.store.tickets().find((ticket) => ticket.id === requestId)?.history ?? [],
    );
  }

  override create(request: CreateRequestRequest): Observable<string> {
    return respond(() => {
      const sequence = this.store.nextId('ticket');
      const requestNumber = `TKT-${new Date().getFullYear()}-${String(sequence).padStart(6, '0')}`;
      const me = this.store.signedInName();

      this.store.tickets.update((tickets) => [
        {
          id: sequence,
          requestNumber,
          kind: request.kind,
          subject: request.subject,
          priority: request.priority,
          requesterEmployeeId: request.onBehalfOfEmployeeId,
          requesterName: me,
          assigneeName: null,
          status: 'Open',
          createdOnUtc: new Date().toISOString(),
          history: [{ occurredOnUtc: new Date().toISOString(), entryText: 'Created', performedBy: me }],
        },
        ...tickets,
      ]);

      this.store.notify(`New ticket ${requestNumber}: ${request.subject}`, '/service-desk');
      return requestNumber;
    });
  }

  override assignToMe(requestId: number): Observable<void> {
    const me = this.store.signedInName();
    return this.append(requestId, { assigneeName: me, status: 'Assigned' }, `Assigned to ${me}`);
  }

  override transition(requestId: number, status: string): Observable<void> {
    return this.append(requestId, { status }, `Status changed to ${status}`);
  }

  override close(requestId: number): Observable<void> {
    return this.append(requestId, { status: 'Closed' }, 'Ticket closed');
  }

  /** Every transition writes a history row in the same call. */
  private append(
    requestId: number,
    patch: { status?: string; assigneeName?: string },
    note: string,
  ): Observable<void> {
    return respond(() => {
      const me = this.store.signedInName();

      this.store.tickets.update((tickets) =>
        tickets.map((ticket) =>
          ticket.id === requestId
            ? {
                ...ticket,
                ...patch,
                history: [
                  ...ticket.history,
                  { occurredOnUtc: new Date().toISOString(), entryText: note, performedBy: me },
                ],
              }
            : ticket,
        ),
      );
    });
  }
}

/* ----------------------------------------------------------------- movements */

@Injectable()
export class MockMovementsApi extends MovementsApi {
  private readonly store = inject(MockStore);

  override list(): Observable<readonly MovementListItem[]> {
    return respond(() =>
      this.store.movements().map((movement) => {
        const asset = this.store.asset(movement.assetId)!;

        return {
          id: movement.id,
          assetNumber: asset.assetNumber,
          assetName: asset.assetName,
          movementType: movement.movementType,
          fromLocationName: this.store.locationName(movement.fromLocationId) ?? '—',
          toLocationName: this.store.locationName(movement.toLocationId) ?? '—',
          courier: movement.courier,
          trackingNumber: movement.trackingNumber,
          status: movement.status,
          shippedOnUtc: movement.shippedOnUtc,
        };
      }),
    );
  }

  override receive(movementId: number): Observable<void> {
    return respond(() => {
      const movement = this.store.movements().find((candidate) => candidate.id === movementId);

      if (!movement || movement.status !== 'InTransit') {
        return;
      }

      this.store.movements.update((movements) =>
        movements.map((candidate) =>
          candidate.id === movementId ? { ...candidate, status: 'Received' as const } : candidate,
        ),
      );

      const destination = this.store.locationName(movement.toLocationId) ?? '—';

      this.store.patchAsset(
        movement.assetId,
        { locationId: movement.toLocationId },
        this.store.event('Received', `Received at ${destination}`),
      );
    });
  }
}

/* ----------------------------------------------------------------- transfers */

@Injectable()
export class MockTransfersApi extends TransfersApi {
  private readonly store = inject(MockStore);

  override list(): Observable<readonly TransferListItem[]> {
    return respond(() =>
      this.store.transfers().map((transfer) => {
        const asset = this.store.asset(transfer.assetId)!;

        return {
          id: transfer.id,
          assetNumber: asset.assetNumber,
          assetName: asset.assetName,
          transferType: transfer.transferType,
          from: transfer.from,
          to: transfer.to,
          status: transfer.status,
          requestedOnUtc: transfer.requestedOnUtc,
        };
      }),
    );
  }

  override create(request: CreateTransferRequest): Observable<void> {
    return respond(() => {
      const asset = this.store.asset(request.assetId)!;
      const type = request.transferType;

      const to =
        request.toLocationId !== null
          ? (this.store.locationName(request.toLocationId) ?? '—')
          : request.toEmployeeId !== null
            ? (this.store.employeeName(request.toEmployeeId) ?? '—')
            : (request.toCostCenter ?? '—');

      const from =
        type === 'Employee'
          ? (this.store.employeeName(asset.holderEmployeeId) ?? '—')
          : (this.store.locationName(asset.locationId) ?? '—');

      this.store.transfers.update((transfers) => [
        {
          id: this.store.nextId('transfer'),
          assetId: request.assetId,
          transferType: type,
          from,
          to,
          toLocationId: request.toLocationId,
          toEmployeeId: request.toEmployeeId,
          status: 'Requested' as const,
          requestedOnUtc: new Date().toISOString(),
        },
        ...transfers,
      ]);
    });
  }

  override approve(transferId: number): Observable<void> {
    return this.setStatus(transferId, 'Approved');
  }

  override reject(transferId: number): Observable<void> {
    return this.setStatus(transferId, 'Rejected');
  }

  /**
   * The one transaction the Transfers screen exists for: mappings move, the
   * timeline records it, a branch transfer also raises the shipment, and the
   * SAP push is queued rather than awaited — a transfer that has already
   * happened physically must not fail because SAP is unreachable.
   */
  override complete(transferId: number): Observable<void> {
    const transfer = this.store.transfers().find((candidate) => candidate.id === transferId);

    if (!transfer) {
      return fail<void>('That transfer could not be found.');
    }

    if (transfer.status !== 'Approved') {
      return fail<void>('That transfer has not been approved yet.');
    }

    return respond(() => {
      this.store.transfers.update((transfers) =>
        transfers.map((candidate) =>
          candidate.id === transferId ? { ...candidate, status: 'Completed' as const } : candidate,
        ),
      );

      if (transfer.transferType === 'Branch' && transfer.toLocationId !== null) {
        this.store.patchAsset(
          transfer.assetId,
          { locationId: transfer.toLocationId },
          this.store.event('Transferred', `Branch transfer completed → ${transfer.to}`),
        );

        this.store.movements.update((movements) => [
          ...movements,
          {
            id: this.store.nextId('generic'),
            assetId: transfer.assetId,
            movementType: 'Transfer',
            fromLocationId: this.store.asset(transfer.assetId)!.locationId,
            toLocationId: transfer.toLocationId!,
            courier: 'BlueDart',
            trackingNumber: `BD${10_000 + Math.floor(Math.random() * 89_999)}`,
            status: 'InTransit' as const,
            shippedOnUtc: new Date().toISOString(),
          },
        ]);
      } else if (transfer.transferType === 'Employee' && transfer.toEmployeeId !== null) {
        this.store.patchAsset(
          transfer.assetId,
          { holderEmployeeId: transfer.toEmployeeId, statusName: 'Allocated' },
          this.store.event('Transferred', `Transferred to ${transfer.to}`),
        );

        this.store.allocations.update((allocations) =>
          allocations.map((allocation) =>
            allocation.assetId === transfer.assetId && allocation.status === 'Active'
              ? { ...allocation, employeeId: transfer.toEmployeeId!, allocatedOnUtc: new Date().toISOString() }
              : allocation,
          ),
        );
      } else {
        this.store.patchAsset(
          transfer.assetId,
          {},
          this.store.event('Transferred', `${transfer.transferType} transfer → ${transfer.to}`),
        );
      }

      this.store.notify(
        `Transfer of ${this.store.assetLabel(transfer.assetId)} completed; SAP sync queued`,
        '/sap-sync',
      );
    });
  }

  private setStatus(transferId: number, status: 'Approved' | 'Rejected'): Observable<void> {
    return respond(() => {
      this.store.transfers.update((transfers) =>
        transfers.map((candidate) =>
          candidate.id === transferId ? { ...candidate, status } : candidate,
        ),
      );
    });
  }
}

/* -------------------------------------------------------------- verification */

@Injectable()
export class MockVerificationApi extends VerificationApi {
  private readonly store = inject(MockStore);

  override currentCycle(): Observable<VerificationCycle> {
    return respond(() => {
      const cycle = this.store.verificationCycle();
      const scope = this.inScope();

      return {
        cycleId: cycle.id,
        cycleName: cycle.cycleName,
        verifiedCount: scope.filter((asset) =>
          this.store.verifications().some((row) => row.assetId === asset.id),
        ).length,
        totalCount: scope.length,
      };
    });
  }

  override rows(): Observable<readonly VerificationRow[]> {
    return respond(() =>
      this.inScope().map((asset) => {
        const verification = this.store.verifications().find((row) => row.assetId === asset.id);

        return {
          assetId: asset.id,
          assetNumber: asset.assetNumber,
          assetName: asset.assetName,
          holderName: this.store.employeeName(asset.holderEmployeeId),
          locationName: this.store.locationName(asset.locationId),
          isVerified: verification !== undefined,
          condition: verification?.condition ?? null,
          verifiedOnUtc: verification ? new Date().toISOString() : null,
          qrCodeValue: asset.assetNumber,
        };
      }),
    );
  }

  /**
   * Accepts the file and hands back a plausible path. Nothing is stored: the
   * mock's job is to let the capture flow be exercised end to end, and a fake
   * that pretended to persist an image would be the one part of it a reviewer
   * could not tell was fake.
   */
  override uploadPhoto(
    cycleId: number,
    assetId: number,
    photo: File,
  ): Observable<PhotoUploadResponse> {
    return respond(() => ({
      photoPath: `verification/${cycleId}/${assetId}/${photo.name}`,
    }));
  }

  override record(request: RecordVerificationRequest): Observable<void> {
    // UQ_PV is one row per asset per cycle. A second capture is not an error to
    // the person holding the phone — it is "already verified", so it is treated
    // as such rather than surfaced as a conflict.
    if (this.store.verifications().some((row) => row.assetId === request.assetId)) {
      return respond(() => undefined);
    }

    return respond(() => {
      const by = this.store.signedInName();

      this.store.verifications.update((rows) => [
        ...rows,
        { assetId: request.assetId, condition: request.condition, verifiedBy: by },
      ]);

      // The condition drives the asset's status, and both land together.
      if (request.condition === 'Repair') {
        this.store.patchAsset(
          request.assetId,
          { statusName: 'Under Repair' },
          this.store.event('PhysicallyVerified', 'PV: condition Repair'),
        );
      } else if (request.condition === 'Scrap') {
        this.store.patchAsset(
          request.assetId,
          { statusName: 'Scrapped' },
          this.store.event('PhysicallyVerified', 'PV: condition Scrap'),
        );
      } else if (request.condition === 'Missing') {
        this.store.patchAsset(
          request.assetId,
          {},
          this.store.event('PhysicallyVerified', 'PV: reported Missing'),
        );
      } else {
        this.store.patchAsset(
          request.assetId,
          {},
          this.store.event('PhysicallyVerified', 'Physically verified (Good)'),
        );
      }
    });
  }

  private inScope() {
    return this.store.assets().filter((asset) => asset.statusName !== 'Scrapped');
  }
}

/* ----------------------------------------------------------------- contracts */

@Injectable()
export class MockContractsApi extends ContractsApi {
  private readonly store = inject(MockStore);

  override list(): Observable<readonly ContractListItem[]> {
    return respond(() =>
      this.store.contracts().map((contract) => ({
        id: contract.id,
        contractNumber: contract.contractNumber,
        contractName: contract.contractName,
        contractType: contract.contractType,
        vendorName:
          this.store.vendors().find((vendor) => vendor.id === contract.vendorId)?.vendorName ?? null,
        startDate: contract.startDate,
        endDate: contract.endDate,
        daysToExpiry: Math.round((Date.parse(contract.endDate) - Date.now()) / 86_400_000),
        contractValue: contract.contractValue,
        coveredAssetCount: contract.coveredAssetCount,
        autoRenew: contract.autoRenew,
        renewalCount: contract.renewalCount,
      })),
    );
  }

  override create(request: CreateContractRequest): Observable<void> {
    return respond(() => {
      this.store.contracts.update((contracts) => [
        ...contracts,
        {
          id: this.store.nextId('generic'),
          contractNumber: request.contractNumber,
          contractName: request.contractName,
          contractType: request.contractType,
          vendorId: request.vendorId,
          startDate: request.startDate,
          endDate: request.endDate,
          contractValue: request.contractValue,
          coveredAssetCount: 0,
          autoRenew: request.autoRenew,
          renewalCount: 0,
        },
      ]);
    });
  }

  override renew(contractId: number, newEndDate: string): Observable<void> {
    return respond(() => {
      this.store.contracts.update((contracts) =>
        contracts.map((contract) =>
          contract.id === contractId
            ? { ...contract, endDate: newEndDate, renewalCount: contract.renewalCount + 1 }
            : contract,
        ),
      );
    });
  }
}

/* -------------------------------------------------------------- organization */

@Injectable()
export class MockOrganizationApi extends OrganizationApi {
  private readonly store = inject(MockStore);

  override locations(): Observable<readonly LocationListItem[]> {
    return respond(() =>
      this.store.locations().map((location) => ({
        ...location,
        assetCount: this.store
          .assets()
          .filter((asset) => asset.locationId === location.id && asset.statusName !== 'Scrapped')
          .length,
      })),
    );
  }

  override departments(): Observable<readonly DepartmentListItem[]> {
    return respond(() => this.store.departments().map((department) => ({ ...department })));
  }

  override vendors(): Observable<readonly VendorListItem[]> {
    return respond(() => this.store.vendors().map((vendor) => ({ ...vendor })));
  }

  override employees(): Observable<readonly EmployeeListItem[]> {
    return respond(() =>
      this.store.employees().map((employee) => ({
        id: employee.id,
        employeeCode: employee.employeeCode,
        fullName: employee.fullName,
        departmentName:
          this.store.departments().find((department) => department.id === employee.departmentId)
            ?.departmentName ?? null,
        locationName: this.store.locationName(employee.locationId),
        reportingManagerName: employee.reportingManagerName,
        heldAssetCount: this.store
          .assets()
          .filter((asset) => asset.holderEmployeeId === employee.id).length,
      })),
    );
  }

  override addLocation(locationName: string): Observable<void> {
    return respond(() => {
      this.store.locations.update((locations) => [
        ...locations,
        {
          id: this.store.nextId('generic'),
          locationCode: `LOC-${String(locations.length + 1).padStart(2, '0')}`,
          locationName,
          isHeadOffice: false,
          isActive: true,
        },
      ]);
    });
  }

  override addDepartment(departmentName: string): Observable<void> {
    return respond(() => {
      this.store.departments.update((departments) => [
        ...departments,
        { id: this.store.nextId('generic'), departmentName, isActive: true },
      ]);
    });
  }

  override toggleDepartment(departmentId: number): Observable<void> {
    return respond(() => {
      this.store.departments.update((departments) =>
        departments.map((department) =>
          department.id === departmentId
            ? { ...department, isActive: !department.isActive }
            : department,
        ),
      );
    });
  }
}

/* --------------------------------------------------------------- app access */

@Injectable()
export class MockAppAccessApi extends AppAccessApi {
  private readonly store = inject(MockStore);

  override grants(): Observable<readonly AppGrantListItem[]> {
    return respond(() =>
      this.store.grants().map((grant) => ({
        id: grant.id,
        employeeName: this.store.employeeName(grant.employeeId) ?? '—',
        applicationName:
          this.store.applications().find((application) => application.id === grant.applicationId)
            ?.applicationName ?? '—',
        appLogin: grant.appLogin,
        grantedOn: grant.grantedOn,
        revokedOn: grant.revokedOn,
      })),
    );
  }

  override applications(): Observable<readonly ApplicationListItem[]> {
    return respond(() => this.store.applications().map((application) => ({ ...application })));
  }

  override grant(request: GrantAppAccessRequest): Observable<void> {
    // One active grant per application per employee — the filtered unique index.
    const duplicate = this.store
      .grants()
      .some(
        (grant) =>
          grant.employeeId === request.employeeId &&
          grant.applicationId === request.applicationId &&
          grant.revokedOn === null,
      );

    if (duplicate) {
      return fail<void>('That employee already holds an active grant for this application.');
    }

    return respond(() => {
      const name = this.store.employeeName(request.employeeId) ?? 'user';
      const [first, last = ''] = name.split(' ');

      this.store.grants.update((grants) => [
        {
          id: this.store.nextId('generic'),
          employeeId: request.employeeId,
          applicationId: request.applicationId,
          appLogin: `${first.toLowerCase()}.${(last[0] ?? '').toLowerCase()}`,
          grantedOn: new Date().toISOString().slice(0, 10),
          revokedOn: null,
        },
        ...grants,
      ]);
    });
  }

  override revoke(grantId: number): Observable<void> {
    // Revoke sets a date; the row stays. Deleting it would erase the only
    // record that the access ever existed, which is the point of the screen.
    return respond(() => {
      this.store.grants.update((grants) =>
        grants.map((grant) =>
          grant.id === grantId
            ? { ...grant, revokedOn: new Date().toISOString().slice(0, 10) }
            : grant,
        ),
      );
    });
  }
}

/* ------------------------------------------------------------- notifications */

@Injectable()
export class MockNotificationsApi extends NotificationsApi {
  private readonly store = inject(MockStore);

  override list(): Observable<readonly NotificationItem[]> {
    return respond(() => this.store.notifications().map((notification) => ({ ...notification })));
  }

  override markAllRead(): Observable<void> {
    return respond(() => {
      this.store.notifications.update((notifications) =>
        notifications.map((notification) => ({ ...notification, isRead: true })),
      );
    });
  }
}

/* ------------------------------------------------------ dashboard & reports */

@Injectable()
export class MockDashboardApi extends DashboardApi {
  private readonly store = inject(MockStore);

  override summary(): Observable<DashboardSummary> {
    return respond(() => {
      const live = this.store.assets().filter((asset) => asset.statusName !== 'Scrapped');

      return {
        activeAssetCount: live.length,
        allocatedCount: this.store.assets().filter((asset) => asset.statusName === 'Allocated').length,
        openTicketCount: this.openTickets(),
        expiringContractCount: this.expiringContracts(),
        verificationPendingCount: live.length - this.store.verifications().length,
      };
    });
  }

  override navBadges(): Observable<NavBadges> {
    return respond(() => ({
      pendingAllocations: this.store.allocations().filter((a) => a.status === 'Pending').length,
      openTickets: this.openTickets(),
      inTransitMovements: this.store.movements().filter((m) => m.status === 'InTransit').length,
      requestedTransfers: this.store.transfers().filter((t) => t.status === 'Requested').length,
      expiringContracts: this.expiringContracts(),
      openAcknowledgements: this.store.acknowledgements().filter((a) => a.status !== 'Completed').length,
      deviceAlerts:
        this.store.devices().filter((device) => device.isStale).length +
        this.store.discovered().filter((device) => device.status === 'Pending').length,
      failedSapSyncs: this.store.sapLogs().filter((log) => log.status === 'Failed').length,
      unreadNotifications: this.store.notifications().filter((n) => !n.isRead).length,
    }));
  }

  override reports(): Observable<readonly ReportSeries[]> {
    return respond(() => {
      const assets = this.store.assets();
      const live = assets.filter((asset) => asset.statusName !== 'Scrapped');

      const count = (status: string) => assets.filter((asset) => asset.statusName === status).length;

      return [
        {
          name: 'assets-by-status',
          title: 'Assets by status',
          points: ['In Stock', 'Allocated', 'Under Repair', 'Scrapped'].map((status) => ({
            label: status,
            value: count(status),
          })),
        },
        {
          name: 'assets-by-category',
          title: 'Assets by category',
          points: ASSET_CATEGORIES.map((category) => ({
            label: category,
            value: live.filter((asset) => asset.categoryName === category).length,
          })).filter((point) => point.value > 0),
        },
        {
          name: 'tickets-by-priority',
          title: 'Tickets by priority',
          points: ['Critical', 'High', 'Medium', 'Low'].map((priority) => ({
            label: priority,
            value: this.store.tickets().filter((ticket) => ticket.priority === priority).length,
          })).filter((point) => point.value > 0),
        },
        {
          name: 'assets-by-location',
          title: 'Assets by location',
          points: this.store.locations().map((location) => ({
            label: location.locationName,
            value: live.filter((asset) => asset.locationId === location.id).length,
          })),
        },
      ];
    });
  }

  private openTickets(): number {
    return this.store.tickets().filter((ticket) => !CLOSED_STATUSES.includes(ticket.status)).length;
  }

  private expiringContracts(): number {
    return this.store
      .contracts()
      .filter((contract) => (Date.parse(contract.endDate) - Date.now()) / 86_400_000 <= 60).length;
  }
}

/* ---------------------------------------------------------------------- SAP */

@Injectable()
export class MockSapApi extends SapApi {
  private readonly store = inject(MockStore);

  override logs(): Observable<readonly SapSyncLogItem[]> {
    return respond(() => this.store.sapLogs().map((log) => ({ ...log })));
  }

  override runSync(): Observable<void> {
    return respond(() => {
      this.store.sapLogs.update((logs) => [
        {
          id: this.store.nextId('generic'),
          occurredOnUtc: new Date().toISOString(),
          direction: 'Inbound' as const,
          syncType: 'Asset master pull',
          status: 'Success' as const,
          message: '214 assets checked, 0 changes',
        },
        ...logs,
      ]);
    });
  }

  override retry(logId: number): Observable<void> {
    // Idempotent: retrying a row that already succeeded is not an error.
    return respond(() => {
      this.store.sapLogs.update((logs) =>
        logs.map((log) =>
          log.id === logId
            ? {
                ...log,
                status: 'Success' as const,
                message: `${log.message} — retried OK`,
                occurredOnUtc: new Date().toISOString(),
              }
            : log,
        ),
      );
    });
  }
}

/* ----------------------------------------------------------------- discovery */

@Injectable()
export class MockDevicesApi extends DevicesApi {
  private readonly store = inject(MockStore);

  override health(): Observable<readonly DeviceHealthItem[]> {
    return respond(() =>
      this.store.devices().map((device) => ({
        id: device.id,
        hostName: device.hostName,
        assetNumber: device.assetId ? (this.store.asset(device.assetId)?.assetNumber ?? null) : null,
        cpuPercent: device.cpuPercent,
        memoryPercent: device.memoryPercent,
        diskPercent: device.diskPercent,
        lastSeenLabel: device.lastSeenLabel,
        isStale: device.isStale,
      })),
    );
  }

  override discovered(): Observable<readonly DiscoveredDeviceItem[]> {
    return respond(() =>
      this.store.discovered().filter((device) => device.status === 'Pending').map((d) => ({ ...d })),
    );
  }

  /**
   * A human registers the machine; the agent never creates an asset itself.
   * Automatic creation from network discovery produces a registry full of
   * plausible duplicates, and an untrusted registry is the same as none.
   */
  override registerDiscovered(deviceId: number): Observable<void> {
    return respond(() => {
      const device = this.store.discovered().find((candidate) => candidate.id === deviceId);

      if (!device) {
        return;
      }

      this.store.discovered.update((devices) =>
        devices.map((candidate) =>
          candidate.id === deviceId ? { ...candidate, status: 'Registered' as const } : candidate,
        ),
      );

      const id = this.store.nextId('asset');

      this.store.assets.update((assets) => [
        ...assets,
        {
          id,
          assetNumber: `AST-${id}`,
          assetName: `${device.hostName} (discovered)`,
          categoryName: 'Desktop',
          locationId: 1,
          statusName: 'In Stock',
          serialNumber: device.serialNumber,
          holderEmployeeId: null,
          purchaseCost: 0,
          events: [this.store.event('Created', 'Registered from discovery agent')],
        },
      ]);
    });
  }

  override ignoreDiscovered(deviceId: number): Observable<void> {
    return respond(() => {
      this.store.discovered.update((devices) =>
        devices.map((candidate) =>
          candidate.id === deviceId ? { ...candidate, status: 'Ignored' as const } : candidate,
        ),
      );
    });
  }

  override raiseTicket(deviceId: number): Observable<void> {
    return respond(() => {
      const device = this.store.devices().find((candidate) => candidate.id === deviceId);

      if (!device) {
        return;
      }

      const alerts: string[] = [];

      if (device.diskPercent >= 90) {
        alerts.push('Low disk');
      }

      if (device.memoryPercent >= 85) {
        alerts.push('High memory');
      }

      if (device.isStale) {
        alerts.push('Stale — 7+ days');
      }

      const sequence = this.store.nextId('ticket');

      this.store.tickets.update((tickets) => [
        {
          id: sequence,
          requestNumber: `TKT-${new Date().getFullYear()}-${String(sequence).padStart(6, '0')}`,
          kind: 'AssetIssue',
          subject: `${device.hostName}: ${alerts.join(', ')}`,
          priority: 'High',
          requesterEmployeeId: null,
          requesterName: 'System (agent)',
          assigneeName: null,
          status: 'Open',
          createdOnUtc: new Date().toISOString(),
          history: [
            {
              occurredOnUtc: new Date().toISOString(),
              entryText: 'Auto-raised from device health alert',
              performedBy: 'System',
            },
          ],
        },
        ...tickets,
      ]);
    });
  }
}

/* ------------------------------------------------------------------ settings */

@Injectable()
export class MockSettingsApi extends SettingsApi {
  private readonly store = inject(MockStore);

  override smtpProfiles(): Observable<readonly SmtpProfile[]> {
    return respond(() => this.store.smtpProfiles().map((profile) => ({ ...profile })));
  }

  override setDefaultSmtpProfile(profileId: number): Observable<void> {
    return respond(() => {
      this.store.smtpProfiles.update((profiles) =>
        profiles.map((profile) => ({ ...profile, isDefault: profile.id === profileId })),
      );
    });
  }

  override sendTestEmail(): Observable<void> {
    return respond(() => undefined);
  }

  override requestCategories(): Observable<readonly RequestCategory[]> {
    return respond(() => this.store.requestCategories().map((category) => ({ ...category })));
  }

  override addRequestCategory(categoryName: string): Observable<void> {
    return respond(() => {
      this.store.requestCategories.update((categories) => [
        ...categories,
        { id: this.store.nextId('generic'), categoryName },
      ]);
    });
  }

  override removeRequestCategory(categoryId: number): Observable<void> {
    return respond(() => {
      this.store.requestCategories.update((categories) =>
        categories.filter((category) => category.id !== categoryId),
      );
    });
  }
}
