import {
  Component,
  computed,
  Directive,
  ElementRef,
  Injectable,
  inject,
  signal,
  AfterViewInit,
  OnDestroy,
  viewChild,
  input,
} from '@angular/core';

// Angular port of shadcn/ui's New York field slots. Keep native form accessors.
@Directive({ selector: 'input, select, textarea, button', host: { '[attr.data-slot]': 'slot' } })
export class Control {
  private readonly el = inject(ElementRef<HTMLElement>).nativeElement;
  readonly slot = this.el.matches('input[type=checkbox]')
    ? 'checkbox'
    : this.el.matches('select')
      ? 'select-trigger'
      : this.el.localName;
}

type Request = {
  title: string;
  reason?: boolean;
  field?: HTMLInputElement;
  finish: (result: string | null) => void;
};
@Injectable({ providedIn: 'root' })
export class Dialogs {
  readonly current = signal<Request | null>(null);
  readonly requests = computed(() => {
    const active = this.current();
    return active ? [active] : [];
  });
  open(title: string, reason = false, field?: HTMLInputElement) {
    return new Promise<string | null>((resolve) => {
      if (this.current()) {
        resolve(null);
        return;
      }
      this.current.set({
        title,
        reason,
        field,
        finish: (result) => {
          this.current.set(null);
          resolve(result);
        },
      });
    });
  }
}

@Directive({ selector: 'dialog[sgModal]' })
export class Modal implements AfterViewInit, OnDestroy {
  private el = inject(ElementRef<HTMLDialogElement>).nativeElement;
  ngAfterViewInit() {
    this.el.showModal();
  }
  ngOnDestroy() {
    this.el.close();
  }
}

@Component({
  selector: 'sg-picker',
  template: `<ng-content /><button
      type="button"
      data-slot="picker-trigger"
      aria-haspopup="dialog"
      [attr.aria-label]="time ? 'Choose time' : 'Choose date'"
      (click)="pick()"
    >
      <img alt="" [src]="time ? '/icons/clock-3.svg' : '/icons/calendar-days.svg'" />
    </button>`,
  host: { '(keydown.alt.arrowdown)': 'pick($event)' },
})
export class Picker {
  private host = inject(ElementRef<HTMLElement>).nativeElement;
  private dialogs = inject(Dialogs);
  get time() {
    return this.host.querySelector('input')?.type === 'time';
  }
  async pick(event?: Event) {
    event?.preventDefault();
    const field = this.host.querySelector('input')!;
    if (field.matches(':disabled') || field.readOnly) return;
    const title =
      field.getAttribute('aria-label') || field.labels?.[0]?.textContent?.trim() || 'Select date';
    const value = await this.dialogs.open(title, false, field);
    if (value === null || !field.isConnected || field.matches(':disabled') || field.value === value)
      return;
    field.value = value;
    field.dispatchEvent(new Event('input', { bubbles: true }));
    field.dispatchEvent(new Event('change', { bubbles: true }));
  }
}

export const pad = (n: number) => String(n).padStart(2, '0');
export function localDay(date: Date) {
  return [
    String(date.getFullYear()).padStart(4, '0'),
    pad(date.getMonth() + 1),
    pad(date.getDate()),
  ].join('-');
}
export function moveMonth(date: Date, delta: number) {
  const next = new Date(date);
  next.setDate(1);
  next.setMonth(next.getMonth() + delta);
  const last = new Date(next);
  last.setMonth(last.getMonth() + 1, 0);
  next.setDate(Math.min(date.getDate(), last.getDate()));
  return next;
}
@Component({
  selector: 'sg-dialog',
  imports: [Modal, Control],
  templateUrl: './dialog.html',
})
export class DialogPanel {
  readonly request = input.required<Request>();
  readonly panel = viewChild.required<ElementRef<HTMLDialogElement>>('panel');
  readonly today = localDay(new Date());
  readonly reason = signal('');
  readonly selected = signal('');
  readonly cursor = signal(new Date());
  readonly clock = signal('00:00');
  readonly weekdays = ['Mo', 'Tu', 'We', 'Th', 'Fr', 'Sa', 'Su'];
  readonly months = Array.from({ length: 12 }, (_, i) =>
    new Date(2026, i, 1).toLocaleString('en-IN', { month: 'long' }),
  );
  readonly hours = Array.from({ length: 24 }, (_, i) => pad(i));
  readonly minutes = Array.from({ length: 60 }, (_, i) => pad(i));
  get field() {
    return this.request().field;
  }
  get hasDay() {
    return this.field?.type !== 'time';
  }
  get hasTime() {
    return this.field?.type !== 'date';
  }
  get seconds() {
    return this.field?.step === '1';
  }
  ngOnInit() {
    if (!this.field) return;
    const [day, time] = this.hasDay ? this.field.value.split('T') : ['', this.field.value];
    this.selected.set(day || this.today);
    this.cursor.set(new Date(this.selected() + 'T12:00'));
    this.clock.set(time || [pad(new Date().getHours()), pad(new Date().getMinutes())].join(':'));
  }
  get days() {
    const start = new Date(this.cursor());
    start.setDate(1);
    start.setDate(1 - ((start.getDay() + 6) % 7));
    return Array.from({ length: 42 }, () => {
      const day = localDay(start);
      start.setDate(start.getDate() + 1);
      return day;
    });
  }
  get focusDay() {
    return localDay(this.cursor());
  }
  changeMonth(delta: number) {
    const next = moveMonth(this.cursor(), delta);
    if (next.getFullYear() >= 1 && next.getFullYear() <= 9999) this.cursor.set(next);
  }
  choose(day: string) {
    this.selected.set(day);
    this.cursor.set(new Date(day + 'T12:00'));
  }
  key(event: KeyboardEvent) {
    const shifts: Record<string, number> = {
      ArrowLeft: -1,
      ArrowRight: 1,
      ArrowUp: -7,
      ArrowDown: 7,
    };
    if (event.key === 'PageUp' || event.key === 'PageDown')
      this.changeMonth((event.key === 'PageUp' ? -1 : 1) * (event.shiftKey ? 12 : 1));
    else if (Object.hasOwn(shifts, event.key)) {
      const next = new Date(this.cursor());
      next.setDate(next.getDate() + shifts[event.key]);
      if (next.getFullYear() < 1 || next.getFullYear() > 9999) return;
      this.cursor.set(next);
    } else return;
    event.preventDefault();
    requestAnimationFrame(() =>
      this.panel()
        .nativeElement.querySelector<HTMLButtonElement>('[data-day][tabindex="0"]')
        ?.focus(),
    );
  }
  setTime(part: number, value: string) {
    const pieces = this.clock().split(':');
    pieces[part] = value;
    this.clock.set(pieces.join(':'));
  }
  apply() {
    const time = this.clock();
    this.finish(!this.hasDay ? time : this.selected() + (this.hasTime ? 'T' + time : ''));
  }
  finish(result: string | null) {
    this.panel().nativeElement.close();
    this.request().finish(result);
  }
}
