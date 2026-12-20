import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { SocialLogin } from './social-login';

describe('SocialLogin', () => {
  let fixture: ComponentFixture<SocialLogin>;
  let component: SocialLogin;
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SocialLogin],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })
      ]
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(SocialLogin);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('renders nothing when the server has no extra sign-in method configured', async () => {
    http.expectOne('/api/auth/providers').flush({ googleClientId: null, facebookAppId: null, phone: false });
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('.social')).toBeNull();
  });

  it('signs in by phone: sends the code, then verifies it with the optional name', async () => {
    http.expectOne('/api/auth/providers').flush({ googleClientId: null, facebookAppId: null, phone: true });
    await fixture.whenStable();
    let signedIn = false;
    component.authenticated.subscribe(() => (signedIn = true));

    component.openPhone();
    component.phoneForm.setValue({ phoneNumber: '+57 300 123 4567', displayName: 'Luis' });
    component.sendCode();
    const start = http.expectOne('/api/auth/phone/start');
    expect(start.request.body).toEqual({ phoneNumber: '+57 300 123 4567' });
    start.flush(null, { status: 204, statusText: 'No Content' });
    expect(component.phoneStep()).toBe('code');

    component.codeForm.setValue({ code: '123456' });
    component.verifyCode();
    const verify = http.expectOne('/api/auth/phone/verify');
    expect(verify.request.body).toEqual({ phoneNumber: '+57 300 123 4567', code: '123456', displayName: 'Luis' });
    verify.flush({ token: 't', userId: 'u', displayName: 'Luis', role: 'Player' });
    expect(signedIn).toBe(true);
  });

  it('shows the server message when the code is wrong', async () => {
    http.expectOne('/api/auth/providers').flush({ googleClientId: null, facebookAppId: null, phone: true });
    await fixture.whenStable();
    component.openPhone();
    component.phoneForm.setValue({ phoneNumber: '+573001234567', displayName: '' });
    component.sendCode();
    http.expectOne('/api/auth/phone/start').flush(null, { status: 204, statusText: 'No Content' });

    component.codeForm.setValue({ code: '000000' });
    component.verifyCode();
    http.expectOne('/api/auth/phone/verify').flush({ title: 'The code is wrong or has expired.' }, { status: 401, statusText: 'Unauthorized' });
    expect(component.errorMessage()).toBe('The code is wrong or has expired.');
    expect(component.busy()).toBe(false);
  });
});
