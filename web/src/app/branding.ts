import { Control } from './ui/controls';
import { Component, inject, input, output, signal, OnInit } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Profile } from './api/models';

export function ink(hex: string) {
  if (!/^#[0-9a-f]{6}$/i.test(hex)) return '#ffffff';
  const [r, g, b] = [1, 3, 5].map((i) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255;
    return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b > 0.179 ? '#000000' : '#ffffff';
}
@Component({
  selector: 'app-branding',
  imports: [Control, ReactiveFormsModule],
  templateUrl: './branding.html',
})
export class Branding implements OnInit {
  readonly profile = input.required<Profile>();
  readonly save = output<Profile>();
  readonly changed = output<void>();
  readonly logo = signal<string | null>(null);
  readonly error = signal('');
  readonly ink = ink;
  readonly days = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];
  private fb = inject(FormBuilder).nonNullable;
  readonly hours = this.fb.record<string>({});
  readonly form = this.fb.group({
    displayName: ['', Validators.required],
    legalName: ['', Validators.required],
    timezone: ['', Validators.required],
    support: ['', [Validators.email, Validators.required]],
    accent: '#006c60',
    holidays: '',
    hours: this.hours,
  });
  ngOnInit() {
    const p = this.profile();
    for (const day of this.days) this.hours.addControl(day, this.fb.control(p.hours[day] ?? ''));
    this.form.patchValue({ ...p, holidays: p.holidays.join(', ') });
    this.logo.set(p.logo);
  }
  upload(file?: File) {
    if (!file) return;
    this.changed.emit();
    if (file.type !== 'image/png' || file.size > 131072) {
      this.error.set('Choose a PNG up to 128 KB.');
      return;
    }
    const reader = new FileReader();
    reader.onload = () => {
      this.error.set('');
      this.logo.set(String(reader.result).split(',')[1]);
    };
    reader.readAsDataURL(file);
  }
  submit() {
    const data = this.form.getRawValue();
    this.save.emit({
      ...data,
      version: this.profile().version,
      logo: this.logo(),
      hours: Object.fromEntries(Object.entries(data.hours).filter(([, v]) => v)),
      holidays: data.holidays
        .split(',')
        .map((v) => v.trim())
        .filter(Boolean),
    });
  }
}
