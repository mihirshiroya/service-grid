import { Control, Picker } from './ui/controls';
import { Allocation } from './api/models';
import { readPhoto } from './photo';
import { Inbox } from './inbox';
import { Component, inject, input, output, signal, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import {
  Attendance,
  FieldVisit,
  FollowUp,
  Work,
  AttendanceView,
  AttendanceReview,
  Availability,
  Technician,
  DirectoryView,
  MissedShift,
  Shift,
  Skill,
} from './api/models';

export function localTime(value: string, zone: string) {
  const stamp = new Intl.DateTimeFormat('sv-SE', {
    timeZone: zone,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hourCycle: 'h23',
  }).format(new Date(value));
  return stamp.replace(' ', 'T');
}

export function instant(value: string, zone: string) {
  const local = value.length === 16 ? value + ':00' : value;
  const wall = Date.parse(local + 'Z');
  let guess = wall;
  for (let i = 0; i < 3; i++) {
    const actual = localTime(new Date(guess).toISOString(), zone);
    if (actual === local) return new Date(guess).toISOString();
    guess += wall - Date.parse(actual + 'Z');
  }
  throw new Error('Check the local date and time.');
}

type CompletionDraft = {
  summary: string;
  minutes: number | null;
  parts: string;
  signed: boolean;
  reason: string;
  review: string;
  finishedAt: string;
};

export function closeoutChecks(
  data: CompletionDraft,
  status: string,
  zone: string,
  now = Date.now(),
) {
  const waiting = status === 'No access' || status === 'Follow-up needed';
  const items: string[] = [];
  if (status !== 'No access' && !data.summary.trim()) items.push('Describe the work performed.');
  if (data.minutes == null || !Number.isInteger(data.minutes) || data.minutes < 0)
    items.push('Enter whole labour minutes, zero or more.');
  if ((waiting || !data.signed) && !data.reason.trim())
    items.push(
      waiting
        ? 'Enter the reason for the return visit.'
        : 'Confirm a signature or explain why it is missing.',
    );
  if (waiting) {
    try {
      if (!data.review || Date.parse(instant(data.review, zone)) <= now)
        items.push('Set a future review time.');
    } catch {
      items.push('Enter a valid local review time.');
    }
  } else if (data.finishedAt) {
    try {
      if (Date.parse(instant(data.finishedAt, zone)) > now)
        items.push('Completion cannot be in the future.');
    } catch {
      items.push('Enter a valid local completion time.');
    }
  }
  return items;
}

export function withParts(summary: string, parts: string) {
  const line = 'Parts · ' + parts.trim();
  if (!summary.trim() || !parts.trim() || summary.split('\n').includes(line)) return null;
  const draft = summary.trimEnd() + '\n' + line;
  return draft.length <= 4000 ? draft : null;
}

@Component({
  selector: 'app-team',
  imports: [Control, Picker, ReactiveFormsModule, Inbox],
  templateUrl: './team.html',
  styleUrl: './team.css',
})
export class Team implements OnInit {
  readonly company = input.required<string>();
  readonly personal = input.required<boolean>();
  readonly changed = output<boolean>();
  private fb = inject(FormBuilder).nonNullable;
  private http = inject(HttpClient);
  private keys = new Map<string, string>();
  readonly working = signal<FieldVisit | null>(null);
  readonly unsent = signal(false);
  photos: File[] = [];
  selectPhotos(input: HTMLInputElement) {
    this.photos = Array.from(input.files ?? []);
    if (
      this.photos.length > 3 ||
      this.photos.some((p) => p.size > 3145728 || !['image/png', 'image/jpeg'].includes(p.type))
    ) {
      this.message.set('Choose up to three PNG or JPEG photos of 3 MiB each.');
      input.value = '';
      this.photos = [];
    }
  }
  readonly work = this.fb.group({
    finishedAt: '',
    summary: '',
    minutes: 0,
    parts: '',
    signed: false,
    reason: '',
    review: '',
  });
  checklist(status: string) {
    return closeoutChecks(this.work.getRawValue(), status, this.zone());
  }
  get partsDraft() {
    return withParts(this.work.controls.summary.value, this.work.controls.parts.value);
  }
  addParts() {
    const draft = this.partsDraft;
    if (!draft) return;
    this.work.controls.summary.setValue(draft);
    this.work.controls.summary.markAsDirty();
    this.changed.emit(true);
  }
  begin(v: FieldVisit) {
    this.work.reset();
    this.working.set(v);
    this.changed.emit(true);
  }
  discard() {
    this.photos = [];
    this.keys.clear();
    this.working.set(null);
    this.unsent.set(false);
    this.changed.emit(false);
  }
  advance(v: FieldVisit, status: string) {
    this.run(async () => {
      const data = this.work.getRawValue();
      const finishing = this.working() !== null;
      const waiting = status === 'Follow-up needed' || status === 'No access';
      if (finishing) {
        const missing = this.checklist(status);
        if (missing.length) {
          this.message.set(missing.join(' '));
          return;
        }
      }
      const body: Work = {
        photos: await Promise.all(this.photos.map((p) => readPhoto(p))),
        version: v.version,
        status,
        ...(finishing
          ? {
              ...data,
              finishedAt:
                status === 'Completed' && data.finishedAt
                  ? instant(data.finishedAt, this.zone())
                  : null,
              review: waiting ? instant(data.review, this.zone()) : null,
            }
          : {}),
      };
      this.unsent.set(true);
      await this.write('me/visits/' + v.id + '/transitions', body);
    });
  }
  readonly busy = signal(false);
  readonly message = signal('');
  readonly zone = signal('');
  readonly directory = signal<Technician[]>([]);
  readonly records = signal<Attendance[]>([]);
  readonly agenda = signal<FieldVisit[]>([]);
  readonly allocated = signal<Allocation[]>([]);
  readonly allocationVisit = signal('');
  allocations(id: string) {
    this.run(async () => {
      this.allocated.set([]);
      this.allocationVisit.set(id);
      this.allocated.set(await this.get<Allocation[]>('me/visits/' + id + '/parts'));
    });
  }
  consume(id: string, item: string, quantity: number) {
    this.run(async () => {
      await this.write('visits/' + id + '/consumptions', {
        kind: 'Consume',
        stockId: item,
        quantity,
        reason: 'Installed',
      });
      this.allocated.set([]);
      this.allocationVisit.set('');
    });
  }
  readonly followups = signal<FollowUp[]>([]);
  resume(row: FollowUp, note: string) {
    if (!note.trim()) {
      this.message.set('Add a resume note.');
      return;
    }
    this.run(() =>
      this.write('me/followups/' + row.ticketId + '/resume', {
        action: 'Resume',
        text: note,
        version: row.version,
      }),
    );
  }
  readonly review = signal<AttendanceReview | null>(null);
  readonly editing = signal<Technician | null>(null);
  readonly correcting = signal<Attendance | MissedShift | null>(null);
  readonly matches = signal<Availability[] | null>(null);
  readonly days = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
  readonly profile = this.fb.group({
    name: ['', Validators.required],
    areas: '',
    skills: this.fb.array<ReturnType<Team['skill']>>([]),
    shifts: this.fb.array<ReturnType<Team['shift']>>([]),
  });
  readonly leave = this.fb.group({
    start: ['', Validators.required],
    end: ['', Validators.required],
  });
  readonly correction = this.fb.group({
    arrived: ['', Validators.required],
    left: ['', Validators.required],
    reason: ['', Validators.required],
  });
  readonly query = this.fb.group({
    skill: ['', Validators.required],
    area: ['', Validators.required],
    duration: [60, [Validators.required, Validators.min(1)]],
    from: ['', Validators.required],
    through: ['', Validators.required],
  });
  get skills() {
    return this.profile.controls.skills;
  }
  get shifts() {
    return this.profile.controls.shifts;
  }
  get open() {
    return this.records().find((r) => !r.punchedOut);
  }
  skill(s?: Skill) {
    return this.fb.group({ name: [s?.name ?? '', Validators.required], through: s?.through ?? '' });
  }
  shift(s?: Shift) {
    return this.fb.group({
      day: s?.day ?? 1,
      start: [s?.start.slice(0, 5) ?? '09:00', Validators.required],
      end: [s?.end.slice(0, 5) ?? '17:00', Validators.required],
      rests: s?.breaks.map((b) => b.start.slice(0, 5) + '-' + b.end.slice(0, 5)).join(', ') ?? '',
    });
  }
  get label() {
    return this.personal() ? 'My attendance' : 'Technician capacity';
  }
  name(id: string) {
    return this.directory().find((t) => t.employee === id)?.schedule?.name ?? id;
  }
  time(date: string) {
    return localTime(date, this.zone()).replace('T', ' ');
  }
  ngOnInit() {
    this.refresh();
  }
  refresh() {
    this.run(() => this.load());
  }
  private get<T>(path: string) {
    return firstValueFrom(
      this.http.get<T>('/api/v1/' + path, { headers: { 'X-Company-ID': this.company() } }),
    );
  }
  private async load() {
    const attendance = await this.get<AttendanceView>(
      this.personal() ? 'attendance/me' : 'attendance',
    );
    this.records.set(attendance.records);
    this.zone.set(attendance.timezone);
    if (this.personal()) {
      this.agenda.set([]);
      this.followups.set([]);
      this.agenda.set(await this.get<FieldVisit[]>('me/visits'));
      this.followups.set(await this.get<FollowUp[]>('me/followups'));
    }
    if (!this.personal()) {
      this.directory.set((await this.get<DirectoryView>('technicians')).staff);
      this.review.set(await this.get<AttendanceReview>('attendance/review'));
    }
  }
  private async run(job: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.message.set('');
    try {
      await job();
    } catch (e) {
      if (e instanceof HttpErrorResponse) {
        if ([401, 403].includes(e.status)) {
          this.directory.set([]);
          this.discard();
          this.work.reset();
          this.keys.clear();
          this.records.set([]);
          this.agenda.set([]);
          this.followups.set([]);
          this.review.set(null);
          this.editing.set(null);
          this.correcting.set(null);
          this.matches.set(null);
        }
        this.message.set(
          (
            {
              400: 'Review the dates, times and required fields.',
              403: 'Access denied.',
              422: 'Photo rejected by scanner. Select a different photo.',
              503: 'Photo scanning unavailable. Keep this form open and retry.',
              409: 'Check the selected company, shift, leave or existing punches.',
              412: 'This record changed. Refresh before editing.',
            } as Record<number, string>
          )[e.status] ?? 'Request failed. Refresh and try again.',
        );
      } else this.message.set('Check time ranges and use HH:mm-HH:mm for breaks.');
    } finally {
      this.busy.set(false);
    }
  }
  private async write(path: string, body: unknown, method = 'POST') {
    const fingerprint = JSON.stringify([path, body]);
    const key = this.keys.get(fingerprint) ?? crypto.randomUUID();
    this.keys.set(fingerprint, key);
    const csrf = await this.get<{ token: string }>('session/csrf');
    await firstValueFrom(
      this.http.request(method, '/api/v1/' + path, {
        body,
        headers: {
          'X-Company-ID': this.company(),
          'X-CSRF-TOKEN': csrf.token,
          'Idempotency-Key': key,
        },
      }),
    );
    this.keys.delete(fingerprint);
    if (path.startsWith('me/visits/')) this.discard();
    this.matches.set(null);
    this.editing.set(null);
    this.correcting.set(null);
    this.changed.emit(false);
    await this.load();
    this.message.set('Saved.');
  }
  edit(t: Technician) {
    this.editing.set(t);
    this.skills.clear();
    this.shifts.clear();
    this.leave.reset();
    this.profile.reset({ name: t.schedule?.name ?? '', areas: t.schedule?.areas.join(', ') ?? '' });
    t.schedule?.skills.forEach((s) => this.skills.push(this.skill(s)));
    t.schedule?.shifts.forEach((s) => this.shifts.push(this.shift(s)));
  }
  save() {
    this.run(async () => {
      const t = this.editing()!;
      const v = this.profile.getRawValue();
      const schedule = {
        name: v.name,
        areas: v.areas
          .split(',')
          .map((a) => a.trim())
          .filter(Boolean),
        skills: v.skills.map((s) => ({ ...s, through: s.through || null })),
        shifts: v.shifts.map((s) => ({
          day: s.day,
          start: s.start + ':00',
          end: s.end + ':00',
          breaks: s.rests
            .split(',')
            .filter((r) => r.trim())
            .map((range) => {
              const pair = range.trim().match(/^(\d\d:\d\d)-(\d\d:\d\d)$/);
              if (!pair) throw new Error();
              return { start: pair[1] + ':00', end: pair[2] + ':00' };
            }),
        })),
      };
      await this.write('technicians/' + t.employee, { schedule, version: t.version }, 'PUT');
    });
  }
  approve() {
    this.run(async () => {
      const v = this.leave.getRawValue();
      await this.write('technicians/' + this.editing()!.employee + '/leave', {
        start: instant(v.start, this.zone()),
        end: instant(v.end, this.zone()),
      });
    });
  }
  find() {
    this.run(async () => {
      const v = this.query.getRawValue();
      this.matches.set(null);
      this.matches.set(
        await this.get<Availability[]>(
          'availability?' + new URLSearchParams({ ...v, duration: String(v.duration) }),
        ),
      );
    });
  }
  punch() {
    this.run(() => this.write('attendance/punches', { action: this.open ? 'Out' : 'In' }));
  }
  correct(r: Attendance | MissedShift) {
    this.correcting.set(r);
    this.correction.reset({
      arrived: 'punchedIn' in r ? localTime(r.punchedIn, this.zone()) : '',
      left: 'punchedOut' in r && r.punchedOut ? localTime(r.punchedOut, this.zone()) : '',
    });
  }
  submit() {
    this.run(async () => {
      const r = this.correcting()!;
      const v = this.correction.getRawValue();
      await this.write('attendance/corrections', {
        employee: r.employee,
        shiftStart: 'shiftStart' in r ? r.shiftStart : r.start,
        in: instant(v.arrived, this.zone()),
        out: instant(v.left, this.zone()),
        reason: v.reason,
        version: 'version' in r ? r.version : 0,
      });
    });
  }
}
