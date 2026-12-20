import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { Register } from './register';

describe('Register', () => {
  let component: Register;
  let fixture: ComponentFixture<Register>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Register],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(Register);
    component = fixture.componentInstance;
    await fixture.whenStable();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });
});

describe('Register password confirmation', () => {
  it('is invalid until both passwords match', async () => {
    await TestBed.configureTestingModule({
      imports: [Register],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })
      ]
    }).compileComponents();
    const component = TestBed.createComponent(Register).componentInstance;

    component.form.setValue({ displayName: 'Ana', email: 'ana@example.com', password: 'password123', confirmPassword: 'password124' });
    expect(component.form.hasError('passwordMismatch')).toBe(true);
    expect(component.passwordsMismatch()).toBe(true);

    component.form.controls.confirmPassword.setValue('password123');
    expect(component.form.valid).toBe(true);
    expect(component.passwordsMismatch()).toBe(false);
  });
});
