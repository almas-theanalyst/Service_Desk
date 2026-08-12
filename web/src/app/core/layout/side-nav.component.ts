import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { DxTreeViewModule } from 'devextreme-angular/ui/tree-view';
import type { ItemClickEvent } from 'devextreme/ui/tree_view';

import { NAV_ITEMS, type NavItem } from './nav-items';

/**
 * The module navigation. A tree because the catalogue is grouped and a flat
 * list of seventeen modules is a scroll, not a menu.
 *
 * Collapsed, the drawer shows only the group icons — so every top-level item
 * keeps an icon whether or not the label is visible.
 */
@Component({
  selector: 'ams-side-nav',
  imports: [DxTreeViewModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './side-nav.component.html',
  styleUrl: './side-nav.component.scss',
})
export class SideNavComponent {
  /** Collapsed rail vs full-width drawer — changes what the header shows. */
  readonly compact = input(false);

  /** Emitted on a leaf click so the shell can close an overlay drawer. */
  readonly navigated = output<NavItem>();

  protected readonly items = NAV_ITEMS;

  private readonly router = inject(Router);

  protected onItemClick(e: ItemClickEvent): void {
    const item = e.itemData as NavItem | undefined;
    if (!item?.path) {
      return;
    }

    void this.router.navigateByUrl(item.path);
    this.navigated.emit(item);
  }
}
