import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { Subject } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { Lobby } from './lobby';
import { RoomHubService } from '../../core/services/room-hub.service';

describe('Lobby', () => {
  let component: Lobby;
  let fixture: ComponentFixture<Lobby>;
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Lobby],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } }),
        {
          provide: RoomHubService,
          useValue: {
            roomListChanged: new Subject<void>(),
            tournamentListChanged: new Subject<void>(),
            connect: () => Promise.resolve(),
            disconnect: () => Promise.resolve()
          }
        }
      ]
    }).compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(Lobby);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  afterEach(() => httpMock.verify());

  const flushCatalog = (products: object[] = []) =>
    httpMock.expectOne('/api/store/products').flush({ products, paymentMode: 'Simulated', freeMinutesPerDay: 20 });

  it('accepts an invitation once and only navigates after membership is confirmed', () => {
    httpMock.expectOne('/api/rooms').flush([]);
    httpMock.expectOne('/api/tournaments').flush([]);
    flushCatalog();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    component.joinPrivate('ABC234');
    httpMock.expectNone('/api/rooms/join-by-code');
    vi.spyOn(TestBed.inject(AuthService), 'isRegistered').mockReturnValue(true);
    component.joinPrivate('xyz');
    expect(component.invitationError()).toBe('lobby.invalidCode');
    component.joinPrivate(' abc234 ');
    component.joinPrivate('ABC234');
    const first = httpMock.expectOne('/api/rooms/join-by-code');
    expect(first.request.method).toBe('POST');
    expect(first.request.body).toEqual({ code: 'ABC234' });
    first.flush({}, { status: 404, statusText: 'Not found' });
    expect(component.joiningPrivate()).toBe(false);
    expect(navigate).not.toHaveBeenCalled();
    component.joinPrivate('ABC234');
    httpMock.expectOne('/api/rooms/join-by-code').flush({ id: 'invite-room' });
    expect(navigate).toHaveBeenCalledWith(['/rooms', 'invite-room']);
  });

  it('does not advertise purchases for exhausted games when checkout is offline', () => {
    httpMock.expectOne('/api/rooms').flush([]);
    httpMock.expectOne('/api/tournaments').flush([]);
    httpMock.expectOne('/api/store/products').flush({ products: [], paymentMode: 'Disabled', freeMinutesPerDay: 20 });
    expect(component.noTimeLabel()).toBe('store.noTimeLeft');
  });

  it('should create and load the open room list', () => {
    expect(component).toBeTruthy();
    httpMock.expectOne('/api/rooms').flush([]);
    httpMock.expectOne('/api/tournaments').flush([]);
    flushCatalog();
    expect(component.loading()).toBe(false);
  });

  it('splits multiplayer rooms into a live spectator row and an open-rooms row', () => {
    const room = (id: string, status: string, kind = 'Multiplayer') => ({
      id, name: id, topic: 'Math', gameMode: 'multiple-choice', questionCount: 10, secondsPerQuestion: 20,
      playerCount: 2, maxPlayers: 4, status, isPrivate: false, kind, difficulty: 'Medium'
    });
    httpMock.expectOne('/api/rooms').flush([
      room('live', 'InProgress'), room('open', 'Waiting'), room('solo', 'InProgress', 'Solitary')
    ]);
    httpMock.expectOne('/api/tournaments').flush([]);
    flushCatalog();

    expect(component.liveRooms().map((r) => r.id)).toEqual(['live']);
    expect(component.waitingRooms().map((r) => r.id)).toEqual(['open']);
    expect(component.liveCount('multiple-choice')).toBe(1);
  });

  it('lists every game in "My games": owned first, out of free time last and sent to the store', () => {
    httpMock.expectOne('/api/rooms').flush([]);
    httpMock.expectOne('/api/tournaments').flush([]);
    const game = (key: string, owned: boolean, freeSecondsLeft: number | null) =>
      ({ key, name: key, priceCop: 9900, owned, kind: 'Game', freeSecondsLeft });
    flushCatalog([
      game('multiple-choice', false, 0),
      game('calculation', false, 600),
      game('equations', true, null),
      { key: 'theme-neon', name: 'Neón', priceCop: 11900, owned: false, kind: 'Theme', freeSecondsLeft: null }
    ]);

    const games = component.myGames();
    expect(games.length).toBe(6);
    expect(games[0]).toEqual({ mode: 'equations', state: 'owned', minutesLeft: 0 });
    expect(games[games.length - 1].mode).toBe('multiple-choice');
    expect(component.access('calculation')).toEqual({ mode: 'calculation', state: 'free', minutesLeft: 10 });

    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    component.playGame(component.access('multiple-choice'));
    expect(navigate).toHaveBeenCalledWith(['/tienda']);
    expect(component.showCreateForm()).toBe(false);

    component.playGame(component.access('calculation'));
    expect(component.showCreateForm()).toBe(true);
    expect(component.createMode()).toBe('calculation');
    // Not signed in in this test, so only solo practice is offered.
    expect(component.createKind()).toBe('solitary');
    httpMock.match(() => true).forEach((req) => req.flush({ products: [], paymentMode: 'Simulated', freeMinutesPerDay: 20 }));
  });
});
