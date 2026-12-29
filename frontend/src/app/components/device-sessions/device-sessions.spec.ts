import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { of } from 'rxjs';
import { provideTestApp } from '../../testing/test-providers';
import { DeviceSessions } from './device-sessions';

const phone = { id: 'a', deviceName: 'Pixel 9', createdAt: '2026-12-01T10:00:00Z', lastUsedAt: '2026-12-28T10:00:00Z' };

describe('DeviceSessions', () => {
  function create(devices: unknown[], confirmed = true) {
    TestBed.configureTestingModule({
      imports: [DeviceSessions],
      providers: [...provideTestApp(), { provide: MatDialog, useValue: { open: () => ({ afterClosed: () => of(confirmed) }) } }],
    });
    const fixture = TestBed.createComponent(DeviceSessions);
    fixture.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    http.expectOne((r) => r.url.endsWith('/user/devices')).flush(devices);
    fixture.detectChanges();
    return { fixture, http, text: () => (fixture.nativeElement as HTMLElement).textContent!.trim() };
  }

  it('shows nothing when there are no phones', () => expect(create([]).text()).toBe(''));

  it('removes a phone from the list once the API has signed it out', () => {
    const { fixture, http, text } = create([phone]);
    expect(text()).toContain('Pixel 9');

    fixture.nativeElement.querySelector('button').click();
    http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/user/devices/a')).flush(null);
    fixture.detectChanges();

    expect(text()).toBe('');
  });

  it('does nothing when the question is answered with no', () => {
    const { fixture, http } = create([phone], false);
    fixture.nativeElement.querySelector('button').click();
    http.expectNone((r) => r.method === 'DELETE');
  });
});
