import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { beforeEach, describe, expect, it } from 'vitest';

import { ToastService } from './toast.service';

/**
 * What a user is told when something fails.
 *
 * The server goes to some trouble over these messages — "Asset number
 * LAP-2026-0184 is already in use", "That subcategory does not belong to the
 * chosen category" — and each one is the difference between a person fixing
 * their input and a person filing a ticket. Losing them to a generic fallback
 * wastes the whole effort.
 */
describe('ToastService', () => {
  let toast: ToastService;

  beforeEach(() => {
    TestBed.resetTestingModule();
    toast = TestBed.inject(ToastService);
  });

  it('Success_ShowsTheText', () => {
    toast.success('Saved');

    expect(toast.message()?.text).toBe('Saved');
    expect(toast.message()?.kind).toBe('success');
  });

  it('Failure_WithProblemDetails_ShowsTheServersOwnMessage', () => {
    // This is the shape ASP.NET returns for every refusal in this system.
    const response = new HttpErrorResponse({
      status: 409,
      error: { title: 'Conflict', detail: 'Asset number LAP-2026-0184 is already in use.' },
    });

    toast.failure(response, 'The asset could not be created.');

    expect(toast.message()?.text).toBe('Asset number LAP-2026-0184 is already in use.');
  });

  it('Failure_WithOnlyATitle_ShowsTheTitle', () => {
    const response = new HttpErrorResponse({
      status: 400,
      error: { title: 'A subject is required.' },
    });

    toast.failure(response, 'The ticket could not be raised.');

    expect(toast.message()?.text).toBe('A subject is required.');
  });

  it('Failure_WithAPlainError_ShowsItsMessage', () => {
    toast.failure(new Error('Network down'), 'Could not save.');

    expect(toast.message()?.text).toBe('Network down');
  });

  it('Failure_WithNothingUseful_ShowsTheFallback', () => {
    // A 500 with an empty body says nothing a user can act on, so the caller's
    // wording is better than "Http failure response for /api/assets: 500".
    const response = new HttpErrorResponse({ status: 500, error: null });

    toast.failure(response, 'The asset could not be created.');

    expect(toast.message()?.text).toBe('The asset could not be created.');
  });

  it('Failure_WithAStringBody_ShowsIt', () => {
    const response = new HttpErrorResponse({ status: 400, error: 'Name is required.' });

    toast.failure(response, 'Could not save.');

    expect(toast.message()?.text).toBe('Name is required.');
  });

  it('Failure_MarksTheMessageAsAnError', () => {
    toast.failure(new Error('Boom'), 'Could not save.');

    expect(toast.message()?.kind).toBe('error');
  });

  it('Dismiss_ClearsTheMessage', () => {
    toast.success('Saved');
    toast.dismiss();

    expect(toast.message()).toBeNull();
  });

  it('Success_AfterFailure_ReplacesIt', () => {
    toast.failure(new Error('Boom'), 'Could not save.');
    toast.success('Saved');

    // One at a time: a success stacked under a stale error reads as both
    // having happened.
    expect(toast.message()?.kind).toBe('success');
  });
});
