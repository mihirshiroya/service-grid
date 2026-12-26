import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from './app.routes';

it('loads the workspace at the root route', async () => {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideRouter(routes)] });
  const harness = await RouterTestingHarness.create('/');
  expect(harness.routeNativeElement?.querySelector('h1')?.textContent).toBe('ServiceGrid');
});

import { ink } from './branding';
it('selects contrasting preview text', () => {
  expect(ink('#ffffff')).toBe('#000000');
  expect(ink('#006c60')).toBe('#ffffff');
});
