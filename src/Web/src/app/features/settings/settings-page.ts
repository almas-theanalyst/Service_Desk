import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { DxButtonModule, DxRadioGroupModule, DxTextBoxModule } from 'devextreme-angular';
import { DxTemplateModule } from 'devextreme-angular/core';

import { SettingsApi } from '../../core/api/api.contracts';
import { RefreshBus } from '../../core/ui/refresh-bus';
import { ToastService } from '../../core/ui/toast.service';

/**
 * The two settings an administrator touches rarely but cannot do without.
 *
 * One SMTP profile is the default at a time — the radio group enforces that by
 * construction, which is a property a checkbox per row cannot give you without
 * extra code to un-check the rest. "Send test email" sends through whichever
 * profile is currently default, so pressing it is how you find out the
 * credentials are wrong before a contract-expiry reminder silently fails to
 * send.
 *
 * Request categories are chips, not a grid, because the only two operations
 * that ever happen to one are "add" and "remove" — a full register would be a
 * grid pretending to be a list.
 */
@Component({
  selector: 'ams-settings-page',
  imports: [DxButtonModule, DxRadioGroupModule, DxTemplateModule, DxTextBoxModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1 class="title ams-display">Settings</h1>

    <div class="cards">
      <section class="card">
        <header class="card__head">
          <span class="card__title ams-display">SMTP profiles</span>
          <dx-button
            stylingMode="text"
            text="Send test email"
            [disabled]="sendingTest()"
            (onClick)="sendTestEmail()"
          />
        </header>

        <dx-radio-group
          [items]="profileItems()"
          valueExpr="id"
          layout="vertical"
          [value]="$any(defaultId())"
          (valueChange)="setDefault($any($event))"
          itemTemplate="profile"
        >
          <div *dxTemplate="let profile of 'profile'" class="profile">
            <span class="profile__body">
              <span class="profile__name">{{ profile.profileName }}</span>
              <span class="profile__detail">{{ profile.host }} · {{ profile.fromAddress }}</span>
            </span>
            @if (profile.id === defaultId()) {
              <span class="default-chip">DEFAULT</span>
            }
          </div>
        </dx-radio-group>

        <p class="footnote">
          Passwords stored encrypted. Reminder emails: 60 / 30 / 15 / 7 days before contract
          expiry.
        </p>
      </section>

      <section class="card">
        <span class="card__title ams-display">Request categories</span>

        <div class="add-row">
          <dx-text-box
            class="add-row__input"
            [value]="newCategory()"
            (valueChange)="newCategory.set($event)"
            valueChangeEvent="input"
            placeholder="New category…"
          />
          <dx-button
            type="default"
            stylingMode="contained"
            text="Add"
            [disabled]="!newCategory().trim()"
            (onClick)="addCategory()"
          />
        </div>

        <div class="chips">
          @for (category of categories(); track category.id) {
            <span class="chip">
              {{ category.categoryName }}
              <dx-button
                class="chip__remove"
                stylingMode="text"
                icon="close"
                [hint]="'Remove ' + category.categoryName"
                (onClick)="removeCategory(category.id)"
              />
            </span>
          }
        </div>
      </section>
    </div>
  `,
  styles: `
    .title {
      margin: 0 0 0.875rem;
      font-size: 1.375rem;
    }

    .cards {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(21.25rem, 1fr));
      gap: 0.875rem;
      max-width: 53.75rem;
    }

    .card {
      background: var(--ams-surface);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-radius);
      padding: 1.125rem 1.25rem;
    }

    .card__head {
      display: flex;
      align-items: baseline;
      justify-content: space-between;
      margin-bottom: 0.625rem;
    }

    .card__title {
      font-size: 0.875rem;
      display: block;
      margin-bottom: 0.625rem;
    }

    .card__head .card__title {
      margin-bottom: 0;
    }

    .profile {
      display: flex;
      align-items: center;
      gap: 0.6875rem;
      padding: 0.4375rem 0;
    }

    .profile__body {
      flex: 1;
      min-width: 0;
      display: flex;
      flex-direction: column;
    }

    .profile__name {
      font-size: 0.78125rem;
      font-weight: 600;
      color: var(--ams-ink);
    }

    .profile__detail {
      font-size: 0.6875rem;
      color: var(--ams-muted);
    }

    .default-chip {
      font-size: 0.625rem;
      font-weight: 700;
      color: var(--ams-brand);
      background: var(--ams-brand-wash);
      padding: 0.125rem 0.5625rem;
      border-radius: var(--ams-pill);
      flex: none;
    }

    .footnote {
      margin: 0.625rem 0 0;
      font-size: 0.6875rem;
      color: var(--ams-muted);
      line-height: 1.5;
    }

    .add-row {
      display: flex;
      gap: 0.4375rem;
      margin-bottom: 0.625rem;
    }

    .add-row__input {
      flex: 1;
    }

    .chips {
      display: flex;
      gap: 0.4375rem;
      flex-wrap: wrap;
    }

    .chip {
      display: inline-flex;
      align-items: center;
      gap: 0.4375rem;
      padding: 0.375rem 0.4375rem 0.375rem 0.8125rem;
      font-size: 0.75rem;
      font-weight: 500;
      color: var(--ams-ink-soft);
      background: var(--ams-page);
      border: 0.0625rem solid var(--ams-line);
      border-radius: var(--ams-pill);
    }

    /* Sized down from the default dx-button footprint to sit inline in a chip —
       layout and spacing only, the widget itself is untouched. */
    ::ng-deep .chip__remove.dx-button {
      width: 1rem;
      height: 1rem;
      min-width: 0;
      border-radius: var(--ams-pill);
    }

    ::ng-deep .chip__remove .dx-icon {
      font-size: 0.6875rem;
      color: var(--ams-faint);
    }

    ::ng-deep .chip__remove:hover .dx-icon {
      color: var(--ams-brand);
    }
  `,
})
export class SettingsPage {
  private readonly settings = inject(SettingsApi);
  private readonly refresh = inject(RefreshBus);
  private readonly toast = inject(ToastService);

  protected readonly newCategory = signal('');

  protected readonly sendingTest = signal(false);

  private readonly profiles = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.settings.smtpProfiles(),
  });

  private readonly categoriesResource = rxResource({
    params: () => this.refresh.version(),
    stream: () => this.settings.requestCategories(),
  });

  /** Mutable copy: `dx-radio-group` types `items` as `any[]`, the client returns readonly. */
  protected readonly profileItems = computed(() => [...(this.profiles.value() ?? [])]);

  protected readonly defaultId = computed(
    () => this.profiles.value()?.find((profile) => profile.isDefault)?.id ?? null,
  );

  protected readonly categories = computed(() => this.categoriesResource.value() ?? []);

  protected setDefault(profileId: number): void {
    if (profileId === this.defaultId()) {
      return;
    }

    this.settings.setDefaultSmtpProfile(profileId).subscribe({
      next: () => {
        this.toast.success('Default SMTP profile updated.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The default profile could not be changed.'),
    });
  }

  protected sendTestEmail(): void {
    this.sendingTest.set(true);

    this.settings.sendTestEmail().subscribe({
      next: () => {
        this.sendingTest.set(false);
        this.toast.success('Test email sent.');
      },
      error: (error: unknown) => {
        this.sendingTest.set(false);
        this.toast.failure(error, 'The test email could not be sent.');
      },
    });
  }

  protected addCategory(): void {
    const name = this.newCategory().trim();

    if (!name) {
      return;
    }

    this.settings.addRequestCategory(name).subscribe({
      next: () => {
        this.newCategory.set('');
        this.toast.success(`"${name}" added.`);
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The category could not be added.'),
    });
  }

  protected removeCategory(categoryId: number): void {
    this.settings.removeRequestCategory(categoryId).subscribe({
      next: () => {
        this.toast.success('Category removed.');
        this.refresh.bump();
      },
      error: (error: unknown) => this.toast.failure(error, 'The category could not be removed.'),
    });
  }
}
