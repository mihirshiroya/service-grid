import { Dialogs, DialogPanel } from './ui/controls';
import { Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, DialogPanel],
  templateUrl: './app.html',
  styleUrl: './app.css',
})
export class App {
  readonly dialogs = inject(Dialogs);
}
