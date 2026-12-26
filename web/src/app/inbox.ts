import { Component, OnInit, OnDestroy, input, signal } from '@angular/core';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Notice } from './api/models';
@Component({
  selector: 'app-inbox',
  template: `<details>
    <summary>Assignment updates · {{ status() }}</summary>
    @for (n of rows(); track n.position) {
      <p>{{ n.message }} · {{ stamp(n.createdAt) }}</p>
    } @empty {
      <p>No updates yet.</p>
    }
  </details>`,
})
export class Inbox implements OnInit, OnDestroy {
  readonly company = input.required<string>();
  readonly zone = input.required<string>();
  readonly rows = signal<Notice[]>([]);
  readonly status = signal('Connecting');
  private alive = true;
  private timer?: ReturnType<typeof setTimeout>;
  private connection = new HubConnectionBuilder()
    .withUrl('/hubs/inbox')
    .configureLogging(LogLevel.None)
    .build();
  stamp(value: string) {
    return new Intl.DateTimeFormat('en-IN', {
      dateStyle: 'medium',
      timeStyle: 'short',
      timeZone: this.zone(),
    }).format(new Date(value));
  }
  ngOnInit() {
    this.connection.onclose(() => this.retry());
    void this.start();
  }
  private retry() {
    if (!this.alive) return;
    this.status.set('Reconnecting');
    clearTimeout(this.timer);
    this.timer = setTimeout(() => void this.start(), 5000);
  }
  private async start() {
    try {
      await this.connection.start();
      if (!this.alive) {
        await this.connection.stop();
        return;
      }
      this.status.set('Live');
      this.connection
        .stream<Notice>('Watch', this.company(), Number(this.rows()[0]?.position ?? 0))
        .subscribe({
          next: (n) => {
            if (this.alive) this.rows.update((rows) => [n, ...rows].slice(0, 50));
          },
          error: () => void this.connection.stop(),
          complete: () => void this.connection.stop(),
        });
    } catch {
      this.retry();
    }
  }
  ngOnDestroy() {
    this.alive = false;
    clearTimeout(this.timer);
    void this.connection.stop();
  }
}
