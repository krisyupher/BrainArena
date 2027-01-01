import { GameMode, MatchFormat } from './room.model';

export interface QuestionStartedEvent {
  matchId: string;
  matchQuestionId: string;
  index: number;
  totalQuestions: number;
  kind: GameMode;
  text: string;
  /** Multiple-choice only. */
  options: string[] | null;
  endsAtUtc: string;
  /** Flash-arithmetic only — this round's difficulty Level. */
  level: number | null;
}

/**
 * One server-paced presentation item — the sequence is never sent ahead of its display moment.
 * Flash arithmetic treats value as a number; Simon memory treats it as a colour index (0-3).
 */
export interface FlashNumberEvent {
  matchQuestionId: string;
  position: number;
  count: number;
  value: number;
  visibleMs: number;
  /** What to do with the number: +, −, × or ÷. Null for the one a round starts from. */
  operation?: string | null;
}

/** Answering (and the speed-bonus clock) opens only after the last flashed number. */
export interface AnswerWindowOpenedEvent {
  matchQuestionId: string;
  endsAtUtc: string;
}

export interface ScoreboardEntry {
  userId: string;
  displayName: string;
  score: number;
  isConnected: boolean;
}

export interface QuestionRevealedEvent {
  matchId: string;
  matchQuestionId: string;
  index: number;
  kind: GameMode;
  /** Multiple-choice only. */
  correctOptionIndex: number | null;
  /** Calculation only. */
  correctNumericAnswer: number | null;
  /** Equations only — the reference solution, e.g. "(c - b)/a". */
  correctTextAnswer?: string | null;
  explanation: string;
  endsAtUtc: string;
  scoreboard: ScoreboardEntry[];
  /** Who took this question's point; null if nobody, or if the match has a set number of questions. */
  pointWinnerId?: string | null;
}

export interface RankingEntry {
  userId: string;
  displayName: string;
  score: number;
  rank: number;
  /** Elo in this game mode before/after the match; null when it wasn't rated (practice). */
  ratingBefore?: number | null;
  ratingAfter?: number | null;
}

export interface QuestionReviewEntry {
  index: number;
  kind: GameMode;
  text: string;
  options: string[] | null;
  correctOptionIndex: number | null;
  correctNumericAnswer: number | null;
  correctTextAnswer?: string | null;
  explanation: string;
}

/** A player arrived at or dropped out of the running match. */
export interface PlayerConnectionEvent {
  userId: string;
  isConnected: boolean;
}

export interface MatchEndedEvent {
  matchId: string;
  ranking: RankingEntry[];
  review: QuestionReviewEntry[];
}

/** 'Flash' = a server-paced presentation is still being shown; answering isn't open yet. */
export type MatchPhase = 'Countdown' | 'Flash' | 'Question' | 'Reveal';

export interface MatchResyncEvent {
  matchId: string;
  phase: MatchPhase;
  currentQuestion: QuestionStartedEvent | null;
  currentReveal: QuestionRevealedEvent | null;
  yourScore: number;
  hasAnsweredCurrentQuestion: boolean;
  scoreboard: ScoreboardEntry[];
}

/** Non-personalized counterpart of MatchResyncEvent, for a spectator joining mid-match. */
export interface MatchSpectatorSyncEvent {
  matchId: string;
  phase: MatchPhase;
  currentQuestion: QuestionStartedEvent | null;
  currentReveal: QuestionRevealedEvent | null;
  scoreboard: ScoreboardEntry[];
}

export interface MatchResultsDto {
  matchId: string;
  roomId: string;
  roomName: string;
  ranking: RankingEntry[];
  review: QuestionReviewEntry[];
  format: MatchFormat;
}
