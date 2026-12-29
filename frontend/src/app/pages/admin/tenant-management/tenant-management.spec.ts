import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { of, throwError } from 'rxjs';
import { TenantManagement as TenantManagementService } from '../../../services/tenant-management';
import { provideTestApp } from '../../../testing/test-providers';
import { TenantManagement } from './tenant-management';

describe('TenantManagement', () => {
  const tenant = { id: 7, name: 'Misspelled', isActive: false };
  const service = { getTenants: vi.fn(), deleteTenant: vi.fn() };
  const open = vi.fn();
  let page: TenantManagement;

  beforeEach(async () => {
    localStorage.clear();
    vi.resetAllMocks();
    service.getTenants.mockReturnValue(of({ items: [tenant], totalCount: 1, page: 1, pageSize: 25 }));
    TestBed.configureTestingModule({
      imports: [TenantManagement],
      providers: [...provideTestApp(), { provide: TenantManagementService, useValue: service }, { provide: MatDialog, useValue: { open } }],
    });
    const fixture = TestBed.createComponent(TenantManagement);
    page = fixture.componentInstance;
    await fixture.whenStable();
    service.getTenants.mockClear();
  });

  const answer = (confirmed: boolean) => open.mockReturnValue({ afterClosed: () => of(confirmed) });

  it('deletes a tenant after confirming, and loads the list again', () => {
    answer(true);
    service.deleteTenant.mockReturnValue(of(undefined));
    page.deleteTenant(tenant);
    expect(service.deleteTenant).toHaveBeenCalledWith(7);
    expect(service.getTenants).toHaveBeenCalledTimes(1);
  });

  it('deletes nothing when cancelled', () => {
    answer(false);
    page.deleteTenant(tenant);
    expect(service.deleteTenant).not.toHaveBeenCalled();
  });

  it('shows why the server refused', () => {
    answer(true);
    service.deleteTenant.mockReturnValue(throwError(() => ({ error: 'It has data' })));
    page.deleteTenant(tenant);
    expect(page.errorMessage()).toBe('It has data');
    expect(service.getTenants).not.toHaveBeenCalled();
  });
});
