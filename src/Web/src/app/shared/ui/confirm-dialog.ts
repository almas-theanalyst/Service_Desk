import { ChangeDetectionStrategy, Component, input, model, output } from '@angular/core';
import { DxButtonModule, DxPopupModule } from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

/**
 * "Are you sure", for the four actions that cannot be undone: scrapping an
 * asset, rejecting a request, revoking access, retiring a custom field.
 *
 * Deliberately not used for anything reversible. A confirmation on every action
 * trains the user to dismiss confirmations, which is how the one that mattered
 * gets dismissed too.
 *
 * The dialog states what will happen rather than asking a yes/no question, and
 * the confirming button is labelled with the verb — "Scrap asset", not "OK" —
 * so the last thing read before committing is the thing being committed.
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'ams-confirm-dialog',
  imports: [DxButtonModule, DxPopupModule, DxTemplateModule],
  template: `
    <dx-popup
      [visible]="visible()"
      (visibleChange)="visible.set($event)"
      [title]="title()"
      [width]="380"
      [height]="'auto'"
      [showCloseButton]="true"
      [dragEnabled]="false"
      [hideOnOutsideClick]="true"
    >
      <div *dxTemplate="let data of 'content'" class="body">
        <p class="message">{{ message() }}</p>

        <div class="actions">
          <dx-button stylingMode="outlined" text="Cancel" (onClick)="visible.set(false)" />
          <dx-button
            stylingMode="contained"
            type="default"
            [text]="confirmLabel()"
            (onClick)="confirm()"
          />
        </div>
      </div>
    </dx-popup>
  `,
  styles: `
    .body {
      display: flex;
      flex-direction: column;
      gap: 1.125rem;
    }

    .message {
      margin: 0;
      font-size: 0.8125rem;
      line-height: 1.55;
      color: var(--ams-ink-soft);
    }

    .actions {
      display: flex;
      justify-content: flex-end;
      gap: 0.5rem;
    }
  `,
})
export class ConfirmDialog {
  readonly visible = model(false);

  readonly title = input.required<string>();

  readonly message = input.required<string>();

  readonly confirmLabel = input('Confirm');

  readonly confirmed = output<void>();

  protected confirm(): void {
    this.visible.set(false);
    this.confirmed.emit();
  }
}
