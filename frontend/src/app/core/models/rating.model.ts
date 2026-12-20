import { GameMode } from './room.model';

/** 'overall' = the average of every game mode the player has played. */
export type RatingScope = 'overall' | GameMode;

export interface ModeRating {
  gameMode: GameMode;
  rating: number;
  peakRating: number;
  gamesPlayed: number;
  wins: number;
  /** Too few games for the number to be reliable yet (shown with a "?", like chess.com). */
  provisional: boolean;
}

export interface PlayerRatings {
  userId: string;
  displayName: string;
  overallRating: number;
  totalGames: number;
  provisional: boolean;
  modes: ModeRating[];
}

export interface LeaderboardEntry {
  rank: number;
  userId: string;
  displayName: string;
  rating: number;
  gamesPlayed: number;
  provisional: boolean;
}

export interface Leaderboard {
  scope: RatingScope;
  entries: LeaderboardEntry[];
}

export interface QuickMatchResult {
  roomId: string;
  createdNewRoom: boolean;
  yourRating: number;
  opponentsRating: number | null;
}
