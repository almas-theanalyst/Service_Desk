import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import {
  AcknowledgementsApi,
  AllocationsApi,
  AssetsApi,
  DashboardApi,
  DevicesApi,
  NotificationsApi,
  ServiceDeskApi,
  SettingsApi,
} from '../api.contracts';
import { provideAmsApi } from '../api.providers';

/**
 * Where each client method actually sends its request.
 *
 * The compiler already guarantees the route exists and the body fits. What it
 * cannot say is that `approve` calls the approve route rather than the reject
 * one — both type-check, and swapping them is exactly the kind of mistake that
 * ships. These pin the mapping.
 *
 * The cases chosen are the ones the old client got wrong: the routes that
 * moved, the one call composed from three, and the transitions that became
 * separate endpoints.
 */
describe('API clients', () => {
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), provideAmsApi()],
    });

    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('Dashboard_Summary_ReadsTheReportsRoute', () => {
    // It used to call /api/dashboard/summary, which never existed.
    TestBed.inject(DashboardApi).summary().subscribe();

    http.expectOne('/api/reports/dashboard').flush({});
  });

  it('Acknowledgements_List_ReadsUnderAllocations', () => {
    // It used to call /api/acks.
    TestBed.inject(AcknowledgementsApi).list().subscribe();

    http.expectOne('/api/allocations/acknowledgements').flush([]);
  });

  it('Settings_EmailProfiles_ReadsUnderSettings', () => {
    // It used to call /api/email-settings.
    TestBed.inject(SettingsApi).emailProfiles().subscribe();

    http.expectOne('/api/settings/email').flush([]);
  });

  it('CustomFields_List_ReadsUnderAssets', () => {
    // It used to call /api/custom-fields.
    TestBed.inject(AssetsApi).categories().subscribe();

    http.expectOne('/api/assets/categories').flush([]);
  });

  it('NavBadges_ComposesThreeCallsIntoOneResult', () => {
    let badges: { openTickets: number; failedSapSyncs: number; unreadNotifications: number } | null =
      null;

    TestBed.inject(DashboardApi)
      .navBadges()
      .subscribe((value) => (badges = value));

    // There is no single badge endpoint by design: the numbers come from three
    // modules, and one route serving them all would have to know about each.
    http.expectOne('/api/reports/dashboard').flush({
      totalAssets: 12,
      allocatedAssets: 4,
      inStockAssets: 6,
      underRepairAssets: 1,
      scrappedAssets: 1,
      unmappedAssets: 8,
      openRequests: 3,
      pendingApprovals: 2,
      contractsExpiringSoon: 1,
      verifiedThisCycle: 0,
      agentsReportingToday: 0,
      staleAgents: 5,
      unregisteredDevices: 7,
    });
    http.expectOne('/api/notifications/unread-count').flush({ count: 9 });
    http.expectOne('/api/sap/summary').flush({
      pendingCount: 0,
      failedCount: 4,
      lastSuccessfulOnUtc: null,
    });

    expect(badges).not.toBeNull();
    expect(badges!.openTickets).toBe(3);
    expect(badges!.failedSapSyncs).toBe(4);
    expect(badges!.unreadNotifications).toBe(9);
  });

  it('UnreadCount_UnwrapsTheEnvelope', () => {
    let count: number | null = null;

    TestBed.inject(NotificationsApi)
      .unreadCount()
      .subscribe((value) => (count = value));

    http.expectOne('/api/notifications/unread-count').flush({ count: 6 });

    // The server wraps it in an object so the shape can grow; the badge wants a
    // number, and unwrapping it once here beats every caller reaching in.
    expect(count).toBe(6);
  });

  it('Allocations_Approve_HitsApproveNotReject', () => {
    TestBed.inject(AllocationsApi).approve(11).subscribe();

    http.expectOne('/api/allocations/requests/11/approve').flush(null);
  });

  it('Allocations_Reject_CarriesTheRemarks', () => {
    TestBed.inject(AllocationsApi).reject(11, { remarks: 'Not this quarter' }).subscribe();

    const request = http.expectOne('/api/allocations/requests/11/reject');

    expect(request.request.body).toEqual({ remarks: 'Not this quarter' });

    request.flush(null);
  });

  it.each([
    ['start' as const, '/api/requests/5/start'],
    ['hold' as const, '/api/requests/5/hold'],
    ['resolve' as const, '/api/requests/5/resolve'],
    ['close' as const, '/api/requests/5/close'],
    ['reject' as const, '/api/requests/5/reject'],
    ['reopen' as const, '/api/requests/5/reopen'],
  ])('ServiceDesk_Transition_%s_HitsItsOwnEndpoint', (move, url) => {
    // Each move is its own route because the rules differ per move. A single
    // transition(status) call would have to re-derive that on the client.
    TestBed.inject(ServiceDeskApi).transition(5, move, null).subscribe();

    http.expectOne(url).flush(null);
  });

  it('Devices_Discovered_AsksForPendingOnly', () => {
    TestBed.inject(DevicesApi).discovered(true).subscribe();

    const request = http.expectOne((candidate) => candidate.url === '/api/devices/discovered');

    expect(request.request.params.get('pendingOnly')).toBe('true');

    request.flush([]);
  });

  it('Devices_Health_ReadsTheDeviceRoot', () => {
    // It used to call /api/devices/health.
    TestBed.inject(DevicesApi).health().subscribe();

    http.expectOne('/api/devices').flush([]);
  });

  it('Assets_Scrap_SendsTheReason', () => {
    TestBed.inject(AssetsApi).scrap(3, 'Water damage').subscribe();

    const request = http.expectOne('/api/assets/3/scrap');

    // The server requires it: a scrapped asset with no stated cause is the row
    // an auditor asks about first.
    expect(request.request.body).toEqual({ reason: 'Water damage' });

    request.flush(null);
  });
});
