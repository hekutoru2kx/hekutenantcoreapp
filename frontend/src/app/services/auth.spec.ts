import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { TranslocoService } from '@jsverse/transloco';

import { environment } from '../../environments/environment';
import { provideTestApp } from '../testing/test-providers';
import { Auth } from './auth';
import { Theme } from './theme';

describe('Auth', () => {
  let service: Auth;
  let transloco: TranslocoService;
  let backend: HttpTestingController;

  function start(): void {
    TestBed.configureTestingModule({ providers: provideTestApp() });
    service = TestBed.inject(Auth);
    transloco = TestBed.inject(TranslocoService);
    backend = TestBed.inject(HttpTestingController);
  }

  function signIn(preferredLanguage: string, preferredTheme = 'azure'): void {
    service.login('a@b.co', 'x').subscribe();
    backend.expectOne(`${environment.apiUrl}/auth/login`).flush({
      token: 't', email: 'a@b.co', userName: 'a', mustChangePassword: false, preferredTheme, preferredLanguage,
    });
    TestBed.tick();
  }

  beforeEach(() => localStorage.clear());
  afterEach(() => localStorage.clear());

  it('should be created', () => {
    start();
    expect(service).toBeTruthy();
  });

  it('switches the screen to the saved language at sign-in', () => {
    start();
    signIn('es');
    expect(transloco.getActiveLang()).toBe('es');
  });

  it('keeps the language after a reload', () => {
    start();
    signIn('es');
    TestBed.resetTestingModule();

    start();
    TestBed.tick();
    expect(transloco.getActiveLang()).toBe('es');
  });

  it('keeps the color theme after a reload', () => {
    start();
    signIn('es', 'rose');
    TestBed.resetTestingModule();

    start();
    TestBed.tick();
    expect(TestBed.inject(Theme).colorTheme()).toBe('rose');
  });

  it('saves the language chosen in the navbar when signed in', () => {
    start();
    signIn('en');

    service.setLanguage('es');
    TestBed.tick();

    const request = backend.expectOne(`${environment.apiUrl}/user/language`);
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ language: 'es' });
    expect(transloco.getActiveLang()).toBe('es');
    expect(service.currentUser()?.preferredLanguage).toBe('es');
  });

  it('only switches the screen when nobody is signed in', () => {
    start();
    service.setLanguage('es');

    expect(transloco.getActiveLang()).toBe('es');
    backend.expectNone(`${environment.apiUrl}/user/language`);
  });
});
