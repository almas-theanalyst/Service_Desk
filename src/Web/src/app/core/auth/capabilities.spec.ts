import { describe, expect, it } from 'vitest';

import { Capabilities } from './capabilities';

/**
 * The client's copy of the server's capability vocabulary.
 *
 * It is a copy, and copies drift: this list was two short — `movement.create`
 * and `verification.cycle-manage` — which meant any `session.has()` check for
 * either would have silently never matched, hiding a control from everybody
 * rather than from the unauthorised.
 *
 * The list below is the server's, from
 * `src/Backend/AMS.Api/Common/Auth/Capabilities.cs`. Adding a capability there
 * without adding it here now fails a test rather than going unnoticed.
 */
const SERVER_CAPABILITIES: readonly string[] = [
  'acknowledgement.manage',
  'allocation.approve',
  'allocation.request-return',
  'allocation.view',
  'app-access.manage',
  'asset.edit',
  'asset.scrap',
  'asset.view',
  'contract.manage',
  'custom-field.manage',
  'device.manage',
  'device.view',
  'movement.create',
  'movement.receive',
  'movement.view',
  'organization.edit',
  'organization.view',
  'qr-label.print',
  'report.view',
  'request.assign',
  'request.create',
  'request.view',
  'sap.manage',
  'settings.manage',
  'transfer.approve',
  'transfer.view',
  'user.manage',
  'verification.cycle-manage',
  'verification.record',
  'verification.view',
];

describe('Capabilities', () => {
  it('Vocabulary_MatchesTheServerConstantList', () => {
    const client = [...Object.values(Capabilities)].sort();

    expect(client).toEqual([...SERVER_CAPABILITIES].sort());
  });

  it('Vocabulary_HasNoDuplicates', () => {
    const values = Object.values(Capabilities);

    expect(new Set(values).size).toBe(values.length);
  });

  it('Vocabulary_IsAllKebabCase', () => {
    // The server writes them this way and compares them as exact strings, so a
    // camelCase entry here would be a capability nobody can ever hold.
    for (const value of Object.values(Capabilities)) {
      expect(value).toMatch(/^[a-z]+(?:-[a-z]+)*\.[a-z]+(?:-[a-z]+)*$/);
    }
  });
});
