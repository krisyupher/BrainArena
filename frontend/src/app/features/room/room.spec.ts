import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { Subject } from 'rxjs';
import { Room } from './room';
import { RoomHubService } from '../../core/services/room-hub.service';

describe('Room', () => {
  let component: Room;
  let fixture: ComponentFixture<Room>;

  const waitingRoom = (names: string[], isPrivate = false) => ({
    id: 'room-1', name: 'Duel', topic: 'Math', maxPlayers: 2, minPlayersToStart: 2, format: 'LeadBy3', questionCount: 10,
    secondsPerQuestion: 20, isPrivate, shareCode: isPrivate ? 'ABC123' : null, status: 'Waiting', hostUserId: 'u-1',
    kind: 'Multiplayer', difficulty: 'Medium', players: names.map((displayName, i) => ({ userId: `u-${i + 1}`, displayName }))
  });

  const serveRoom = (room: object) => {
    TestBed.inject(HttpTestingController).expectOne('/api/rooms/room-1').flush(room);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  afterEach(() => {
    localStorage.removeItem('brainarena.auth');
    vi.useRealTimers();
  });

  beforeEach(async () => {
    localStorage.setItem('brainarena.auth', JSON.stringify({ token: 't', userId: 'u-1', displayName: 'Ana', role: 'Player' }));
    await TestBed.configureTestingModule({
      imports: [Room],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } }),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ id: 'room-1' }) } }
        },
        {
          provide: RoomHubService,
          useValue: {
            roomUpdated: new Subject<void>(),
            matchStarting: new Subject<{ matchId: string; countdownSeconds: number }>(),
            matchResync: new Subject<unknown>(),
            matchSpectatorSync: new Subject<unknown>(),
            matchStartFailed: new Subject<string>(),
            chatMessageReceived: new Subject<unknown>(),
            chatMessageReported: new Subject<string>(),
            reactionSent: new Subject<unknown>(),
            joinRoomGroup: () => Promise.resolve(),
            leaveRoomGroup: () => Promise.resolve(),
            joinAsSpectator: () => Promise.resolve(),
            leaveAsSpectator: () => Promise.resolve(),
            startNow: () => Promise.resolve()
          }
        }
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(Room);
    component = fixture.componentInstance;
    await fixture.whenStable();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('searches for an opponent, with no start button, while alone in the room', () => {
    const el = serveRoom(waitingRoom(['Ana']));

    expect(el.querySelector('.radar')).not.toBeNull();
    expect(el.textContent).toContain('room.searchingOpponent');
    expect(el.textContent).not.toContain('room.startNow');
  });

  it('waits for the invited player in a private room and shows the code', () => {
    const el = serveRoom(waitingRoom(['Ana'], true));

    expect(el.textContent).toContain('room.waitingForInvited');
    expect(el.textContent).toContain('ABC123');
  });

  it('shows the opponent once they join, and the start button only if the match does not start by itself', () => {
    vi.useFakeTimers();
    const el = serveRoom(waitingRoom(['Ana', 'Beto']));

    expect(el.querySelector('.radar')).toBeNull();
    expect(el.querySelector('app-opponent-search')?.textContent).toContain('Beto');
    expect(el.textContent).not.toContain('room.startNow');

    vi.advanceTimersByTime(5000);
    fixture.detectChanges();
    expect(el.querySelector('app-opponent-search')).toBeNull();
    expect(el.textContent).toContain('room.startNow');
  });
});
