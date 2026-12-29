import { Control, Picker, Dialogs } from './ui/controls';
import {
  Component,
  computed,
  inject,
  input,
  output,
  signal,
  OnInit,
  OnDestroy,
} from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Assignment, Availability, Booking, Confirmation, DispatchBoard } from './api/models';
import { instant, localTime } from './team';

import { openings, plan, plusDays } from './planning';
@Component({
  selector: 'app-dispatch',
  imports: [Control, Picker, ReactiveFormsModule],
  templateUrl: './dispatch.html',
  styleUrl: './dispatch.css',
})
export class Dispatch implements OnInit, OnDestroy {
  private readonly dialogs = inject(Dialogs);
  async cancelVisit() {
    const visit = this.job()?.visit;
    if (!visit) return;
    const text = await this.dialogs.open('Cancel this booking?', true);
    if (!text) return;
    this.run(async () => {
      const body = { version: visit.version, action: 'Cancel', text };
      const fingerprint = JSON.stringify([visit.id, body]);
      if (this.retry?.fingerprint !== fingerprint)
        this.retry = { fingerprint, key: crypto.randomUUID() };
      const { token } = await this.get<{ token: string }>('session/csrf');
      if (!this.alive) return;
      await firstValueFrom(
        this.http.post('/api/v1/visits/' + visit.id + '/cancel', body, {
          headers: {
            ...this.headers(),
            'X-CSRF-TOKEN': token,
            'Idempotency-Key': this.retry.key,
          },
        }),
      );
      this.clear();
      this.booked.emit();
      await this.load();
      this.notice.set('Booking canceled.');
    });
  }
  readonly company = input.required<string>();
  readonly changed = output<boolean>();
  readonly booked = output<void>();
  private http = inject(HttpClient);
  private fb = inject(FormBuilder).nonNullable;
  readonly board = signal<DispatchBoard | null>(null);
  readonly job = signal<Assignment | null>(null);
  readonly options = signal<Availability[] | null>(null);
  readonly optionTech = signal('');
  readonly windows = computed(() =>
    openings(this.options() ?? [], Number(this.job()?.duration), this.optionTech()),
  );
  readonly stale = signal(false);
  resetOptions() {
    this.options.set(null);
    this.optionTech.set('');
  }
  get finish() {
    const start = this.form.controls.start.value;
    if (!start) return '';
    try {
      return this.stamp(this.endsAt(instant(start, this.board()!.timezone))).replace('T', ' ');
    } catch {
      return 'Check the local start time';
    }
  }
  private endsAt(start: string) {
    return new Date(Date.parse(start) + Number(this.job()!.duration) * 60000).toISOString();
  }
  readonly busy = signal(false);
  readonly error = signal('');
  readonly notice = signal('');
  readonly agenda = signal(false);
  readonly query = signal('');
  readonly employee = signal('');
  readonly byLoad = signal(false);
  readonly summary = computed(() => {
    const board = this.board();
    return board ? plan(board, this.query(), this.employee(), this.byLoad()) : null;
  });
  resetFilters() {
    this.employee.set('');
    this.query.set('');
    this.byLoad.set(false);
  }
  readonly form = this.fb.group({
    technicianId: ['', Validators.required],
    area: ['', Validators.required],
    parts: '',
    instructions: '',
    start: ['', Validators.required],
  });
  private retry?: { fingerprint: string; key: string };
  private dragging?: Assignment;
  private timer?: ReturnType<typeof setInterval>;
  private alive = true;

  get days() {
    const board = this.board();
    return board
      ? Array.from({ length: Number(board.days) }, (_, i) => plusDays(board.start, i))
      : [];
  }
  get alerts() {
    return this.board()?.jobs.filter((j) => j.visit?.reassignReason) ?? [];
  }
  stamp(date: string) {
    return localTime(date, this.board()!.timezone).slice(0, 16);
  }
  jobsFor(slots: ReturnType<typeof plan>['schedule'][number]['slots'], id: string) {
    return slots.filter((slot) => slot.technician === id).map((slot) => slot.job);
  }
  ngOnInit() {
    this.refresh();
    this.timer = setInterval(() => {
      if (!document.hidden && !this.busy() && !this.job()) this.refresh();
    }, 60000);
  }
  ngOnDestroy() {
    this.alive = false;
    clearInterval(this.timer);
  }
  private headers() {
    return { 'X-Company-ID': this.company() };
  }
  private get<T>(path: string) {
    return firstValueFrom(this.http.get<T>('/api/v1/' + path, { headers: this.headers() }));
  }
  private async load(date = this.board()?.start, days = Number(this.board()?.days ?? 1)) {
    this.resetOptions();
    const result = await this.get<DispatchBoard>(
      'dispatch?days=' + days + (date ? '&from=' + date : ''),
    );
    if (this.alive) this.board.set(result);
  }
  private async run(task: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    try {
      await task();
    } catch (e) {
      if (e instanceof HttpErrorResponse && [401, 403].includes(e.status)) {
        this.board.set(null);
        this.clear();
        this.error.set('Dispatch access ended. Select a company again.');
      } else
        this.error.set(
          e instanceof HttpErrorResponse
            ? e.error?.title || 'Cannot load dispatch. Retry.'
            : 'Check the local date and time.',
        );
    } finally {
      this.busy.set(false);
    }
  }
  refresh(date?: string, days?: number) {
    this.run(() => this.load(date, days));
  }
  shift(by: number) {
    this.refresh(plusDays(this.board()!.start, by));
  }
  clear() {
    this.job.set(null);
    this.resetOptions();
    this.stale.set(false);
    this.changed.emit(false);
    this.form.reset();
    this.retry = undefined;
  }
  async choose(job: Assignment, tech?: string, day?: string) {
    if (this.form.dirty && !(await this.dialogs.open('Discard unsaved booking changes?'))) return;
    this.clear();
    this.job.set(job);
    this.changed.emit(true);
    this.error.set('');
    this.notice.set('');
    const previous = job.visit ? this.stamp(job.visit.startsAt) : '';
    this.form.reset({
      technicianId: tech ?? job.visit?.technicianId ?? '',
      area: job.visit?.area ?? '',
      parts: job.visit?.parts ?? '',
      instructions: job.visit?.instructions ?? '',
      start: day ? day + 'T' + (previous.slice(11) || '09:00') : previous,
    });
    setTimeout(() => document.getElementById('dispatch-area')?.focus());
  }
  drag(event: DragEvent, job: Assignment) {
    this.dragging = job;
    event.dataTransfer?.setData('text/plain', job.reference);
  }
  endDrag() {
    this.dragging = undefined;
  }
  drop(event: DragEvent, id: string, date: string) {
    event.preventDefault();
    if (this.dragging) this.choose(this.dragging, id, date);
    this.endDrag();
  }
  private async alternatives() {
    this.resetOptions();
    const job = this.job()!;
    const from = this.form.controls.start.value.slice(0, 10) || this.board()!.start;
    const query = new URLSearchParams({
      from,
      futureOnly: 'true',
      through: plusDays(from, 6),
      area: this.form.controls.area.value,
      skill: job.skills,
      duration: String(job.duration),
    });
    if (job.visit) query.set('moving', job.visit.id);
    this.options.set(await this.get<Availability[]>('availability?' + query));
  }
  find() {
    this.run(() => this.alternatives());
  }
  pick(id: string, date: string) {
    this.form.patchValue({ technicianId: id, start: this.stamp(date) });
    this.form.markAsDirty();
    this.resetOptions();
    document.getElementById('confirm-slot')?.focus();
  }
  submit() {
    if (this.stale()) return;
    this.run(async () => {
      const job = this.job()!;
      const fields = this.form.getRawValue();
      const startsAt = instant(fields.start, this.board()!.timezone);
      const endsAt = this.endsAt(startsAt);
      const payload: Booking = {
        technicianId: fields.technicianId,
        startsAt,
        endsAt,
        area: fields.area.trim(),
        parts: fields.parts,
        instructions: fields.instructions,
        ticketVersion: job.ticketVersion,
        visitVersion: job.visit?.version,
      };
      const path = job.visit ? 'visits/' + job.visit.id : 'tickets/' + job.ticketId + '/visits';
      const fingerprint = JSON.stringify([path, payload]);
      if (this.retry?.fingerprint !== fingerprint)
        this.retry = { fingerprint, key: crypto.randomUUID() };
      const { token } = await this.get<{ token: string }>('session/csrf');
      if (!this.alive) return;
      try {
        await firstValueFrom(
          this.http.request<Confirmation>(job.visit ? 'PATCH' : 'POST', '/api/v1/' + path, {
            body: payload,
            headers: {
              ...this.headers(),
              'X-CSRF-TOKEN': token,
              'Idempotency-Key': this.retry.key,
            },
          }),
        );
      } catch (e) {
        if (!(e instanceof HttpErrorResponse) || ![409, 412].includes(e.status)) throw e;
        this.stale.set(e.status === 412);
        await this.load();
        if (!this.stale()) await this.alternatives();
        this.error.set(
          e.status === 409
            ? 'Slot unavailable. Your input is unchanged. Choose another opening.'
            : 'The ticket or visit changed. Review the refreshed board and reselect it.',
        );
        return;
      }
      this.clear();
      this.booked.emit();
      await this.load(fields.start.slice(0, 10));
      this.notice.set(job.reference + ' confirmed.');
    });
  }
}
