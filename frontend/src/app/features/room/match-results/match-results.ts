import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../../core/services/auth.service';
import { RoomService } from '../../../core/services/room.service';
import { RoomHubService } from '../../../core/services/room-hub.service';
import { MatchResultsDto, RankingEntry } from '../../../core/models/match.model';
import { Chat } from '../chat/chat';
import { ErrorBanner } from '../../../shared/error-banner/error-banner';
import { LoadingSkeleton } from '../../../shared/loading-skeleton/loading-skeleton';

@Component({
  imports: [TranslocoPipe, RouterLink, Chat, LoadingSkeleton, ErrorBanner],
  selector: 'app-match-results',
  styleUrl: './match-results.scss',
  templateUrl: './match-results.html'
})
export class MatchResults implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly roomService = inject(RoomService);
  private readonly roomHub = inject(RoomHubService);
  protected readonly auth = inject(AuthService);

  readonly results = signal<MatchResultsDto | null>(null);
  readonly loading = signal(true);
  protected roomId!: string;

  /** Elo change for a rated match (multiplayer, registered players); null for practice/unrated. */
  ratingDelta(entry: RankingEntry): { delta: number; after: number } | null {
    if (entry.ratingBefore == null || entry.ratingAfter == null) {
      return null;
    }
    return { delta: entry.ratingAfter - entry.ratingBefore, after: entry.ratingAfter };
  }

  /** A match closed after a restart never got final ranks: every rank is 0. */
  wasInterrupted(results: MatchResultsDto): boolean {
    return results.ranking.length > 0 && results.ranking.every((entry) => !entry.rank);
  }

  ngOnInit(): void {
    this.roomId = this.route.snapshot.paramMap.get('id')!;

    // Results are read-only for the match. Spectator membership also supports public viewers.
    void this.roomHub.joinAsSpectator(this.roomId).catch(() => undefined);

    this.roomService.getResults(this.roomId).subscribe({
      next: (results) => {
        this.results.set(results);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  ngOnDestroy(): void {
    void this.roomHub.leaveAsSpectator(this.roomId);
  }
}
