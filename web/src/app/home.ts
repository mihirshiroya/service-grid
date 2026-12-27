import { Control, Picker, Dialogs } from './ui/controls';
import { BillingView } from './api/models';
import { Dispatch } from './dispatch';
import { Team } from './team';
import { Desk } from './desk';
import { Branding } from './branding';
import { Profile } from './api/models';
import { Component, computed, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { Api } from './api/api';
import { getStatus, getWorkspace } from './api/functions';
import { Employee, Workspace, Receipt, CreatedCompany } from './api/models';

@Component({
  imports: [Control, Picker, ReactiveFormsModule, Branding, Desk, Team, Dispatch],
  templateUrl: './home.html',
})
export class Home {
  private readonly dialogs = inject(Dialogs);
  readonly report = signal<import('./api/models').Report | null>(null);
  readonly byTechnician = computed(() => {
    const report = this.report();
    if (!report || !['first-visit', 'visits'].includes(report.metric)) return [];
    const groups = new Map<string, { minutes: number[]; count: number; success: number }>();
    for (const row of report.rows) {
      if (!row.technician) continue;
      const group = groups.get(row.technician) ?? { minutes: [] as number[], count: 0, success: 0 };
      group.count++;
      group.success += Number(row.value);
      if (row.minutes != null) group.minutes.push(Number(row.minutes));
      groups.set(row.technician, group);
    }
    return Array.from(groups, ([id, group]) => {
      const sorted = group.minutes.sort((a, b) => a - b);
      const mid = Math.floor(sorted.length / 2);
      const median = sorted.length
        ? ((sorted[mid] + sorted[Math.floor((sorted.length - 1) / 2)]) / 2).toFixed(2)
        : 'Unavailable';
      return { id, count: group.count, success: group.success, median };
    });
  });
  showReport(metric: string, from: string, through: string, cutoff?: string) {
    this.run(async () => {
      const headers = { 'X-Company-ID': this.active!.companyId };
      const params = new URLSearchParams();
      if (from) params.set('from', from);
      if (through) params.set('through', through);
      const path = this.base + '/reports/' + metric + '?';
      if (cutoff) {
        params.set('cutoff', cutoff);
        params.set('csv', 'true');
        const blob = await firstValueFrom(
          this.http.get(path + params, { headers, responseType: 'blob' }),
        );
        const link = document.createElement('a');
        link.href = URL.createObjectURL(blob);
        link.download = metric + '.csv';
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 1000);
      } else {
        this.report.set(null);
        this.report.set(
          await firstValueFrom(
            this.http.get<import('./api/models').Report>(path + params, { headers }),
          ),
        );
      }
    });
  }
  private api = inject(Api);
  private http = inject(HttpClient);
  private fb = inject(FormBuilder).nonNullable;
  private base = '/api/v1';
  private generation = 0;
  private keys = new Map<string, string>();
  readonly billing = signal<BillingView | null>(null);
  pay() {
    this.finance('/payments', {
      ...this.payment.getRawValue(),
      parent: this.payment.value.parent || null,
    });
  }
  readonly draft = this.fb.group({
    ticketId: '',
    series: '',
    year: '',
    supply: 'Local',
    code: '',
    taxable: 0,
    due: '',
    reason: '',
    supplierGstin: '',
    recipientGstin: '',
    place: '',
  });
  readonly payment = this.fb.group({
    billId: '',
    kind: 'Payment',
    amount: 0,
    reason: '',
    reference: '',
    parent: '',
  });
  readonly gateway = signal<import('./api/models').GatewayNotice[] | null>(null);
  loadGateway() {
    this.run(async () => {
      this.gateway.set(
        await firstValueFrom(
          this.http.get<import('./api/models').GatewayNotice[]>(this.base + '/billing/gateway', {
            headers: { 'X-Company-ID': this.active!.companyId },
          }),
        ),
      );
    });
  }
  sourceLines(
    json: string,
  ): { source: string; kind: string; quantity: number; price?: number; visit: string }[] {
    return JSON.parse(json).lines ?? [];
  }
  finance(path = '', body: unknown = null) {
    this.run(async () => {
      if (path) {
        await this.write(path, body);
        if (path === '/payments') this.payment.reset();
        if (path === '/invoices') this.draft.reset();
      }
      this.billing.set(
        await firstValueFrom(
          this.http.get<BillingView>(this.base + '/billing', {
            headers: { 'X-Company-ID': this.active!.companyId },
          }),
        ),
      );
    });
  }
  readonly state = signal('connecting');
  readonly busy = signal(false);
  readonly message = signal('');
  readonly workspace = signal<Workspace | null>(null);
  readonly staff = signal<Employee[]>([]);
  readonly profile = signal<Profile | null>(null);
  readonly loggedOut = signal(false);
  readonly editing = signal(false);
  readonly deskDirty = signal(false);
  readonly teamDirty = signal(false);
  readonly dispatchDirty = signal(false);
  readonly roles = ['Technician', 'Manager', 'Accountant', 'Administrator'];
  readonly setup = this.fb.group({
    displayName: ['', Validators.required],
    legalName: ['', Validators.required],
  });
  readonly invite = this.fb.group({ subject: ['', Validators.required], role: 'Technician' });
  readonly accept = this.fb.group({
    companyId: ['', Validators.required],
    invitationId: ['', Validators.required],
  });
  readonly forms = [this.setup, this.invite, this.accept, this.payment, this.draft];
  readonly shortcuts = computed(() => {
    const role = this.active?.role;
    const reports = ['reports', 'chart-no-axes-combined', 'Reports'];
    const join = ['join', 'mail-plus', 'Join company'];
    if (role === 'Technician')
      return [['agenda', 'truck', 'Visits'], ['attendance', 'clock-3', 'Attendance'], join];
    if (role === 'Accountant') return [['billing', 'receipt-text', 'Billing'], reports, join];
    return [
      ['dispatch', 'calendar-days', 'Dispatch'],
      ['customers', 'contact-round', 'Customers'],
      ['queue', 'clipboard-list', 'Tickets'],
      ['team', 'users-round', 'Team'],
      ['stock', 'boxes', 'Inventory'],
      reports,
    ];
  });
  jump(id: string) {
    const target = document.getElementById(id);
    if (!target) return;
    if (target instanceof HTMLDetailsElement) target.open = true;
    const focus = target.querySelector<HTMLElement>('summary, h2') ?? target;
    focus.tabIndex = focus.tagName === 'SUMMARY' ? 0 : -1;
    focus.focus({ preventScroll: true });
    target.scrollIntoView({ block: 'start' });
  }
  get active() {
    return this.workspace()?.companies.find((c) => c.companyId === this.workspace()?.selected);
  }
  constructor() {
    this.api.invoke(getStatus).then(
      (r) => this.state.set(r.state),
      () => this.state.set('unavailable'),
    );
    this.run(() => this.load());
  }
  private async load() {
    const generation = ++this.generation;
    this.staff.set([]);
    this.profile.set(null);
    this.billing.set(null);
    this.gateway.set(null);
    this.report.set(null);
    this.workspace.set(null);
    const data = await this.api.invoke(getWorkspace);
    if (generation !== this.generation) return;
    this.workspace.set(data);
    if (this.active?.role === 'Administrator') {
      const profile = await firstValueFrom(
        this.http.get<Profile>(this.base + '/settings', {
          headers: { 'X-Company-ID': this.active.companyId },
        }),
      );
      if (generation === this.generation) this.profile.set(profile);
      const rows = await firstValueFrom(
        this.http.get<Employee[]>(this.base + '/employees', {
          headers: { 'X-Company-ID': this.active.companyId },
        }),
      );
      if (generation === this.generation) this.staff.set(rows);
    }
  }
  async run(operation: () => Promise<void>) {
    if (this.busy()) return;
    this.busy.set(true);
    this.message.set('');
    try {
      await operation();
    } catch (e) {
      const status = e instanceof HttpErrorResponse ? e.status : 0;
      if (status === 403) this.billing.set(null);
      this.gateway.set(null);
      this.report.set(null);
      if (status === 401) {
        this.loggedOut.set(true);
        this.workspace.set(null);
        this.staff.set([]);
        this.profile.set(null);
        this.billing.set(null);
        this.gateway.set(null);
        this.report.set(null);
      } else
        this.message.set(
          (
            {
              403: 'Access denied. Check your role and MFA.',
              404: 'Company or invitation unavailable.',
              409: 'Conflict. Check the last administrator or refresh your workspace.',
              412: 'This record changed. Refresh before editing.',
            } as Record<number, string>
          )[status] ?? 'Request failed. Check the details and retry.',
        );
    } finally {
      this.busy.set(false);
    }
  }
  private async write<T>(path: string, body: unknown, method = 'POST') {
    const csrf = await firstValueFrom(
      this.http.get<{ token: string }>(this.base + '/session/csrf'),
    );
    const fingerprint = JSON.stringify([this.active?.companyId, path, body]);
    const key = this.keys.get(fingerprint) ?? crypto.randomUUID();
    this.keys.set(fingerprint, key);
    const result = await firstValueFrom(
      this.http.request<T>(method, this.base + path, {
        body,
        headers: {
          'X-CSRF-TOKEN': csrf.token,
          'Idempotency-Key': key,
          'X-Company-ID': this.active?.companyId ?? '',
        },
      }),
    );
    this.keys.delete(fingerprint);
    return result;
  }
  private async select(companyId: string) {
    this.staff.set([]);
    this.profile.set(null);
    this.billing.set(null);
    this.gateway.set(null);
    this.report.set(null);
    this.workspace.set(null);
    this.keys.clear();
    this.deskDirty.set(false);
    this.teamDirty.set(false);
    this.dispatchDirty.set(false);
    this.editing.set(false);
    this.forms.forEach((f) => f.reset());
    try {
      await this.write('/session/company', { companyId });
    } finally {
      await this.load();
    }
  }
  async switchTo(id: string) {
    if (
      (this.dispatchDirty() ||
        this.teamDirty() ||
        this.deskDirty() ||
        this.editing() ||
        this.forms.some((f) => f.dirty)) &&
      !(await this.dialogs.open('Discard unsaved company and invitation details?'))
    )
      return;
    this.run(() => this.select(id));
  }
  create() {
    this.run(async () => {
      const company = await this.write<CreatedCompany>('/companies/', this.setup.getRawValue());
      await this.select(company.companyId);
    });
  }
  join() {
    this.run(async () => {
      const data = this.accept.getRawValue();
      await this.write('/invitations/accept', data);
      await this.select(data.companyId);
    });
  }
  send() {
    this.run(async () => {
      const result = await this.write<Receipt>('/invitations', this.invite.getRawValue());
      this.invite.reset();
      this.message.set(
        'Share privately within 48 hours. Company ' +
          this.active?.companyId +
          ' · Invitation ' +
          result.id,
      );
    });
  }
  edit(person: Employee, role: string, active: boolean) {
    this.run(async () => {
      await this.write(
        '/employees/' + person.id,
        { role, active, version: person.version },
        'PATCH',
      );
      await this.load();
    });
  }
  saveProfile(profile: Profile) {
    this.run(async () => {
      await this.write('/settings', profile, 'PUT');
      this.editing.set(false);
      await this.load();
      this.message.set('Settings saved.');
    });
  }
}
