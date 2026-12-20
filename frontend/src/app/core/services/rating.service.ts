import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { Leaderboard, PlayerRatings, QuickMatchResult, RatingScope } from '../models/rating.model';
import { GameMode, RoomTopic } from '../models/room.model';

@Injectable({ providedIn: 'root' })
export class RatingService {
  private readonly http = inject(HttpClient);
  private readonly transloco = inject(TranslocoService);

  getLeaderboard(scope: RatingScope, take = 50): Observable<Leaderboard> {
    return this.http.get<Leaderboard>(`/api/ratings/leaderboard/${scope}`, { params: { take } });
  }

  getMine(): Observable<PlayerRatings> {
    return this.http.get<PlayerRatings>('/api/ratings/me');
  }

  getPlayer(userId: string): Observable<PlayerRatings> {
    return this.http.get<PlayerRatings>(`/api/ratings/players/${userId}`);
  }

  /** Joins the open room whose players' Elo is closest to yours in that mode, or opens a rated 1v1. */
  quickMatch(gameMode: GameMode, topic: RoomTopic = 'Math'): Observable<QuickMatchResult> {
    // Like every other room, the name is generated, never typed (it's shown if the room has to be created).
    const name = `${this.transloco.translate('ranking.roomPrefix')}: ${this.transloco.translate('createRoom.gameModeOption.' + gameMode)}`;
    return this.http.post<QuickMatchResult>('/api/ratings/quick-match', { gameMode, name, topic });
  }
}
