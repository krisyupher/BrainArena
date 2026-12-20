import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../core/services/auth.service';
import { RatingService } from '../../core/services/rating.service';
import { GAME_MODES, GameMode } from '../../core/models/room.model';
import { Leaderboard, ModeRating, PlayerRatings, RatingScope } from '../../core/models/rating.model';
import { EmptyState } from '../../shared/empty-state/empty-state';
import { ErrorBanner } from '../../shared/error-banner/error-banner';
import { LoadingSkeleton } from '../../shared/loading-skeleton/loading-skeleton';

/** Rating a player has in a mode they've never played (mirrors EloCalculator.StartingRating). */
export const STARTING_RATING = 1200;

export interface ModeRow {
  gameMode: GameMode;
  rating: number;
  peakRating: number;
  gamesPlayed: number;
  wins: number;
  provisional: boolean;
}

@Component({
  imports: [TranslocoPipe, RouterLink, EmptyState, ErrorBanner, LoadingSkeleton],
  selector: 'app-ranking',
  styleUrl: './ranking.scss',
  templateUrl: './ranking.html'
})
export class Ranking implements OnInit {
  protected readonly auth = inject(AuthService);
  private readonly ratingService = inject(RatingService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly scopes: RatingScope[] = ['overall', ...GAME_MODES];
  readonly scope = signal<RatingScope>('overall');
  readonly leaderboard = signal<Leaderboard | null>(null);
  readonly loading = signal(true);
  readonly mine = signal<PlayerRatings | null>(null);
  readonly searchingMode = signal<GameMode | null>(null);
  readonly errorMessage = signal<string | null>(null);

  /** Every game mode, played or not: an unplayed one shows the starting rating as provisional. */
  readonly myModes = computed<ModeRow[]>(() => {
    const played = new Map<string, ModeRating>((this.mine()?.modes ?? []).map((m) => [m.gameMode, m]));
    return GAME_MODES.map(
      (mode) =>
        played.get(mode) ?? {
          gameMode: mode,
          rating: STARTING_RATING,
          peakRating: STARTING_RATING,
          gamesPlayed: 0,
          wins: 0,
          provisional: true
        }
    ).sort((a, b) => b.gamesPlayed - a.gamesPlayed || b.rating - a.rating);
  });

  ngOnInit(): void {
    const requested = this.route.snapshot.queryParamMap.get('scope') as RatingScope | null;
    this.selectScope(requested && this.scopes.includes(requested) ? requested : 'overall');

    if (this.auth.isRegistered()) {
      this.ratingService.getMine().subscribe({ next: (r) => this.mine.set(r), error: () => undefined });
    }
  }

  selectScope(scope: RatingScope): void {
    this.scope.set(scope);
    this.loading.set(true);
    this.ratingService.getLeaderboard(scope).subscribe({
      next: (board) => {
        // A late answer for a tab the user already left must not overwrite the current one.
        if (this.scope() === scope) {
          this.leaderboard.set(board);
          this.loading.set(false);
        }
      },
      error: () => {
        if (this.scope() === scope) {
          this.leaderboard.set(null);
          this.loading.set(false);
        }
      }
    });
  }

  /** Joins the open room closest to your Elo in this mode, or opens a rated 1v1 and waits there. */
  findOpponent(mode: GameMode): void {
    if (!this.auth.isRegistered() || this.searchingMode()) {
      return;
    }

    this.searchingMode.set(mode);
    this.errorMessage.set(null);
    this.ratingService.quickMatch(mode).subscribe({
      next: (result) => this.router.navigate(['/rooms', result.roomId]),
      error: (err) => {
        this.searchingMode.set(null);
        this.errorMessage.set(err?.error?.title ?? null);
      }
    });
  }

  isMe(userId: string): boolean {
    return userId === this.auth.currentUser()?.userId;
  }
}
