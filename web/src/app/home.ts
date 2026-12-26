import { Component } from '@angular/core';
import { MatCardModule } from '@angular/material/card';

@Component({
  imports: [MatCardModule],
  template:
    '<main><mat-card><mat-card-content><h1>ServiceGrid</h1>Development workspace</mat-card-content></mat-card></main>',
})
export class Home {}
