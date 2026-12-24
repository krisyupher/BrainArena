import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component, input } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { MatchResults } from './match-results';
import { RoomHubService } from '../../../core/services/room-hub.service';
import { Chat } from '../chat/chat';

/** Chat has its own spec; here it would only add hub/HTTP traffic unrelated to the results. */
@Component({ selector: 'app-chat', template: '' })
class ChatStub {
  readonly roomId = input.required<string>();
  readonly canSend = input(true);
}

describe('MatchResults', () => {
  let component: MatchResults;
  let fixture: ComponentFixture<MatchResults>;
  let httpMock: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [MatchResults],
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
          useValue: { joinAsSpectator: () => Promise.resolve(), leaveAsSpectator: vi.fn().mockResolvedValue(undefined) }
        }
      ]
    })
      .overrideComponent(MatchResults, { remove: { imports: [Chat] }, add: { imports: [ChatStub] } })
      .compileComponents();

    httpMock = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(MatchResults);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  afterEach(() => httpMock.verify());

  it('should create and load results', () => {
    expect(component).toBeTruthy();
    httpMock.expectOne('/api/rooms/room-1/results').flush({
      matchId: 'm1',
      roomId: 'room-1',
      roomName: 'Test Room',
      ranking: [],
      review: []
    });
    expect(component.loading()).toBe(false);
  });

  it('shows a generic error and way back when results are unavailable', () => {
    httpMock.expectOne('/api/rooms/room-1/results').flush({}, { status: 404, statusText: 'Not found' });
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('[role="alert"]')).toBeTruthy();
    expect(fixture.nativeElement.querySelector('.back-link')).toBeTruthy();
    expect(fixture.nativeElement.querySelector('.ranking')).toBeNull();
  });

  it('shows the Elo change for rated players only', () => {
    httpMock.expectOne('/api/rooms/room-1/results').flush({
      matchId: 'm1',
      roomId: 'room-1',
      roomName: 'Ranked',
      ranking: [
        { userId: 'a', displayName: 'Ana', score: 300, rank: 1, ratingBefore: 1200, ratingAfter: 1220 },
        { userId: 'b', displayName: 'Beto', score: 100, rank: 2, ratingBefore: 1200, ratingAfter: 1180 },
        { userId: 'c', displayName: 'Guest', score: 50, rank: 3, ratingBefore: null, ratingAfter: null }
      ],
      review: []
    });
    fixture.detectChanges();

    const rows = (fixture.nativeElement as HTMLElement).querySelectorAll('.ranking li');
    expect(rows[0].querySelector('.rating-change.up')?.textContent?.trim()).toBe('+20');
    expect(rows[1].querySelector('.rating-change.down')?.textContent?.trim()).toBe('−20');
    expect(rows[2].querySelector('.rating-change')).toBeNull();
  });
});
