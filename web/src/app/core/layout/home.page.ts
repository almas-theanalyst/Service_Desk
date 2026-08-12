import { ChangeDetectionStrategy, Component } from '@angular/core';

/// Temporary landing page. It exists so the shell renders something before
/// core/layout/ has a nav, and it is replaced the moment the first module
/// route lands (docs/04 §1: the shell knows only routes and capabilities).
@Component({
  selector: 'ams-home',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <main class="home">
      <img src="fujitec-logo.png" alt="Fujitec" width="240" />
      <h1>Asset Management System</h1>
      <p>No modules are wired up yet.</p>
    </main>
  `,
  styles: `
    .home {
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: 0.5rem;
      min-height: 100vh;
      font-family: system-ui, sans-serif;
      color: #333;
    }

    h1 {
      margin: 1.5rem 0 0;
      font-size: 1.5rem;
      font-weight: 600;
      color: var(--ams-brand);
    }

    p {
      margin: 0;
      color: #6b6b6b;
    }
  `,
})
export class HomePage {}
