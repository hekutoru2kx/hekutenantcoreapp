import { HttpClient, HttpErrorResponse, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { provideTestApp } from '../testing/test-providers';
import { authInterceptor } from './auth-interceptor';

describe('authInterceptor error bodies', () => {
  let backend: HttpTestingController;
  let received: HttpErrorResponse | undefined;

  beforeEach(() => {
    received = undefined;
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([authInterceptor])), ...provideTestApp().slice(1)],
    });
    backend = TestBed.inject(HttpTestingController);
    TestBed.inject(HttpClient).get('/api/x').subscribe({ error: (err) => (received = err) });
  });

  it('keeps the text the API wrote for the user', () => {
    backend.expectOne('/api/x').flush('Usuario no encontrado', { status: 400, statusText: 'Bad Request' });
    expect(received?.error).toBe('Usuario no encontrado');
    expect(received?.status).toBe(400);
  });

  it('drops validation details, so screens show their own translated message', () => {
    backend.expectOne('/api/x').flush({ title: 'One or more validation errors occurred.' }, { status: 400, statusText: 'Bad Request' });
    expect(received?.error).toBeNull();
  });

  it('drops an HTML error page', () => {
    backend.expectOne('/api/x').flush('<!DOCTYPE html><html></html>', { status: 503, statusText: 'Unavailable' });
    expect(received?.error).toBeNull();
    expect(received?.status).toBe(503);
  });

  it('drops the browser event of a network failure', () => {
    backend.expectOne('/api/x').error(new ProgressEvent('error'));
    expect(received?.error).toBeNull();
    expect(received?.status).toBe(0);
  });
});
