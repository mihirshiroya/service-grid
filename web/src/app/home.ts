import { Component, inject, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { Api } from './api/api';
import { getStatus } from './api/functions';
@Component({
  imports: [MatCardModule],
  template:
    '<main><mat-card><mat-card-content><h1>ServiceGrid</h1><p role="status">API {{state()}}</p></mat-card-content></mat-card></main>',
})
export class Home {
  readonly state = signal('connecting');
  constructor() {
    inject(Api)
      .invoke(getStatus)
      .then(
        (result) => this.state.set(result.state),
        () => this.state.set('unavailable'),
      );
  }
}
