import { describe, expect, it } from 'vitest';

import { render, text } from '../../testing/render';

import { PageHeader } from './page-header';

/**
 * The title line every screen starts with.
 *
 * Shared so the count is always the same weight and the same distance from the
 * title — on twelve list screens that consistency is most of what makes them
 * read as one product. The zero rule lives here for the same reason: three of
 * the twelve had worked it out for themselves and nine had not.
 */
describe('PageHeader', () => {
  it('ShowsTheCountItWasGiven', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Assets', count: '12' } });

    expect(text(fixture)).toContain('12');
  });

  it('ShowsNothingForACountOfNone', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Assets', count: '0' } });

    // A badge reading "0" sits beside an empty state that already says there is
    // nothing, and saying it twice reads as a fault rather than a quiet day.
    expect(text(fixture)).toBe('Assets');
  });

  it('ShowsNothingForAPhrasedZero', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Service desk', count: '0 open' } });

    expect(text(fixture)).toBe('Service desk');
  });

  it('KeepsACountThatMerelyStartsWithZero', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Assets', count: '01' } });

    // Guarding the digit, not the character. A zero-padded count is still a
    // count of something.
    expect(text(fixture)).toContain('01');
  });

  it('ShowsTheTitleAloneWhenGivenNoCount', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Reports' } });

    expect(text(fixture)).toBe('Reports');
  });

  it('KeepsAPhrasedCountThatIsNotZero', async () => {
    const fixture = await render(PageHeader, { inputs: { title: 'Verification', count: '3 open' } });

    expect(text(fixture)).toContain('3 open');
  });
});
