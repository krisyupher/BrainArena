import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { App } from './app';
import { signal } from '@angular/core';
import { Subject } from 'rxjs';
import { HubConnectionState, RoomHubService } from './core/services/room-hub.service';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } }),
        {
          // The hub connects unconditionally on bootstrap now (spectator mode) — stub it out so
          // this test doesn't attempt a real SignalR handshake against a relative URL.
          provide: RoomHubService,
          useValue: {
            connect: () => Promise.resolve(),
            disconnect: () => Promise.resolve(),
            retry: () => Promise.resolve(),
            connectionState: signal<HubConnectionState>('connected'),
            reconnected: new Subject<void>()
          }
        }
      ]
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    expect(fixture.componentInstance).toBeTruthy();
  });

  it('tells the user while the live connection is reconnecting, and when it is lost', () => {
    const fixture = TestBed.createComponent(App);
    const hub = TestBed.inject(RoomHubService);
    hub.connectionState.set('reconnecting');
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('.connection-banner')).toBeTruthy();

    hub.connectionState.set('lost');
    fixture.detectChanges();
    const lost = (fixture.nativeElement as HTMLElement).querySelector('.connection-banner.lost');
    expect(lost?.querySelector('button')).toBeTruthy();

    hub.connectionState.set('connected');
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).querySelector('.connection-banner')).toBeNull();
  });

  it('should render the header', () => {
    const fixture = TestBed.createComponent(App);
    fixture.detectChanges();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.app-header')).toBeTruthy();
  });
});
