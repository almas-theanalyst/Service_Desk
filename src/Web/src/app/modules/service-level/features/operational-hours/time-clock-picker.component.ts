import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';

interface ClockNumber {
  readonly value: number;
  readonly label: string;
  readonly transform: string;
}

@Component({
  selector: 'ams-time-clock-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './time-clock-picker.component.html',
  styleUrl: './time-clock-picker.component.scss',
  host: { '(document:keydown.escape)': 'close()' },
})
export class TimeClockPickerComponent {
  readonly value = input('');
  readonly disabled = input(false);
  readonly allowClear = input(false);
  readonly ariaLabel = input('Select time');
  readonly valueChange = output<string>();

  protected readonly open = signal(false);
  protected readonly stage = signal<'hour' | 'minute'>('hour');
  protected readonly selectedHour = signal(9);
  protected readonly selectedMinute = signal(0);
  protected readonly period = signal<'AM' | 'PM'>('AM');

  protected readonly hours = this.numbers(12, (value) => String(value === 0 ? 12 : value));
  protected readonly minutes = this.numbers(12, (value) => String(value * 5).padStart(2, '0'));
  protected readonly displayValue = computed(() => this.value() || 'Select time');

  protected show(): void {
    if (this.disabled()) {
      return;
    }
    this.readValue();
    this.stage.set('hour');
    this.open.set(true);
  }

  protected close(): void {
    this.open.set(false);
  }

  protected chooseHour(hour: number): void {
    this.selectedHour.set(hour === 0 ? 12 : hour);
    this.stage.set('minute');
  }

  protected chooseMinute(index: number): void {
    this.selectedMinute.set(index * 5);
  }

  protected apply(): void {
    let hour = this.selectedHour() % 12;
    if (this.period() === 'PM') {
      hour += 12;
    }
    this.valueChange.emit(`${String(hour).padStart(2, '0')}:${String(this.selectedMinute()).padStart(2, '0')}`);
    this.close();
  }

  protected clear(): void {
    this.valueChange.emit('');
    this.close();
  }

  private readValue(): void {
    const match = /^(\d{2}):(\d{2})/.exec(this.value());
    const hour24 = match === null ? 9 : Number(match[1]);
    const minute = match === null ? 0 : Number(match[2]);
    this.selectedHour.set(hour24 % 12 || 12);
    this.selectedMinute.set(Math.round(minute / 5) * 5 % 60);
    this.period.set(hour24 >= 12 ? 'PM' : 'AM');
  }

  private numbers(count: number, label: (value: number) => string): readonly ClockNumber[] {
    return Array.from({ length: count }, (_, index) => {
      const angle = index * 30;
      return { value: index, label: label(index), transform: `rotate(${angle}deg) translateY(-92px) rotate(-${angle}deg)` };
    });
  }
}
