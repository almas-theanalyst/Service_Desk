import { describe, expect, it } from 'vitest';

import { Capabilities } from '../auth/capabilities';

import { NAV_ITEMS } from './nav-items';

/**
 * The side navigation.
 *
 * Three items once carried a badge belonging to another module — Movements
 * showed the unregistered-device count, Transfers and Acknowledgements both
 * showed pending allocations. Every number rendered was real; none of them
 * counted what the label said, which is the kind of wrong that gets acted on
 * rather than noticed.
 */
describe('NAV_ITEMS', () => {
  it('BadgeKeys_OnlyAppearOnTheModuleThatOwnsThem', () => {
    const badged = NAV_ITEMS.filter((item) => item.badge !== undefined).map((item) => [
      item.path,
      item.badge,
    ]);

    // Each pair is a badge whose count genuinely describes that screen's work.
    // Anything else belongs on no item at all.
    expect(badged).toEqual([
      ['/allocations', 'pendingAllocations'],
      ['/service-desk', 'openTickets'],
      ['/contracts', 'expiringContracts'],
      ['/devices', 'deviceAlerts'],
      ['/sap-sync', 'failedSapSyncs'],
      ['/notifications', 'unreadNotifications'],
    ]);
  });

  it('Capabilities_AllExistInTheVocabulary', () => {
    const known = new Set<string>(Object.values(Capabilities));

    for (const item of NAV_ITEMS) {
      if (item.capability !== null) {
        // A typo here hides the item from everybody, permanently and silently.
        expect(known.has(item.capability), `${item.text} needs ${item.capability}`).toBe(true);
      }
    }
  });

  it('Paths_AreUniqueAndRooted', () => {
    const paths = NAV_ITEMS.map((item) => item.path);

    expect(new Set(paths).size).toBe(paths.length);

    for (const path of paths) {
      expect(path.startsWith('/')).toBe(true);
    }
  });

  it('Items_AllHaveTextAndAnIcon', () => {
    for (const item of NAV_ITEMS) {
      expect(item.text.trim().length).toBeGreaterThan(0);
      expect(item.icon.trim().length).toBeGreaterThan(0);
    }
  });
});
