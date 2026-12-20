import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { Ranking, STARTING_RATING } from './ranking';
import { Leaderboard, PlayerRatings } from '../../core/models/rating.model';
import { GAME_MODES } from '../../core/models/room.model';

const AUTH_STORAGE_KEY = 'brainarena.auth';

const overallBoard: Leaderboard = {
  scope: 'overall',
  entries: [
    { rank: 1, userId: 'u-2', displayName: 'Ana', rating: 1450, gamesPlayed: 40, provisional: false },
    { rank: 2, userId: 'u-1', displayName: 'Player', rating: 1230, gamesPlayed: 4, provisional: true }
  ]
};

const myRatings: PlayerRatings = {
  userId: 'u-1',
  displayName: 'Player',
  overallRating: 1230,
  totalGames: 4,
  provisional: true,
  modes: [{ gameMode: 'calculation', rating: 1230, peakRating: 1250, gamesPlayed: 4, wins: 3, provisional: true }]
};

let queryParams: Record<string, string> = {};

async function createRanking(): Promise<{ fixture: ComponentFixture<Ranking>; http: HttpTestingController }> {
  await TestBed.configureTestingModule({
    imports: [Ranking],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } }),
      { provide: ActivatedRoute, useFactory: () => ({ snapshot: { queryParamMap: convertToParamMap(queryParams) } }) }
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(Ranking);
  fixture.detectChanges();
  return { fixture, http: TestBed.inject(HttpTestingController) };
}

function signIn(): void {
  localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ token: 't', userId: 'u-1', displayName: 'Player', role: 'Player' }));
}

describe('Ranking', () => {
  beforeEach(() => {
    localStorage.removeItem(AUTH_STORAGE_KEY);
    queryParams = {};
  });

  afterEach(() => localStorage.removeItem(AUTH_STORAGE_KEY));

  it('shows the public overall leaderboard to an anonymous visitor without asking for personal ratings', async () => {
    const { fixture, http } = await createRanking();
    http.expectOne((r) => r.url === '/api/ratings/leaderboard/overall').flush(overallBoard);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelectorAll('.leaderboard li').length).toBe(2);
    expect(el.querySelector('.my-ratings')).toBeNull();
    expect(el.querySelector('.ranking-login-hint')).not.toBeNull();
    http.verify();
  });

  it('lists every game for a signed-in player, unplayed ones at the provisional starting rating', async () => {
    signIn();
    const { fixture, http } = await createRanking();
    http.expectOne((r) => r.url === '/api/ratings/leaderboard/overall').flush(overallBoard);
    http.expectOne('/api/ratings/me').flush(myRatings);
    fixture.detectChanges();

    const rows = fixture.componentInstance.myModes();
    expect(rows.length).toBe(GAME_MODES.length);
    expect(rows[0]).toMatchObject({ gameMode: 'calculation', rating: 1230, gamesPlayed: 4 });
    expect(rows.slice(1).every((r) => r.rating === STARTING_RATING && r.provisional && r.gamesPlayed === 0)).toBe(true);

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.overall-value')?.textContent).toContain('1230');
    expect(el.querySelector('.leaderboard li.me')?.textContent).toContain('Player');
    http.verify();
  });

  it('opens on the scope from the query string and ignores a late answer for a tab already left', async () => {
    queryParams = { scope: 'calculation' };
    const { fixture, http } = await createRanking();
    const first = http.expectOne((r) => r.url === '/api/ratings/leaderboard/calculation');

    fixture.componentInstance.selectScope('overall');
    const second = http.expectOne((r) => r.url === '/api/ratings/leaderboard/overall');
    second.flush(overallBoard);
    first.flush({ scope: 'calculation', entries: [] });

    expect(fixture.componentInstance.scope()).toBe('overall');
    expect(fixture.componentInstance.leaderboard()?.entries.length).toBe(2);
    http.verify();
  });

  it('finds an opponent and goes to that room', async () => {
    signIn();
    const { fixture, http } = await createRanking();
    http.expectOne((r) => r.url === '/api/ratings/leaderboard/overall').flush(overallBoard);
    http.expectOne('/api/ratings/me').flush(myRatings);
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    fixture.componentInstance.findOpponent('calculation');
    const req = http.expectOne('/api/ratings/quick-match');
    expect(req.request.body).toMatchObject({ gameMode: 'calculation', topic: 'Math' });
    expect(typeof req.request.body.name).toBe('string');
    req.flush({ roomId: 'room-9', createdNewRoom: false, yourRating: 1230, opponentsRating: 1260 });

    expect(navigate).toHaveBeenCalledWith(['/rooms', 'room-9']);
    http.verify();
  });

  it('shows the server error when matchmaking is refused', async () => {
    signIn();
    const { fixture, http } = await createRanking();
    http.expectOne((r) => r.url === '/api/ratings/leaderboard/overall').flush(overallBoard);
    http.expectOne('/api/ratings/me').flush(myRatings);

    fixture.componentInstance.findOpponent('equations');
    http
      .expectOne('/api/ratings/quick-match')
      .flush({ title: 'Buy Equations to host it.' }, { status: 403, statusText: 'Forbidden' });
    fixture.detectChanges();

    expect(fixture.componentInstance.searchingMode()).toBeNull();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Buy Equations to host it.');
    http.verify();
  });
});
