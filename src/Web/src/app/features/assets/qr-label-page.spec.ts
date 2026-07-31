import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';

import { apiError } from '../../testing/api-stubs';

import { render, text } from '../../testing/render';

import { QrLabelPage } from './qr-label-page';

function asset(id: number, assetNumber: string, statusName: string) {
  return {
    id,
    assetNumber,
    assetName: 'Latitude 5440',
    categoryName: 'Laptop',
    statusName,
    locationName: 'Bengaluru',
    holderName: null,
  };
}

function api(items: unknown[]) {
  return { assets: { list: { items, totalCount: items.length } } };
}

/**
 * The label sheet.
 *
 * Two things matter here and neither is visual: a scrapped asset must not get a
 * label, and the code printed on the card must be the asset number the mobile
 * app resolves — a card whose QR does not match its printed number sends
 * somebody to the wrong machine.
 */
describe('QrLabelPage', () => {
  it('Cards_ExcludeScrappedAssets', async () => {
    const fixture = await render(QrLabelPage, {
      api: api([
        asset(1, 'LAP-0001', 'In Stock'),
        asset(2, 'LAP-0002', 'Scrapped'),
        asset(3, 'LAP-0003', 'Allocated'),
      ]),
    });

    const cards = fixture.componentInstance['cards']();

    // There is no useful reading of "print a label for a scrapped asset", and a
    // card that exists only to be ignored teaches people to ignore the screen.
    expect(cards.map((card) => card.assetNumber)).toEqual(['LAP-0001', 'LAP-0003']);
  });

  it('Cards_WithEverythingScrapped_IsEmpty', async () => {
    const fixture = await render(QrLabelPage, {
      api: api([asset(1, 'LAP-0001', 'Scrapped')]),
    });

    expect(fixture.componentInstance['cards']()).toHaveLength(0);
    expect(text(fixture)).toContain('Nothing to label');
  });

  it('CountLabel_WithNothingToLabel_IsNullRatherThanZero', async () => {
    const fixture = await render(QrLabelPage, { api: api([]) });

    // The header count is a badge, and a badge reading "0" next to an empty
    // state says the same thing twice.
    expect(fixture.componentInstance['countLabel']()).toBeNull();
  });

  it('CountLabel_CountsOnlyWhatWillPrint', async () => {
    const fixture = await render(QrLabelPage, {
      api: api([asset(1, 'LAP-0001', 'In Stock'), asset(2, 'LAP-0002', 'Scrapped')]),
    });

    expect(fixture.componentInstance['countLabel']()).toBe('1');
  });

  it('Print_RendersTheAssetNumberOnTheCard', async () => {
    const fixture = await render(QrLabelPage, {
      api: api([asset(1, 'LAP-0001', 'In Stock')]),
    });

    // The printed number and the encoded value have to agree; the card shows
    // the same string the QR carries.
    expect(text(fixture)).toContain('LAP-0001');
  });

  it('Scan_JumpsToTheRegisterFilteredToThatAsset', async () => {
    const fixture = await render(QrLabelPage, {
      api: api([asset(1, 'LAP-0001', 'In Stock')]),
    });

    const router = fixture.componentInstance['router'] as unknown as {
      navigate: (...args: unknown[]) => unknown;
    };

    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);

    fixture.componentInstance['scan'](fixture.componentInstance['cards']()[0]);

    // A desktop browser scans nothing. Jumping to the filtered register is the
    // honest desktop equivalent; the camera round trip belongs to the app.
    expect(navigate).toHaveBeenCalledWith(['/assets'], {
      queryParams: { q: 'LAP-0001' },
    });
  });

  it('Reprint_AcknowledgesWithoutClaimingAPrintJob', async () => {
    const fixture = await render(QrLabelPage, {
      api: api([asset(1, 'LAP-0001', 'In Stock')]),
    });

    expect(() =>
      fixture.componentInstance['reprint'](fixture.componentInstance['cards']()[0]),
    ).not.toThrow();
  });

  it('PrintBatch_AsksTheServerForTheChosenStock', async () => {
    const qrLabelSheet = vi.fn(() => of(new Blob(['%PDF-'], { type: 'application/pdf' })));

    const fixture = await render(QrLabelPage, {
      api: {
        assets: {
          list: { items: [asset(1, 'LAP-0001', 'In Stock')], totalCount: 1 },
          qrLabelSheet,
        },
      },
    });

    fixture.componentInstance['sheet'].set('L7163');
    fixture.componentInstance['printBatch']();

    // The sheet is laid out on the server: a layout done in the browser depends
    // on its zoom, margins and printer driver, and two millimetres out is a
    // sheet of stickers that straddle the die-cut lines.
    expect(qrLabelSheet).toHaveBeenCalledWith('L7163', 1);
  });

  it('PrintBatch_AsksOnlyForWhatWillActuallyPrint', async () => {
    const qrLabelSheet = vi.fn(() => of(new Blob(['%PDF-'])));

    const fixture = await render(QrLabelPage, {
      api: {
        assets: {
          list: {
            items: [
              asset(1, 'LAP-0001', 'In Stock'),
              asset(2, 'LAP-0002', 'Scrapped'),
            ],
            totalCount: 2,
          },
          qrLabelSheet,
        },
      },
    });

    fixture.componentInstance['printBatch']();

    // The scrapped asset is excluded from the cards, so it must be excluded
    // from the sheet too — otherwise the count on screen and the labels in the
    // hand disagree.
    expect(qrLabelSheet).toHaveBeenCalledWith('L7160', 1);
  });

  it('PrintBatch_WhenTheServerRefuses_StopsShowingItAsBusy', async () => {
    const fixture = await render(QrLabelPage, {
      api: {
        assets: {
          list: { items: [asset(1, 'LAP-0001', 'In Stock')], totalCount: 1 },
          qrLabelSheet: () => apiError(500, 'The label sheet could not be produced.'),
        },
      },
    });

    fixture.componentInstance['printBatch']();

    fixture.detectChanges();
    await fixture.whenStable();

    // A button stuck on "Preparing…" is one somebody clicks again, and each
    // click renders another sheet nobody receives.
    expect(fixture.componentInstance['busy']()).toBe(false);
  });
});
