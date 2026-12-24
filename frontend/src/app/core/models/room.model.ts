/** 'IcfesGeneral' is shown as "Cultura general". 'All' mixes every topic: only for rooms, never for a question. */
export type RoomTopic = 'Math' | 'Geography' | 'Chemistry' | 'IcfesGeneral' | 'All';
export type RoomStatus = 'Waiting' | 'InProgress' | 'Finished';
export type GameMode = 'multiple-choice' | 'calculation' | 'flash-arithmetic' | 'simon-memory' | 'equations' | 'transcription';
export type RoomKind = 'Multiplayer' | 'Solitary';
/** How a match is won. Everything but FixedQuestions gives one point per question and has no set length. */
export type MatchFormat = 'FixedQuestions' | 'BestOf5' | 'BestOf7' | 'BestOf9' | 'LeadBy2' | 'LeadBy3' | 'SuddenDeath';
export type Difficulty = 'Easy' | 'Medium' | 'Hard';

/** The topics a question can have. */
export const QUESTION_TOPICS: RoomTopic[] = ['Math', 'Geography', 'Chemistry', 'IcfesGeneral'];

/** The topics a room can be played with. */
export const ROOM_TOPICS: RoomTopic[] = [...QUESTION_TOPICS, 'All'];
export const GAME_MODES: GameMode[] = ['multiple-choice', 'calculation', 'flash-arithmetic', 'simon-memory', 'equations', 'transcription'];
/** The ones a host can choose, in the order they are shown. */
export const MATCH_FORMATS: MatchFormat[] = ['BestOf5', 'BestOf7', 'BestOf9', 'LeadBy2', 'LeadBy3', 'SuddenDeath'];
export const DIFFICULTIES: Difficulty[] = ['Easy', 'Medium', 'Hard'];

export interface RoomSummary {
  id: string;
  name: string;
  topic: RoomTopic;
  gameMode: GameMode;
  questionCount: number;
  secondsPerQuestion: number;
  playerCount: number;
  maxPlayers: number;
  status: RoomStatus;
  isPrivate: boolean;
  kind: RoomKind;
  difficulty: Difficulty;
  format: MatchFormat;
}

export interface RoomPlayer {
  userId: string;
  displayName: string;
}

export interface RoomDetail {
  id: string;
  name: string;
  topic: RoomTopic;
  maxPlayers: number;
  minPlayersToStart: number;
  questionCount: number;
  secondsPerQuestion: number;
  isPrivate: boolean;
  shareCode: string | null;
  status: RoomStatus;
  hostUserId: string;
  kind: RoomKind;
  difficulty: Difficulty;
  format: MatchFormat;
  players: RoomPlayer[];
}

export interface CreateRoomRequest {
  name: string;
  topic: RoomTopic;
  maxPlayers: number;
  minPlayersToStart: number;
  questionCount: number;
  secondsPerQuestion: number;
  isPrivate: boolean;
  gameMode: GameMode;
  kind: RoomKind;
  /** Ignored: the server sets difficulty from the players' Elo when the match starts. */
  difficulty?: Difficulty;
  /** Multiplayer only; the server uses its default when missing. */
  format?: MatchFormat;
}

export interface RoomSettings {
  /** How many players every multiplayer room has, or null when the host chooses. */
  fixedPlayers: number | null;
  /** The mode selected at first, or null when multiplayer matches have a set number of questions. */
  defaultFormat: MatchFormat | null;
}
