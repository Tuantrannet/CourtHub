import { Component, computed, input, output } from '@angular/core';
import { addDays, formatDay, isDate } from '../core/time';

@Component({
  selector: 'app-day-picker',
  template: `
    <div class="day-picker">
      <button type="button" class="quiet" [disabled]="atMin()" (click)="step(-1)">Hôm trước</button>
      <label>
        Ngày
        <input
          type="date"
          [value]="day()"
          [min]="min() ?? ''"
          [max]="max() ?? ''"
          (change)="choose($event)"
        />
      </label>
      <button type="button" class="quiet" [disabled]="atMax()" (click)="step(1)">Hôm sau</button>
    </div>
    <h2>{{ name() }}</h2>
  `,
})
export class DayPicker {
  readonly day = input.required<string>();
  readonly min = input<string>();
  readonly max = input<string>();
  readonly picked = output<string>();

  /** Spelled out, because the date field follows the browser's language: 01/02 can mean either day. */
  protected readonly name = computed(() => formatDay(`${this.day()}T00:00:00Z`, 'UTC'));
  protected readonly atMin = computed(() => !!this.min() && this.day() <= this.min()!);
  protected readonly atMax = computed(() => !!this.max() && this.day() >= this.max()!);

  protected step(days: number): void {
    this.picked.emit(addDays(this.day(), days));
  }

  protected choose(event: Event): void {
    const field = event.target as HTMLInputElement;
    // The field can be cleared or typed out of range; go back to the day on screen then.
    const { min, max } = { min: this.min(), max: this.max() };
    if (isDate(field.value) && !(min && field.value < min) && !(max && field.value > max))
      this.picked.emit(field.value);
    else field.value = this.day();
  }
}
