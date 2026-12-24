import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { RoomService } from '../../core/services/room.service';
import { TournamentService } from '../../core/services/tournament.service';
import { RoomHubService } from '../../core/services/room-hub.service';
import { RatingService } from '../../core/services/rating.service';
import { StoreService } from '../../core/services/store.service';
import { GameAccessState, StoreCatalog, freeMinutesLeft, gameAccessState } from '../../core/models/store.model';
import { ErrorBanner } from '../../shared/error-banner/error-banner';
import { GAME_MODES, GameMode, RoomSummary } from '../../core/models/room.model';
import { TournamentSummary } from '../../core/models/tournament.model';
import { CreateGameForm, GameKind } from './create-game-form/create-game-form';
import { GameDetail, GameDetailStage } from './game-detail/game-detail';

/** The game promoted in the lobby's banner. Change it here to feature another mode. */
export const FEATURED_GAME_MODE: GameMode = 'multiple-choice';

/** Short typographic marks for each game's card art (inline text, no emoji or icon font). */
const GAME_GLYPHS: Record<GameMode, string> = {
  'multiple-choice': '?',
  calculation: '×÷',
  'flash-arithmetic': '7+5',
  'simon-memory': '◉',
  equations: 'x=',
  transcription: '♪'
};

/** One card in "My games". */
export interface GameAccess {
  mode: GameMode;
  state: GameAccessState;
  /** Free minutes left today; only meaningful when state is 'free'. */
  minutesLeft: number;
}

const ACCESS_ORDER: Record<GameAccessState, number> = { owned: 0, free: 1, unknown: 1, out: 2 };

@Component({
  imports: [TranslocoPipe, RouterLink, CreateGameForm, GameDetail, ErrorBanner],
  selector: 'app-lobby',
  styleUrl: './lobby.scss',
  templateUrl: './lobby.html'
})
export class Lobby implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly roomService = inject(RoomService);
  private readonly tournamentService = inject(TournamentService);
  private readonly roomHub = inject(RoomHubService);
  private readonly router = inject(Router);
  private readonly ratingService = inject(RatingService);
  private readonly storeService = inject(StoreService);
  protected readonly auth = inject(AuthService);

  readonly featuredMode = FEATURED_GAME_MODE;
  readonly glyphs = GAME_GLYPHS;

  /** Ownership and today's free time per game; null until loaded (then nothing is shown as locked). */
  readonly catalog = signal<StoreCatalog | null>(null);
  readonly freeMinutesPerDay = computed(() => this.catalog()?.freeMinutesPerDay ?? 20);
  /** Also assumed until the catalog loads, so the page never flashes a limit that doesn't apply. */
  readonly everythingFree = computed(() => (this.catalog()?.paymentMode ?? 'Free') === 'Free');
  readonly noTimeLabel = computed(() =>
    this.catalog()?.paymentMode === 'Disabled' ? 'store.noTimeLeft' : 'lobby.access.noTimeLeft'
  );

  /** Every game: owned ones first, then those with free time left today, then the ones out of time (greyed). */
  readonly myGames = computed<GameAccess[]>(() =>
    GAME_MODES.map((mode) => this.access(mode)).sort((a, b) => ACCESS_ORDER[a.state] - ACCESS_ORDER[b.state])
  );

  readonly rooms = signal<RoomSummary[]>([]);
  readonly tournaments = signal<TournamentSummary[]>([]);
  readonly loading = signal(true);

  /** The game whose detail window is open, read from ?juego=. */
  readonly selectedMode = signal<GameMode | null>(null);
  readonly detailStage = signal<GameDetailStage>('info');

  /** Create form state: which kind it opens with. `formKey` remounts it so new presets apply. */
  readonly showCreateForm = signal(false);
  readonly searchingOpponent = signal(false);
  readonly joiningPrivate = signal(false);
  readonly invitationError = signal<string | null>(null);
  readonly quickMatchError = signal<string | null>(null);
  readonly createKind = signal<GameKind>('multiplayer');
  readonly formKey = signal(0);

  /** Matches being played right now — the spectator row. Solitary practice isn't worth watching. */
  readonly liveRooms = computed(() =>
    this.rooms().filter((r) => r.kind === 'Multiplayer' && r.status === 'InProgress')
  );
  readonly waitingRooms = computed(() =>
    this.rooms().filter((r) => r.kind === 'Multiplayer' && r.status === 'Waiting')
  );

  private readonly subscriptions = new Subscription();

  ngOnInit(): void {
    // tournament-detail's back link lands here with ?tab=..., which now only presets the create form.
    const tab = this.route.snapshot.queryParamMap.get('tab');
    if (tab === 'solitary' || tab === 'multiplayer' || tab === 'tournament') {
      this.createKind.set(tab);
    }

    this.subscriptions.add(
      this.route.queryParamMap.subscribe((params) => {
        const mode = GAME_MODES.find((m) => m === params.get('juego')) ?? null;
        if (!mode) {
          // The next one opened by URL (forward button) starts on its details.
          this.detailStage.set('info');
        }
        this.selectedMode.set(mode);
      })
    );

    this.loadAll();
    this.loadCatalog();
    this.subscriptions.add(this.roomHub.roomListChanged.subscribe(() => this.loadRooms()));
    this.subscriptions.add(this.roomHub.tournamentListChanged.subscribe(() => this.loadTournaments()));
  }

  ngOnDestroy(): void {
    this.subscriptions.unsubscribe();
  }

  access(mode: GameMode): GameAccess {
    const product = this.catalog()?.products.find((p) => p.key === mode && p.kind === 'Game');
    return { mode, state: gameAccessState(product), minutesLeft: product ? freeMinutesLeft(product) : 0 };
  }

  roomsOf(mode: GameMode): RoomSummary[] {
    return this.rooms().filter((r) => r.kind === 'Multiplayer' && r.gameMode === mode && r.status !== 'Finished');
  }

  /**
   * Opens a game's window over the lobby. The open game lives in the URL (?juego=...), so the browser's back
   * button closes it and its address can be shared.
   */
  openGame(mode: GameMode, stage: GameDetailStage = 'info', kind?: GameKind): void {
    this.createKind.set(kind ?? this.defaultKind());
    this.detailStage.set(stage);
    this.quickMatchError.set(null);
    this.showCreateForm.set(false);
    this.setGameInUrl(mode);
  }

  closeGame(): void {
    // Leaving through a link inside the window also closes it; only the lobby's own URL needs cleaning.
    if (this.selectedMode()) {
      this.setGameInUrl(null);
    }
  }

  /** A game out of free time for today shows its details, which say so; anything else goes straight to the setup. */
  playGame(game: GameAccess, kind?: GameKind): void {
    this.openGame(game.mode, game.state === 'out' ? 'info' : 'setup', kind);
  }

  liveCount(mode: GameMode): number {
    return this.liveRooms().filter((r) => r.gameMode === mode).length;
  }

  waitingCount(mode: GameMode): number {
    return this.waitingRooms().filter((r) => r.gameMode === mode).length;
  }

  /** The create form without a game chosen yet, on the lobby itself. */
  openCreate(kind: GameKind): void {
    this.createKind.set(kind);
    this.formKey.update((k) => k + 1);
    this.showCreateForm.set(true);
    setTimeout(() => document.getElementById('create-panel')?.scrollIntoView?.({ behavior: 'smooth', block: 'start' }));
  }

  /** Without an account only solo practice is playable. */
  private defaultKind(): GameKind {
    return this.auth.isRegistered() ? 'multiplayer' : 'solitary';
  }

  private setGameInUrl(mode: GameMode | null): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { juego: mode },
      queryParamsHandling: 'merge',
      replaceUrl: mode === null
    });
  }

  /** Rated matchmaking: joins the open room closest to your Elo in this game, or opens a 1v1 and waits. */
  findOpponent(mode: GameMode): void {
    if (!this.auth.isRegistered() || this.searchingOpponent()) {
      return;
    }

    this.searchingOpponent.set(true);
    this.quickMatchError.set(null);
    this.ratingService.quickMatch(mode).subscribe({
      next: (result) => this.router.navigate(['/rooms', result.roomId]),
      error: (err) => {
        this.searchingOpponent.set(false);
        this.quickMatchError.set(err?.error?.title ?? null);
      }
    });
  }

  scrollRow(track: HTMLElement, direction: 1 | -1): void {
    track.scrollBy({ left: direction * track.clientWidth * 0.85, behavior: 'smooth' });
  }

  joinPrivate(raw: string): void {
    if (!this.auth.isRegistered() || this.joiningPrivate()) return;
    const code = raw.trim().toUpperCase();
    if (!/^[A-HJ-NP-Z2-9]{6}$/.test(code)) {
      this.invitationError.set('lobby.invalidCode');
      return;
    }
    this.invitationError.set(null);
    this.joiningPrivate.set(true);
    this.subscriptions.add(this.roomService.joinByCode(code).subscribe({
      next: (room) => this.router.navigate(['/rooms', room.id]),
      error: (err) => {
        this.joiningPrivate.set(false);
        this.invitationError.set(err.status === 404 ? 'lobby.invalidCode' :
          err.status === 409 ? 'lobby.closedRoom' : 'lobby.joinFailed');
      }
    }));
  }

  join(room: RoomSummary): void {
    this.roomService.join(room.id).subscribe(() => this.router.navigate(['/rooms', room.id]));
  }

  onRoomCreated(roomId: string): void {
    this.showCreateForm.set(false);
    this.router.navigate(['/rooms', roomId]);
  }

  onSolitaryStarted(roomId: string): void {
    this.showCreateForm.set(false);
    this.router.navigate(['/rooms', roomId, 'play']);
  }

  onTournamentCreated(tournamentId: string): void {
    this.showCreateForm.set(false);
    this.router.navigate(['/tournaments', tournamentId]);
  }

  private loadAll(): void {
    this.loading.set(true);
    this.loadRooms();
    this.loadTournaments();
  }

  private loadRooms(): void {
    this.roomService.getOpenRooms().subscribe({
      next: (rooms) => {
        this.rooms.set(rooms);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  private loadCatalog(): void {
    this.storeService.getCatalog().subscribe({
      next: (catalog) => this.catalog.set(catalog),
      // Without it nothing is greyed out; the server still enforces the daily limit.
      error: () => undefined
    });
  }

  private loadTournaments(): void {
    this.tournamentService.getOpenTournaments().subscribe({
      next: (tournaments) => this.tournaments.set(tournaments),
      error: () => undefined
    });
  }
}
