import { handover } from './handover';
import { httpResource } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { SiteExample } from './api/models';
import { intakeMatches } from './similarity';
import { Control, Picker, Dialogs, Modal } from './ui/controls';
import { StockBook } from './api/models';
import { DownloadGrant } from './api/models';
import { readPhoto } from './photo';
import { Component, computed, inject, input, output, signal, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import {
  CustomerView,
  Ticket,
  Receipt,
  Entry,
  Delivery,
  ImportReport,
  PilotMetrics,
} from './api/models';

@Component({
  selector: 'app-desk',
  imports: [Control, Picker, Modal, ReactiveFormsModule],
  templateUrl: './desk.html',
  styleUrl: './desk.css',
})
export class Desk implements OnInit {
  private readonly dialogs = inject(Dialogs);
  readonly board = signal<import('./api/models').AutomationBoard | null>(null);
  readonly unassigned = signal<import('./api/models').PendingJob[]>([]);
  readonly suggestion = signal<{ id: string; data: import('./api/models').Suggestion } | null>(
    null,
  );
  suggest(id: string, area: string) {
    this.run(async () => {
      this.suggestion.set(null);
      const data = await this.get<import('./api/models').Suggestion>(
        'maintenance/' + id + '/preview?area=' + encodeURIComponent(area),
      );
      this.suggestion.set({ id, data });
    });
  }
  automation(path?: string, body: unknown = {}) {
    this.run(async () => {
      if (path) await this.post(path, body);
      this.board.set(await this.get<import('./api/models').AutomationBoard>('automation'));
      this.suggestion.set(null);
      this.unassigned.set(
        await this.get<import('./api/models').PendingJob[]>('maintenance/pending'),
      );
      if (path?.endsWith('/run') || path?.endsWith('/assign')) await this.refresh();
    });
  }
  readonly parent = signal<Ticket | null>(null);
  readonly more = signal(false);
  async linked(t: Ticket) {
    if (
      (this.intake.dirty || this.note.dirty) &&
      !(await this.dialogs.open('Discard unsaved ticket changes?'))
    )
      return;
    this.run(async () => {
      const rows = await this.get<CustomerView[]>(
        'customers?query=' + encodeURIComponent(t.reference),
      );
      const customer = rows.find((c) => c.customer.id === t.customerId);
      if (!customer || customer.customer.archived) {
        this.error.set('Customer is unavailable.');
        return;
      }
      this.intake.reset();
      this.note.reset();
      await this.choose(customer);
      this.parent.set(t);
      this.intake.patchValue({ siteId: t.siteId, category: t.category, skills: t.skills });
      this.intake.markAsDirty();
      this.detail.set(null);
    });
  }
  older() {
    this.run(async () => {
      const before = this.history().at(-1)?.position;
      const entries = await this.get<Entry[]>(
        'tickets/' + this.detail()!.id + '/entries?before=' + before,
      );
      this.history.update((rows) => [...rows, ...entries]);
      this.more.set(entries.length === 30);
    });
  }
  readonly metrics = signal<PilotMetrics | null>(null);
  measure(end: string) {
    this.run(async () => {
      this.metrics.set(null);
      this.metrics.set(
        await this.get<PilotMetrics>('pilot/metrics' + (end ? '?through=' + end : '')),
      );
    });
  }
  minutes(value: string | number | null) {
    return value === null ? 'No bookings' : Number(value).toFixed(1) + ' min';
  }
  readonly report = signal<ImportReport | null>(null);
  readonly imported = signal(0);
  private csv = '';
  previewFile(input: HTMLInputElement) {
    this.report.set(null);
    this.imported.set(0);
    this.csv = '';
    const file = input.files?.[0];
    if (!file) return;
    if (file.size > 1000000) {
      this.error.set('Choose a CSV under 1 MB.');
      return;
    }
    this.run(async () => {
      const csv = await file.text();
      const { token } = await this.get<{ token: string }>('session/csrf');
      const report = await firstValueFrom(
        this.http.post<ImportReport>(
          '/api/v1/imports/customers/preview',
          { csv },
          {
            headers: {
              ...this.headers(),
              'X-CSRF-TOKEN': token,
              'Idempotency-Key': crypto.randomUUID(),
            },
          },
        ),
      );
      this.csv = csv;
      this.report.set(report);
    });
  }
  applyFile(input: HTMLInputElement) {
    const report = this.report();
    if (!report || report.total !== report.ready) return;
    this.run(async () => {
      try {
        await this.post('imports/customers', { csv: this.csv });
      } catch (e) {
        if (e instanceof HttpErrorResponse && e.status === 409 && e.error?.rows)
          this.report.set(e.error);
        throw e;
      }
      this.imported.set(Number(report.total));
      this.report.set(null);
      this.csv = '';
      input.value = '';
      await this.search();
    });
  }
  deadline(t: Ticket) {
    return this.displayTime(t, t.responded ? t.resolutionDue : t.responseDue);
  }
  displayTime(t: Ticket, instant: string) {
    const zone = JSON.parse(t.policy).calendar.Timezone;
    return (
      new Intl.DateTimeFormat('en-IN', {
        timeZone: zone,
        dateStyle: 'medium',
        timeStyle: 'short',
      }).format(new Date(instant)) +
      ' · ' +
      zone
    );
  }
  readonly company = input.required<string>();
  readonly changed = output<boolean>();
  readonly updated = output<void>();
  private fb = inject(FormBuilder).nonNullable;
  readonly stock = signal<StockBook | null>(null);
  readonly stockForm = this.fb.group({
    kind: 'Create',
    sku: '',
    warehouse: '',
    unit: '',
    price: 0,
    taxClass: '',
    threshold: 0,
    stockId: '',
    target: '',
    quantity: 1,
    reason: '',
    ticketId: '',
    reviewAt: '',
  });
  loadStock() {
    this.run(async () => {
      this.stock.set(null);
      this.stock.set(await this.get<StockBook>('stock'));
    });
  }
  saveStock() {
    this.run(async () => {
      const f = this.stockForm.getRawValue();
      const item = this.stock()?.items.find((i) => i.id === f.stockId);
      const body = {
        ...f,
        version: item?.version,
        stockId: f.stockId || null,
        ticketId: f.ticketId || null,
        target: f.target || null,
        reviewAt: f.reviewAt ? new Date(f.reviewAt + 'Z').toISOString() : null,
      };
      await this.post('stock', body);
      this.stockForm.reset();
      this.stock.set(await this.get<StockBook>('stock'));
    });
  }
  discrepancy(item: import('./api/models').Stock) {
    let units = 0,
      holds = 0;
    for (const move of this.stock()?.ledger ?? []) {
      if (move.stockId !== item.id) continue;
      units += Number(move.units);
      holds += Number(move.held);
    }
    return {
      units,
      holds,
      unitDelta: Number(item.onHand) - units,
      holdDelta: Number(item.reserved) - holds,
    };
  }
  overdue(id: string) {
    const held = new Map<string, number>();
    const ledger = this.stock()?.ledger.filter((m) => m.stockId === id) ?? [];
    for (const m of ledger)
      if (m.ticketId) held.set(m.ticketId, (held.get(m.ticketId) ?? 0) + Number(m.held));
    return ledger.some(
      (m) =>
        m.ticketId &&
        Number(held.get(m.ticketId)) > 0 &&
        m.reviewAt &&
        Date.parse(m.reviewAt) < Date.now(),
    );
  }
  private http = inject(HttpClient);
  private keys = new Map<string, string>();
  readonly busy = signal(false);
  readonly error = signal('');
  readonly duplicate = signal(false);
  readonly customers = signal<CustomerView[]>([]);
  readonly selected = signal<CustomerView | null>(null);
  readonly term = signal('');
  readonly priorityFilter = signal('');
  readonly ownerFilter = signal('');
  readonly matches = computed(() => {
    const terms = this.term().toLowerCase().trim().split(/\s+/);
    const priority = this.priorityFilter(),
      owner = this.ownerFilter();
    return this.tickets().filter((t) => {
      if (priority && t.priority !== priority) return false;
      if (owner && Boolean(t.owner) !== (owner === 'assigned')) return false;
      const fields = [t.reference, t.issue, t.address, t.category, t.skills]
        .join(' ')
        .toLowerCase();
      return terms.every((word) => fields.includes(word));
    });
  });
  resetFilters() {
    this.term.set('');
    this.priorityFilter.set('');
    this.ownerFilter.set('');
  }
  readonly tickets = signal<Ticket[]>([]);
  readonly detail = signal<Ticket | null>(null);
  readonly brief = computed(() => {
    const ticket = this.detail();
    return ticket ? handover(ticket, this.history()) : [];
  });
  revealEntry(id: string) {
    const target = document.getElementById('activity-' + id);
    target?.focus({ preventScroll: true });
    target?.scrollIntoView({ block: 'center' });
  }
  readonly history = signal<Entry[]>([]);
  readonly deliveries = signal<Delivery[]>([]);
  retryDelivery(item: Delivery) {
    this.run(async () => {
      await this.post('deliveries/' + item.id + '/retry', { version: item.version });
      this.deliveries.set(
        await this.get<Delivery[]>('tickets/' + this.detail()!.id + '/deliveries'),
      );
    });
  }
  readonly evidence = signal<string[]>([]);
  private pending?: { ticket: string; file: File; grant: string };
  attach(input: HTMLInputElement) {
    const file = input.files?.[0],
      ticket = this.detail()?.id;
    if (
      !ticket ||
      !file ||
      file.size > 3145728 ||
      !['image/png', 'image/jpeg'].includes(file.type)
    ) {
      this.error.set('Choose a JPEG or PNG of up to 3 MiB.');
      return;
    }
    if (this.note.dirty) {
      this.error.set('Save the ticket note first.');
      return;
    }
    this.run(async () => {
      const base = 'tickets/' + ticket + '/grants';
      if (this.pending?.ticket !== ticket || this.pending.file !== file)
        this.pending = { ticket, file, grant: await this.post(base, {}) };
      try {
        await this.post(base + '/' + this.pending.grant, await readPhoto(file));
      } catch (e) {
        if (e instanceof HttpErrorResponse && e.status === 409) this.pending = undefined;
        throw e;
      }
      this.pending = undefined;
      input.value = '';
      await this.show(ticket);
      this.updated.emit();
    });
  }
  download(id: string) {
    this.run(async () => {
      const grant = await this.get<DownloadGrant>('evidence/' + id + '/grant');
      const blob = await firstValueFrom(
        this.http.get('/api/v1/evidence/' + id, {
          headers: { ...this.headers(), 'X-Evidence-Grant': grant.token },
          responseType: 'blob',
        }),
      );
      const a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = id + (blob.type === 'image/png' ? '.png' : '.jpg');
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 60000);
    });
  }
  readonly query = this.fb.control('');
  readonly queue = this.fb.control('all');
  readonly customer = this.fb.group({
    name: ['', Validators.required],
    contact: ['', Validators.required],
    phone: '',
    email: '',
    preference: 'Phone',
    billing: '',
    sites: this.fb.array([this.newSite()]),
  });
  readonly intake = this.fb.group({
    siteId: ['', Validators.required],
    channel: 'Phone',
    issue: ['', Validators.required],
    category: ['', Validators.required],
    priority: 'Normal',
    skills: '',
    duration: [60, [Validators.min(1), Validators.max(1440), Validators.required]],
    takeOwnership: false,
  });
  private readonly site = toSignal(this.intake.controls.siteId.valueChanges);
  private readonly issue = toSignal(this.intake.controls.issue.valueChanges);
  readonly examples = httpResource<SiteExample[]>(() => {
    const id = this.site();
    if (!id || !this.selected()) return undefined;
    return { url: '/api/v1/sites/' + encodeURIComponent(id) + '/history', headers: this.headers() };
  });
  readonly similar = computed(() =>
    this.examples.hasValue() ? intakeMatches(this.issue() ?? '', this.examples.value()) : [],
  );
  applyExample(row: SiteExample) {
    if (!this.similar().some((match) => match.row.id === row.id)) return;
    this.intake.patchValue({
      category: row.category,
      skills: row.skills,
      duration: Number(row.duration),
    });
    this.intake.markAsDirty();
    this.changed.emit(true);
  }
  readonly note = this.fb.group({ action: 'Private', text: ['', Validators.required] });
  newSite() {
    return this.fb.group({ name: ['', Validators.required], address: ['', Validators.required] });
  }
  get sites() {
    return this.customer.controls.sites;
  }
  ngOnInit() {
    this.run(() => this.refresh());
  }
  private headers() {
    return { 'X-Company-ID': this.company() };
  }
  private get<T>(path: string) {
    return firstValueFrom(this.http.get<T>('/api/v1/' + path, { headers: this.headers() }));
  }
  private async post(path: string, body: unknown) {
    const fingerprint = JSON.stringify([path, body]);
    const key = this.keys.get(fingerprint) ?? crypto.randomUUID();
    this.keys.set(fingerprint, key);
    const { token } = await this.get<{ token: string }>('session/csrf');
    const receipt = await firstValueFrom(
      this.http.post<Receipt>('/api/v1/' + path, body, {
        headers: {
          ...this.headers(),
          'X-CSRF-TOKEN': token,
          'Idempotency-Key': key,
        },
      }),
    );
    this.keys.delete(fingerprint);
    return receipt.id;
  }
  async run(job: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await job();
    } catch (e) {
      const code = e instanceof HttpErrorResponse ? e.status : 0;
      if (code === 401 || code === 403) {
        this.customers.set([]);
        this.stock.set(null);
        this.metrics.set(null);
        this.report.set(null);
        this.csv = '';
        this.selected.set(null);
        this.tickets.set([]);
        this.detail.set(null);
        this.history.set([]);
      }
      this.error.set(
        code === 412
          ? 'Ticket changed. Reopen it to see the latest version.'
          : code === 403
            ? 'Access denied. Check your company and MFA.'
            : (e instanceof HttpErrorResponse && e.error?.title) ||
              'Unable to complete the request. Review the fields and retry.',
      );
    } finally {
      this.busy.set(false);
      this.changed.emit(
        !!this.report() || this.customer.dirty || this.intake.dirty || this.note.dirty,
      );
    }
  }
  async refresh() {
    this.tickets.set(await this.get<Ticket[]>('tickets?queue=' + this.queue.value));
  }
  async search() {
    this.customers.set(
      await this.get<CustomerView[]>('customers?query=' + encodeURIComponent(this.query.value)),
    );
  }
  async choose(row: CustomerView) {
    if (this.intake.dirty && !(await this.dialogs.open('Discard the current intake draft?')))
      return;
    this.selected.set(row);
    this.parent.set(null);
    this.intake.reset();
    this.intake.controls.siteId.setValue(row.sites[0]?.id ?? '');
  }
  async create(confirmDuplicate = false) {
    try {
      const id = await this.post('customers', { ...this.customer.getRawValue(), confirmDuplicate });
      this.duplicate.set(false);
      this.query.setValue(this.customer.controls.email.value || this.customer.controls.phone.value);
      this.sites.clear();
      this.sites.push(this.newSite());
      this.customer.reset();
      await this.search();
      const row = this.customers().find((r) => r.customer.id === id);
      if (row) await this.choose(row);
    } catch (e) {
      this.duplicate.set(e instanceof HttpErrorResponse && e.status === 409);
      throw e;
    }
  }
  async open() {
    const id = await this.post('tickets', {
      ...this.intake.getRawValue(),
      customerId: this.selected()!.customer.id,
      repeatOf: this.parent()?.id,
    });
    this.intake.reset();
    this.selected.set(null);
    await this.refresh();
    this.updated.emit();
    await this.show(id);
  }
  async closeTicket() {
    if (
      this.busy() ||
      (this.note.dirty && !(await this.dialogs.open('Discard unsaved ticket text?')))
    )
      return;
    this.note.reset();
    this.detail.set(null);
    this.changed.emit(!!this.report() || this.customer.dirty || this.intake.dirty);
  }
  async show(id: string) {
    if (this.note.dirty && !(await this.dialogs.open('Discard unsaved ticket text?'))) return;
    this.note.reset();
    this.detail.set(null);
    this.history.set([]);
    const ticket = await this.get<Ticket>('tickets/' + id);
    const entries = await this.get<Entry[]>('tickets/' + id + '/entries');
    this.deliveries.set(await this.get<Delivery[]>('tickets/' + id + '/deliveries'));
    this.evidence.set(await this.get<string[]>('tickets/' + id + '/evidence'));
    this.detail.set(ticket);
    this.history.set(entries);
    this.more.set(entries.length === 30);
  }
  async record() {
    const t = this.detail()!;
    const data = this.note.getRawValue();
    const path = ['Triage', 'Cancel', 'Resolve', 'Close', 'Reopen', 'Resume'].includes(data.action)
      ? 'transitions'
      : 'entries';
    await this.post('tickets/' + t.id + '/' + path, { ...data, version: t.version });
    this.note.reset();
    await this.refresh();
    this.updated.emit();
    await this.show(t.id);
  }
  searchCustomers() {
    this.run(() => this.search());
  }
  saveCustomer(confirm = false) {
    this.run(() => this.create(confirm));
  }
  logTicket() {
    this.run(() => this.open());
  }
  reload() {
    this.resetFilters();
    this.run(() => this.refresh());
  }
  inspect(id: string) {
    this.run(() => this.show(id));
  }
  submit() {
    this.run(() => this.record());
  }
}
