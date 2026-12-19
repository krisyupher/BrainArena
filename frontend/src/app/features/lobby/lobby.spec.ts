import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { Subject } from 'rxjs';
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

  it('should create and load the open room list', () => {
    expect(component).toBeTruthy();
    httpMock.expectOne('/api/rooms').flush([]);
    httpMock.expectOne('/api/tournaments').flush([]);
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

    expect(component.liveRooms().map((r) => r.id)).toEqual(['live']);
    expect(component.waitingRooms().map((r) => r.id)).toEqual(['open']);
    expect(component.liveCount('multiple-choice')).toBe(1);
  });

  it('keeps the featured game out of the carousel and presets the create form from a game card', () => {
    httpMock.expectOne('/api/rooms').flush([]);
    httpMock.expectOne('/api/tournaments').flush([]);

    expect(component.otherModes).not.toContain(component.featuredMode);
    component.openCreate('simon-memory');
    expect(component.showCreateForm()).toBe(true);
    expect(component.createMode()).toBe('simon-memory');
    // Not signed in in this test, so only solo practice is offered.
    expect(component.createKind()).toBe('solitary');
    httpMock.match(() => true).forEach((req) => req.flush({ products: [], paymentMode: 'Simulated' }));
  });
});
