import { readFileSync } from 'node:fs';
import { join } from 'node:path';

import { describe, expect, it } from 'vitest';

/**
 * The formatting the cell templates apply.
 *
 * A weaker guard than the rest of this suite, and worth being plain about why.
 * The templates themselves cannot be rendered here: `dx-data-grid` measures its
 * container before it creates anything, and under jsdom it never gets far enough
 * to instantiate the projected content those templates live in. Faking element
 * sizes does not change it, and neither does reaching for the template
 * directives — they do not exist until the grid builds them. Proving what these
 * cells *look like* needs a real browser.
 *
 * What can be checked without one is that the formatting decisions are still the
 * ones that were made, because each is a single string that a careless edit
 * changes silently and that no other test would notice. A currency pipe losing
 * its symbol, a date pipe gaining a time — both are one character, and both are
 * wrong in a way that is only obvious to whoever is reading the column.
 *
 * This asserts the source, not the output. It cannot tell you the cell renders;
 * it can tell you nobody quietly changed what it renders as.
 */
describe('EntityGrid cell formatting', () => {
  const source = readFileSync(
    join(process.cwd(), 'src', 'app', 'shared', 'ui', 'entity-grid.ts'),
    'utf8',
  );

  it('MoneyCarriesTheDeploymentsOwnCurrency', () => {
    // Not the browser's default. A bare number in a money column is a number
    // somebody reads as the wrong currency, and an asset register is read by
    // people who deal in one.
    expect(source).toContain("currency: 'INR'");
  });

  it('MoneyShowsNoPaise', () => {
    // Asset values run to six figures and the paise are noise. '1.0-0' is the
    // digit spec that drops them; losing it puts two decimals on every row of a
    // column people scan.
    expect(source).toContain("'1.0-0'");
  });

  it('MoneyUsesTheNarrowSymbol', () => {
    // "₹" rather than "INR". The three-letter code costs width in a column that
    // is already among the widest on the screen.
    expect(source).toContain("'symbol-narrow'");
  });

  it('DatesReadAsDaysNotTimestamps', () => {
    // The columns behind these hold dates. A format carrying a time invites
    // somebody to compare it against a timestamp, and the hour in it would be
    // an artefact of storage rather than anything that happened.
    expect(source).toContain("date: 'd MMM yyyy'");
    expect(source).not.toContain('HH:mm');
  });

  it('EveryDeclaredCellKindHasATemplate', () => {
    // The kind is chosen per column and resolved by name at runtime:
    // `'ams-' + (column.kind ?? 'text')`. A kind added to the union without a
    // matching template renders an empty cell rather than failing — the column
    // appears, the data does not, and nothing says why.
    for (const kind of [
      'text',
      'strong',
      'mono',
      'muted',
      'status',
      'priority',
      'number',
      'currency',
      'date',
    ]) {
      expect(source, kind).toContain(`'ams-${kind}'`);
    }
  });

  it('NoTemplateExistsWithoutAKindToSelectIt', () => {
    // The other direction: dead markup suggests a column type that can be asked
    // for and cannot. 'actions' is the deliberate exception — it is chosen by
    // the presence of an [actions] template rather than by a column's kind.
    const known = new Set([
      'text',
      'strong',
      'mono',
      'muted',
      'status',
      'priority',
      'number',
      'currency',
      'date',
      'actions',
    ]);

    const declared = [...source.matchAll(/let cell of 'ams-([a-z]+)'/g)].map((match) => match[1]);

    expect(declared.length).toBeGreaterThan(0);

    for (const template of declared) {
      expect(known.has(template), template).toBe(true);
    }
  });
});
