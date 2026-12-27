import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { Auth } from '../../services/auth';
import { Theme } from '../../services/theme';
import { Profile } from './profile';
import { provideTestApp } from '../../testing/test-providers';

describe('Profile', () => {
  let component: Profile;
  let fixture: ComponentFixture<Profile>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Profile],
      providers: provideTestApp(),
    }).compileComponents();

    fixture = TestBed.createComponent(Profile);
    component = fixture.componentInstance;
    await fixture.whenStable();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('applies the saved color theme and keeps it in the stored session', () => {
    const auth = TestBed.inject(Auth);
    auth.currentUser.set({
      email: 'a@b.co', userName: 'a', mustChangePassword: false, preferredTheme: 'azure',
    } as ReturnType<typeof auth.currentUser>);
    component.form.patchValue({ userName: 'a', email: 'a@b.co', preferredTheme: 'rose' });

    component.onSubmit();
    TestBed.inject(HttpTestingController)
      .expectOne(r => r.method === 'PUT' && r.url.endsWith('/user/profile')).flush(null);
    TestBed.tick();

    expect(TestBed.inject(Theme).colorTheme()).toBe('rose');
    expect(auth.currentUser()?.preferredTheme).toBe('rose');
    localStorage.clear();
  });
});
