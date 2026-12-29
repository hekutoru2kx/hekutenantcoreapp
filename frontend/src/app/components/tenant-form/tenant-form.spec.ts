import { TestBed } from '@angular/core/testing';
import en from '../../../../public/i18n/en.json';
import es from '../../../../public/i18n/es.json';
import { provideTestApp } from '../../testing/test-providers';
import { TenantForm } from './tenant-form';

describe('TenantForm', () => {
  it('offers only types the server knows, each with a text, and starts with one of them', async () => {
    await TestBed.configureTestingModule({ imports: [TenantForm], providers: provideTestApp() }).compileComponents();
    const form = TestBed.createComponent(TenantForm).componentInstance;

    // The backend's TenantType enum.
    expect(form.tenantTypes).toEqual(['Standard', 'Enterprise', 'Other']);
    expect(form.tenantTypes).toContain(form.form.value.tenantType);
    for (const texts of [es, en]) {
      for (const type of form.tenantTypes) expect(Object.keys(texts.tenants)).toContain(`type_${type}`);
    }
  });
});
