import { signal } from '@angular/core';
import { Observable, Subscription } from 'rxjs';
import { errorMessage } from './errors';

/** State of one piece of data on a page. A new load cancels the previous one, so a late answer cannot win. */
export class Loader<T> {
  readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  readonly value = signal<T | null>(null);
  readonly error = signal('');
  private running?: Subscription;

  /** With `keep`, the current data stays on screen until the new data arrives. */
  load(request: Observable<T>, keep = false): void {
    this.cancel();
    if (!keep || this.value() === null) {
      this.value.set(null);
      this.state.set('loading');
    }
    this.running = request.subscribe({
      next: (value) => {
        this.value.set(value);
        this.state.set('ready');
      },
      error: (error: unknown) => {
        this.value.set(null);
        this.error.set(errorMessage(error));
        this.state.set('error');
      },
    });
  }

  cancel(): void {
    this.running?.unsubscribe();
  }
}
