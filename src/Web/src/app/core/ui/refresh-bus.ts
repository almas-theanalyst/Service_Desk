import { Injectable, signal } from '@angular/core';

/**
 * A version counter every cross-screen read depends on.
 *
 * Approving an allocation changes the Allocations grid, the asset's status, the
 * dashboard's counters and the nav badge beside three other screens. Having each
 * of those poll would be wasteful, and having the mutating screen know about the
 * other four would put the shell's concerns inside a dialog.
 *
 * So: a mutation bumps the version, and anything whose correctness depends on
 * server state reads `version()` inside its resource params. That is one line
 * per reader and no knowledge of who writes.
 */
@Injectable({ providedIn: 'root' })
export class RefreshBus {
  private readonly counter = signal(0);

  readonly version = this.counter.asReadonly();

  bump(): void {
    this.counter.update((value) => value + 1);
  }
}
