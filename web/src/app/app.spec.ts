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
