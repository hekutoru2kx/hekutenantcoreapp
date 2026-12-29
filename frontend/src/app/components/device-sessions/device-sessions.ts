import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { environment } from '../../../environments/environment';
import { ConfirmDialog } from '../confirm-dialog/confirm-dialog';

export interface DeviceSession {
  id: string;
  deviceName: string;
  createdAt: string;
  lastUsedAt: string;
}

// The phones where the user stays signed in, with a way to sign out a lost one. Without phones it
// shows nothing.
@Component({
  selector: 'app-device-sessions',
  imports: [DatePipe, MatButtonModule, MatCardModule, MatIconModule, TranslocoModule],
  template: `
    @if (devices().length || errorMessage()) {
      <mat-card>
        <mat-card-header>
          <mat-icon mat-card-avatar>smartphone</mat-icon>
          <mat-card-title>{{ 'devices.title' | transloco }}</mat-card-title>
          <mat-card-subtitle>{{ 'devices.hint' | transloco }}</mat-card-subtitle>
        </mat-card-header>
        <mat-card-content>
          @if (errorMessage()) {
            <p class="error" role="alert">{{ errorMessage() }}</p>
          }
          @for (device of devices(); track device.id) {
            <div class="device">
              <div>
                <strong>{{ device.deviceName }}</strong>
                <div>{{ 'devices.lastUsed' | transloco: { date: device.lastUsedAt | date: 'yyyy-MM-dd HH:mm' } }}</div>
              </div>
              <button mat-stroked-button type="button" (click)="signOut(device)">{{ 'devices.signOut' | transloco }}</button>
            </div>
          }
        </mat-card-content>
      </mat-card>
    }
  `,
  styles: `
    .device { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 8px 0; }
    .error { color: var(--mat-sys-error); }
  `,
})
export class DeviceSessions implements OnInit {
  private http = inject(HttpClient);
  private dialog = inject(MatDialog);
  private transloco = inject(TranslocoService);
  private url = `${environment.apiUrl}/user/devices`;

  devices = signal<DeviceSession[]>([]);
  errorMessage = signal('');

  ngOnInit(): void {
    this.http.get<DeviceSession[]>(this.url).subscribe({
      next: (devices) => this.devices.set(devices),
      error: (err) => this.errorMessage.set(err.error || this.transloco.translate('common.loadError')),
    });
  }

  signOut(device: DeviceSession): void {
    this.dialog
      .open(ConfirmDialog, {
        data: {
          title: this.transloco.translate('devices.signOut'),
          message: this.transloco.translate('devices.signOutMessage', { name: device.deviceName }),
          confirmLabel: this.transloco.translate('devices.signOut'),
          cancelLabel: this.transloco.translate('devices.cancel'),
        },
      })
      .afterClosed()
      .subscribe((confirmed) => {
        if (confirmed !== true) return;
        this.http.delete(`${this.url}/${device.id}`).subscribe({
          next: () => {
            this.errorMessage.set('');
            this.devices.update((all) => all.filter((d) => d.id !== device.id));
          },
          error: (err) => this.errorMessage.set(err.error || this.transloco.translate('common.saveError')),
        });
      });
  }
}
