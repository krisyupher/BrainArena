import { Injectable, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { AuthService } from './auth.service';
import {
  AnswerWindowOpenedEvent,
  FlashNumberEvent,
  MatchEndedEvent,
  MatchResyncEvent,
  MatchSpectatorSyncEvent,
  QuestionRevealedEvent,
  QuestionStartedEvent
} from '../models/match.model';
import { ChatMessageDto } from '../models/chat.model';
import { ReactionSentEvent } from '../models/reaction.model';

// The staging web proxy supports HTTP but does not forward WebSocket upgrades.
export function roomHubUrl(origin: string): string {
  return origin === 'https://brain-arena-sepia.vercel.app'
    ? 'https://brainarena-api-eu56.onrender.com/hubs/room'
    : '/hubs/room';
}

/**
 * Wraps the single SignalR hub connection shared app-wide by the lobby, waiting room, match
 * flow, and chat. The connection itself is owned by the root App component (connected once the
 * user is authenticated, disconnected on logout) — this service just exposes typed events and hub
 * method calls; components join/leave specific room groups as they navigate.
 */
/**
 * 'idle': not connected on purpose (before the first connect, or between an identity switch's stop and start).
 * 'lost': the connection dropped and automatic reconnection gave up; `retry()` tries again.
 */
export type HubConnectionState = 'idle' | 'connected' | 'reconnecting' | 'lost';

/** Automatic reconnection keeps trying for this long (backing off up to 10 s) before reporting 'lost'. */
const RECONNECT_WINDOW_MS = 120_000;

@Injectable({ providedIn: 'root' })
export class RoomHubService {
  private readonly auth = inject(AuthService);
  private connection: signalR.HubConnection | null = null;
  private connectPromise: Promise<void> | null = null;
  private stopping = false;

  /**
   * The room (one page shows one room at a time) and tournaments this client joined, so they can be rejoined
   * after a reconnect: a new connection starts in no groups.
   */
  private currentRoom: { id: string; role: 'player' | 'spectator' } | null = null;
  private readonly joinedTournaments = new Set<string>();

  readonly connectionState = signal<HubConnectionState>('idle');
  /** Fires after the connection came back and this client's room/tournament groups were rejoined. */
  readonly reconnected = new Subject<void>();
  /** The room is marked in progress but no match is running for it (cut off by a server restart or failure). */
  readonly matchUnavailable = new Subject<void>();

  readonly roomListChanged = new Subject<void>();
  readonly roomUpdated = new Subject<void>();
  readonly matchStarting = new Subject<{ matchId: string; countdownSeconds: number }>();
  readonly matchStartFailed = new Subject<string>();
  readonly questionStarted = new Subject<QuestionStartedEvent>();
  readonly flashNumber = new Subject<FlashNumberEvent>();
  readonly answerWindowOpened = new Subject<AnswerWindowOpenedEvent>();
  readonly answerAccepted = new Subject<string>();
  readonly questionRevealed = new Subject<QuestionRevealedEvent>();
  readonly matchEnded = new Subject<MatchEndedEvent>();
  readonly matchResync = new Subject<MatchResyncEvent>();
  readonly matchSpectatorSync = new Subject<MatchSpectatorSyncEvent>();
  readonly chatMessageReceived = new Subject<ChatMessageDto>();
  readonly chatMessageReported = new Subject<string>();
  readonly reactionSent = new Subject<ReactionSentEvent>();
  /** Every connection auto-joins the "tournament-lobby" group server-side, so this fires for any open/in-progress tournament change without an explicit join call. */
  readonly tournamentListChanged = new Subject<void>();
  /** Payload-free, like roomUpdated — fires for whichever tournament(s) this connection has joined via joinTournamentGroup. */
  readonly tournamentUpdated = new Subject<void>();

  connect(): Promise<void> {
    if (this.connection) {
      return Promise.resolve();
    }
    if (this.connectPromise) {
      return this.connectPromise;
    }

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(roomHubUrl(window.location.origin), { accessTokenFactory: () => this.auth.token() ?? '' })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: (ctx) =>
          ctx.elapsedMilliseconds < RECONNECT_WINDOW_MS ? Math.min(1000 * 2 ** ctx.previousRetryCount, 10_000) : null
      })
      .build();

    connection.onreconnecting(() => this.connectionState.set('reconnecting'));
    connection.onreconnected(() => this.afterReconnect());
    connection.onclose(() => {
      if (this.connection === connection) {
        this.connection = null;
      }
      this.connectionState.set(this.stopping ? 'idle' : 'lost');
    });

    // Group removal cannot recall a frame already in flight when the route changes.
    const onRoomEvent = <T>(name: string, stream: Subject<T>) => {
      connection.on(name, (payload: T & { roomId: string }) => {
        if (this.connection === connection && this.currentRoom?.id === payload.roomId) stream.next(payload);
      });
    };

    connection.on('RoomListChanged', () => this.roomListChanged.next());
    connection.on('RoomUpdated', () => this.roomUpdated.next());
    connection.on('MatchStarting', (matchId: string, countdownSeconds: number) =>
      this.matchStarting.next({ matchId, countdownSeconds })
    );
    connection.on('MatchStartFailed', (message: string) => this.matchStartFailed.next(message));
    onRoomEvent('QuestionStarted', this.questionStarted);
    connection.on('FlashNumber', (payload: FlashNumberEvent) => this.flashNumber.next(payload));
    connection.on('AnswerWindowOpened', (payload: AnswerWindowOpenedEvent) => this.answerWindowOpened.next(payload));
    connection.on('AnswerAccepted', (matchQuestionId: string) => this.answerAccepted.next(matchQuestionId));
    onRoomEvent('QuestionRevealed', this.questionRevealed);
    onRoomEvent('MatchEnded', this.matchEnded);
    onRoomEvent('MatchResync', this.matchResync);
    onRoomEvent('MatchSpectatorSync', this.matchSpectatorSync);
    connection.on('MatchUnavailable', () => this.matchUnavailable.next());
    connection.on('ChatMessageReceived', (payload: ChatMessageDto) => this.chatMessageReceived.next(payload));
    connection.on('ChatMessageReported', (messageId: string) => this.chatMessageReported.next(messageId));
    connection.on('ReactionSent', (payload: ReactionSentEvent) => this.reactionSent.next(payload));
    connection.on('TournamentListChanged', () => this.tournamentListChanged.next());
    connection.on('TournamentUpdated', () => this.tournamentUpdated.next());

    this.connectPromise = connection
      .start()
      .then(() => {
        this.connection = connection;
        this.connectPromise = null;
        this.connectionState.set('connected');
      })
      .catch((err) => {
        this.connectPromise = null;
        this.connectionState.set('lost');
        throw err;
      });

    return this.connectPromise;
  }

  /** Stops on purpose (logout, identity switch). Group memberships belonged to the old identity, so they are forgotten. */
  async disconnect(): Promise<void> {
    const connection = this.connection;
    this.connection = null;
    this.currentRoom = null;
    this.joinedTournaments.clear();
    this.stopping = true;
    try {
      await connection?.stop();
    } finally {
      this.stopping = false;
      this.connectionState.set('idle');
    }
  }

  /** After automatic reconnection gave up: connect again and rejoin this page's groups. */
  async retry(): Promise<void> {
    await this.connect();
    await this.afterReconnect();
  }

  async joinRoomGroup(roomId: string): Promise<void> {
    const room = { id: roomId, role: 'player' as const };
    this.currentRoom = room;
    await this.connect();
    if (this.currentRoom === room) await this.connection!.invoke('JoinRoomGroup', roomId);
  }

  async leaveRoomGroup(roomId: string): Promise<void> {
    this.forgetRoom(roomId);
    if (this.connection?.state !== signalR.HubConnectionState.Connected) return;
    await this.connection.invoke('LeaveRoomGroup', roomId);
  }

  /** Anonymous-safe alternative to joinRoomGroup for a visitor watching without playing. */
  async joinAsSpectator(roomId: string): Promise<void> {
    const room = { id: roomId, role: 'spectator' as const };
    this.currentRoom = room;
    await this.connect();
    if (this.currentRoom === room) await this.connection!.invoke('JoinAsSpectator', roomId);
  }

  async leaveAsSpectator(roomId: string): Promise<void> {
    this.forgetRoom(roomId);
    if (this.connection?.state !== signalR.HubConnectionState.Connected) return;
    await this.connection.invoke('LeaveSpectatorGroup', roomId);
  }

  startNow(roomId: string): Promise<void> {
    return this.connection!.invoke('StartNow', roomId);
  }

  submitOptionAnswer(roomId: string, matchQuestionId: string, selectedOptionIndex: number): Promise<void> {
    return this.connection!.invoke('SubmitAnswer', roomId, matchQuestionId, selectedOptionIndex, null, null);
  }

  submitNumericAnswer(roomId: string, matchQuestionId: string, numericAnswer: number): Promise<void> {
    return this.connection!.invoke('SubmitAnswer', roomId, matchQuestionId, null, numericAnswer, null);
  }

  submitTextAnswer(roomId: string, matchQuestionId: string, textAnswer: string): Promise<void> {
    return this.connection!.invoke('SubmitAnswer', roomId, matchQuestionId, null, null, textAnswer);
  }

  sendChatMessage(roomId: string, text: string): Promise<void> {
    return this.connection!.invoke('SendChatMessage', roomId, text);
  }

  reportChatMessage(messageId: string): Promise<void> {
    return this.connection!.invoke('ReportChatMessage', messageId);
  }

  sendReaction(roomId: string, targetUserId: string, emoji: string): Promise<void> {
    return this.connection!.invoke('SendReaction', roomId, targetUserId, emoji);
  }

  async joinTournamentGroup(tournamentId: string): Promise<void> {
    await this.connect();
    this.joinedTournaments.add(tournamentId);
    await this.connection!.invoke('JoinTournamentGroup', tournamentId);
  }

  async leaveTournamentGroup(tournamentId: string): Promise<void> {
    this.joinedTournaments.delete(tournamentId);
    if (!this.connection) {
      return;
    }
    await this.connection.invoke('LeaveTournamentGroup', tournamentId);
  }

  private forgetRoom(roomId: string): void {
    if (this.currentRoom?.id === roomId) {
      this.currentRoom = null;
    }
  }

  /**
   * A reconnected (or new) connection is in no groups. Rejoining the room as a player also makes the server
   * send MatchResync, so an open match screen catches up by itself.
   */
  private async afterReconnect(): Promise<void> {
    this.connectionState.set('connected');
    const connection = this.connection;
    if (connection) {
      const room = this.currentRoom;
      const joins = [...this.joinedTournaments].map((id) => connection.invoke('JoinTournamentGroup', id));
      if (room) {
        joins.push(connection.invoke(room.role === 'player' ? 'JoinRoomGroup' : 'JoinAsSpectator', room.id));
      }
      // A room that no longer accepts this client just stays left; the page's own reload handles it.
      await Promise.allSettled(joins);
    }
    this.reconnected.next();
  }
}
