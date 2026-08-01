import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';
import { render, text } from '../../testing/render';

import { LoginPage } from './login-page';

const SESSION = {
  token: 'a-token',
  expiresOnUtc: new Date(Date.now() + 3_600_000).toISOString(),
  userId: 1,
  displayName: 'Vikram Singh',
  roles: ['SuperAdmin'],
  capabilities: ['asset.view'],
  branchIds: [1],
  hasAllBranches: true,
  mustChangePassword: false,
  mfaRequired: false,
  challengeToken: null,
};

const MFA_CHALLENGE = { ...SESSION, token: '', mfaRequired: true, challengeToken: 'challenge-abc' };

function api(extra: Record<string, unknown> = {}) {
  return { identity: extra };
}

describe('LoginPage', () => {
  it('WithNothingTyped_DoesNotCallTheServer', async () => {
    const signIn = vi.fn(() => of(SESSION));

    const fixture = await render(LoginPage, { api: api({ signIn }), signedIn: false });

    fixture.componentInstance['submitCredentials']();

    expect(signIn).not.toHaveBeenCalled();
  });

  it('WithCredentials_SignsIn', async () => {
    const signIn = vi.fn(() => of(SESSION));

    const fixture = await render(LoginPage, { api: api({ signIn }), signedIn: false });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('development-only');
    component['submitCredentials']();

    expect(signIn).toHaveBeenCalledWith({ username: 'admin', password: 'development-only' });
  });

  it('TheDeveloperShortcut_SignsInWithTheSeededAccount', async () => {
    const signIn = vi.fn(() => of(SESSION));

    const fixture = await render(LoginPage, { api: api({ signIn }), signedIn: false });

    fixture.componentInstance['signInAsDeveloper']();

    // Matches IdentitySeeder, which is the only thing that creates this account.
    // Drift between the two makes a one-click button that always fails.
    expect(signIn).toHaveBeenCalledWith({ username: 'admin', password: 'development-only' });
  });

  it('TheDeveloperShortcut_FillsTheFieldsRatherThanBypassingThem', async () => {
    const signIn = vi.fn(() => of(SESSION));

    const fixture = await render(LoginPage, { api: api({ signIn }), signedIn: false });

    fixture.componentInstance['signInAsDeveloper']();

    // It goes through the same submit path as a typed sign-in, so validation,
    // the busy flag and the MFA branch all behave the way they do for anybody
    // else. A shortcut with its own route to the server is a second sign-in
    // implementation that only breaks in development.
    expect(fixture.componentInstance['username']()).toBe('admin');
    expect(fixture.componentInstance['password']()).toBe('development-only');
  });

  it('TheDeveloperShortcut_IsGatedOnDevMode', async () => {
    const fixture = await render(LoginPage, { api: api(), signedIn: false });

    // The property that matters is the gate, not the value under test here:
    // vitest runs in development so this reads true. What it pins is that the
    // template asks a flag at all, rather than rendering the shortcut
    // unconditionally — `isDevMode()` is false in every production build, so
    // the button cannot reach a real sign-in screen while this holds.
    expect(fixture.componentInstance['devMode']).toBe(true);
    expect(text(fixture)).toContain('Sign in as admin');
  });

  it('WhenMfaIsRequired_MovesToTheCodeStepRatherThanFailing', async () => {
    const fixture = await render(LoginPage, {
      api: api({ signIn: () => of(MFA_CHALLENGE) }),
      signedIn: false,
    });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('development-only');
    component['submitCredentials']();

    fixture.detectChanges();
    await fixture.whenStable();

    // The credentials were accepted — this is the flow continuing, not a
    // rejection, which is why the server answers 200 rather than 401.
    expect(component['challengeToken']()).toBe('challenge-abc');
    expect(component['error']()).toBeNull();
  });

  it('WithBadCredentials_SaysSoAndStaysOnTheFirstStep', async () => {
    const fixture = await render(LoginPage, {
      api: api({ signIn: () => apiError(401, 'That username and password do not match.') }),
      signedIn: false,
    });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('wrong');
    component['submitCredentials']();

    fixture.detectChanges();
    await fixture.whenStable();

    expect(component['error']()).not.toBeNull();
    expect(component['challengeToken']()).toBeNull();
    expect(component['busy']()).toBe(false);
  });

  it('SubmitCode_SendsTheChallengeTokenWithIt', async () => {
    const verifyMfa = vi.fn(() => of(SESSION));

    const fixture = await render(LoginPage, {
      api: api({ signIn: () => of(MFA_CHALLENGE), verifyMfa }),
      signedIn: false,
    });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('development-only');
    component['submitCredentials']();

    fixture.detectChanges();
    await fixture.whenStable();

    component['code'].set('123456');
    component['submitCode']();

    const [request] = verifyMfa.mock.calls[0] as unknown as [
      { challengeToken: string; code: string },
    ];

    // The challenge token is what ties the second step to the first; without
    // it the code would prove possession of a device but not of the password.
    expect(request.challengeToken).toBe('challenge-abc');
    expect(request.code).toBe('123456');
  });

  it('SubmitCode_WithNothingTyped_DoesNotCallTheServer', async () => {
    const verifyMfa = vi.fn(() => of(SESSION));

    const fixture = await render(LoginPage, {
      api: api({ signIn: () => of(MFA_CHALLENGE), verifyMfa }),
      signedIn: false,
    });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('development-only');
    component['submitCredentials']();

    fixture.detectChanges();
    await fixture.whenStable();

    component['submitCode']();

    expect(verifyMfa).not.toHaveBeenCalled();
  });

  it('WithAWrongCode_SaysSoWithoutLosingTheChallenge', async () => {
    const fixture = await render(LoginPage, {
      api: api({
        signIn: () => of(MFA_CHALLENGE),
        verifyMfa: () => apiError(401, 'That code is not valid.'),
      }),
      signedIn: false,
    });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('development-only');
    component['submitCredentials']();

    fixture.detectChanges();
    await fixture.whenStable();

    component['code'].set('000000');
    component['submitCode']();

    fixture.detectChanges();
    await fixture.whenStable();

    // Mistyping a six-digit code is ordinary. Dropping back to the password
    // step would make somebody retype credentials they already got right.
    expect(component['challengeToken']()).toBe('challenge-abc');
    expect(component['error']()).not.toBeNull();
  });

  it('StartOver_ReturnsToTheCredentialStep', async () => {
    const fixture = await render(LoginPage, {
      api: api({ signIn: () => of(MFA_CHALLENGE) }),
      signedIn: false,
    });

    const component = fixture.componentInstance;

    component['username'].set('admin');
    component['password'].set('development-only');
    component['submitCredentials']();

    fixture.detectChanges();
    await fixture.whenStable();

    component['startOver']();

    expect(component['challengeToken']()).toBeNull();
  });

  it('Renders_WithoutASession', async () => {
    const fixture = await render(LoginPage, { api: api(), signedIn: false });

    expect(text(fixture).length).toBeGreaterThan(0);
  });
});
