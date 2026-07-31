import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { MfaEnrollmentPage } from './mfa-enrollment-page';

const ENROLLMENT = {
  secret: 'JBSWY3DPEHPK3PXP',
  provisioningUri: 'otpauth://totp/AMS:admin?secret=JBSWY3DPEHPK3PXP&issuer=AMS',
};

const RECOVERY = { codes: ['aaaa-1111', 'bbbb-2222', 'cccc-3333'] };

function api(extra: Record<string, unknown> = {}) {
  return { identity: extra };
}

describe('MfaEnrollmentPage', () => {
  it('BeforeStarting_HasNoSecretOnScreen', async () => {
    const fixture = await render(MfaEnrollmentPage, { api: api() });

    // Nothing is generated until somebody asks: an unused secret sitting on a
    // screen is a credential nobody chose to create.
    expect(fixture.componentInstance['ready']()).toBe(false);
  });

  it('Start_FetchesTheSecretAndProvisioningUri', async () => {
    const enrollMfa = vi.fn(() => of(ENROLLMENT));

    const fixture = await render(MfaEnrollmentPage, { api: api({ enrollMfa }) });

    fixture.componentInstance['start']();
    fixture.detectChanges();
    await fixture.whenStable();

    expect(enrollMfa).toHaveBeenCalledOnce();
    expect(fixture.componentInstance['ready']()).toBe(true);
  });

  it('Start_ShowsTheSecretForTypingItInByHand', async () => {
    const fixture = await render(MfaEnrollmentPage, {
      api: api({ enrollMfa: () => of(ENROLLMENT) }),
    });

    fixture.componentInstance['start']();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // Not everybody can scan a QR code — a phone with no camera, or somebody
    // enrolling a desktop authenticator — so the secret is readable too.
    expect(text(fixture)).toContain('JBSWY3DPEHPK3PXP');
  });

  it('Confirm_WithAShortCode_RefusesBeforeCallingTheServer', async () => {
    const confirmMfa = vi.fn(() => of(RECOVERY));

    const fixture = await render(MfaEnrollmentPage, {
      api: api({ enrollMfa: () => of(ENROLLMENT), confirmMfa }),
    });

    fixture.componentInstance['start']();
    fixture.detectChanges();
    await fixture.whenStable();

    fixture.componentInstance['code'].set('123');
    fixture.componentInstance['confirm']();

    // Six digits is the whole format. Sending four wastes a round trip to be
    // told something the screen already knew.
    expect(confirmMfa).not.toHaveBeenCalled();
    expect(fixture.componentInstance['error']()).toContain('six-digit');
  });

  it('Confirm_WithACode_RevealsTheRecoveryCodes', async () => {
    const fixture = await render(MfaEnrollmentPage, {
      api: api({ enrollMfa: () => of(ENROLLMENT), confirmMfa: () => of(RECOVERY) }),
    });

    const component = fixture.componentInstance;

    component['start']();
    fixture.detectChanges();
    await fixture.whenStable();

    component['code'].set('123456');
    component['confirm']();

    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();

    // Shown once. They are stored hashed, so this is the only moment they can
    // be read — and they are the only way back in after a lost phone.
    expect(component['recoveryCodes']()).toHaveLength(3);
    expect(text(fixture)).toContain('aaaa-1111');
  });

  it('Confirm_WithAWrongCode_KeepsTheEnrolmentOpen', async () => {
    const fixture = await render(MfaEnrollmentPage, {
      api: api({
        enrollMfa: () => of(ENROLLMENT),
        confirmMfa: () => apiError(400, 'That code is not valid.'),
      }),
    });

    const component = fixture.componentInstance;

    component['start']();
    fixture.detectChanges();
    await fixture.whenStable();

    component['code'].set('000000');
    component['confirm']();

    fixture.detectChanges();
    await fixture.whenStable();

    // A clock a few seconds out produces a wrong code on the first try.
    // Restarting enrolment would hand out a different secret and invalidate
    // whatever they just scanned.
    expect(component['ready']()).toBe(true);
    expect(component['error']()).not.toBeNull();
    expect(component['busy']()).toBe(false);
  });

  it('Start_WhenTheServerRefuses_LeavesEnrolmentUnstarted', async () => {
    const fixture = await render(MfaEnrollmentPage, {
      api: api({ enrollMfa: () => apiError(409, 'MFA is already enabled.') }),
    });

    fixture.componentInstance['start']();
    fixture.detectChanges();
    await fixture.whenStable();

    // Reported through a toast rather than inline, because there is no field
    // to attach it to yet — and no half-started state is left behind.
    expect(fixture.componentInstance['ready']()).toBe(false);
    expect(fixture.componentInstance['busy']()).toBe(false);
  });
});
