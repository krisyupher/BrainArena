import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { RoomService } from '../../core/services/room.service';
import { RoomHubService } from '../../core/services/room-hub.service';
import { RoomDetail } from '../../core/models/room.model';
import { Chat } from './chat/chat';
import { CompetitorsPanel, CompetitorViewModel } from './competitors-panel/competitors-panel';
import { OpponentSearch } from './opponent-search/opponent-search';
import { ErrorBanner } from '../../shared/error-banner/error-banner';

/** A full room starts by itself at once; if it hasn't after this long, the host gets a button to retry. */
const START_STALLED_MS = 5000;

@Component({
  imports: [TranslocoPipe, RouterLink, Chat, CompetitorsPanel, OpponentSearch, ErrorBanner],
  selector: 'app-room',
  styleUrl: './room.scss',
  templateUrl: './room.html'
})
export class Room implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly roomService = inject(RoomService);
  private readonly roomHub = inject(RoomHubService);
  private readonly transloco = inject(TranslocoService);
  protected readonly auth = inject(AuthService);

  readonly room = signal<RoomDetail | null>(null);
  readonly errorMessage = signal<string | null>(null);
  readonly startingMatch = signal(false);

  /** The room has been full for a while and its match still hasn't started. */
  readonly startStalled = signal(false);
  private stalledTimer: ReturnType<typeof setTimeout> | null = null;

  protected roomId!: string;
  private readonly subscriptions = new Subscription();
  /** True once we're either going into the match (must stay in the group) or have already left it explicitly. */
  private skipLeaveOnDestroy = false;
  /** The initial group-join (player or spectator) happens once, after the first successful load. */
  private hasJoinedGroup = false;

  get isParticipant(): boolean {
    const room = this.room();
    const userId = this.auth.currentUser()?.userId;
    return !!room && !!userId && room.players.some((p) => p.userId === userId);
  }

  /** Any registered user can chat/react here, playing or spectating — not a guest practice session. */
  get isRegistered(): boolean {
    return this.auth.isRegistered();
  }

  get myUserId(): string | undefined {
    return this.auth.currentUser()?.userId;
  }

  get competitors(): CompetitorViewModel[] {
    const room = this.room();
    if (!room) {
      return [];
    }
    return room.players.map((p) => ({
      userId: p.userId,
      displayName: p.displayName,
      isHost: p.userId === room.hostUserId
    }));
  }

  ngOnInit(): void {
    this.roomId = this.route.snapshot.paramMap.get('id')!;

    this.loadRoom();

    this.subscriptions.add(this.roomHub.roomUpdated.subscribe(() => this.loadRoom()));
    // A match can already be running by the time our own JoinRoomGroup call lands — e.g. when
    // *this* player's own join is what filled the room and triggered auto-start, the server's
    // MatchStarting broadcast fires inside that REST request, before we've joined the SignalR
    // group to hear it. JoinRoomGroup responds with a resync in that case, so treat either event
    // as "go to match play" rather than relying on MatchStarting alone.
    this.subscriptions.add(this.roomHub.matchStarting.subscribe(() => this.goToMatch()));
    this.subscriptions.add(this.roomHub.matchResync.subscribe(() => this.goToMatch()));
    // Spectator equivalent of matchResync above — a visitor landing here while a match is
    // already in progress gets this instead (matchResync is participant-only).
    this.subscriptions.add(this.roomHub.matchSpectatorSync.subscribe(() => this.goToMatch()));
    this.subscriptions.add(this.roomHub.matchStartFailed.subscribe((message) => this.errorMessage.set(message)));
  }

  ngOnDestroy(): void {
    this.clearStalledTimer();
    this.subscriptions.unsubscribe();
    if (this.hasJoinedGroup && !this.skipLeaveOnDestroy) {
      this.leaveAppropriateGroup();
    }
  }

  get isHost(): boolean {
    const room = this.room();
    const userId = this.auth.currentUser()?.userId;
    return !!room && !!userId && room.hostUserId === userId;
  }

  get canStartNow(): boolean {
    const room = this.room();
    return !!room && room.status === 'Waiting' && room.players.length >= room.minPlayersToStart;
  }

  /** One against one, which every multiplayer room is; a tournament's rooms can be bigger. */
  get isDuel(): boolean {
    return this.room()?.maxPlayers === 2;
  }

  get opponentName(): string | null {
    return this.room()?.players.find((p) => p.userId !== this.myUserId)?.displayName ?? null;
  }

  /** A duel starts by itself, so the search animation stands in for "Start now" unless that failed. */
  get showOpponentSearch(): boolean {
    return this.isParticipant && this.isDuel && !(this.canStartNow && (this.startStalled() || !!this.errorMessage()));
  }

  startNow(): void {
    this.errorMessage.set(null);
    this.startingMatch.set(true);
    this.roomHub
      .startNow(this.roomId)
      .catch((err: Error) => this.errorMessage.set(err?.message ?? null))
      .finally(() => this.startingMatch.set(false));
  }

  leave(): void {
    this.skipLeaveOnDestroy = true;
    this.leaveAppropriateGroup().finally(() => this.router.navigateByUrl('/lobby'));
  }

  private loadRoom(): void {
    this.subscriptions.add(this.roomService.getById(this.roomId).subscribe({
      next: (room) => {
        if (room.status === 'Finished') {
          this.skipLeaveOnDestroy = true;
          this.router.navigate(['/rooms', this.roomId, 'results']);
          return;
        }
        this.room.set(room);
        this.watchForStalledStart(room);
        if (!this.hasJoinedGroup) {
          this.hasJoinedGroup = true;
          this.joinAppropriateGroup();
        }
      },
      error: () => this.errorMessage.set(this.transloco.translate('room.notFound'))
    }));
  }

  private watchForStalledStart(room: RoomDetail): void {
    if (room.players.length < room.maxPlayers) {
      this.clearStalledTimer();
      this.startStalled.set(false);
    } else if (!this.stalledTimer) {
      this.stalledTimer = setTimeout(() => this.startStalled.set(true), START_STALLED_MS);
    }
  }

  private clearStalledTimer(): void {
    if (this.stalledTimer) {
      clearTimeout(this.stalledTimer);
      this.stalledTimer = null;
    }
  }

  private joinAppropriateGroup(): Promise<void> {
    return this.isParticipant ? this.roomHub.joinRoomGroup(this.roomId) : this.roomHub.joinAsSpectator(this.roomId);
  }

  private leaveAppropriateGroup(): Promise<void> {
    return this.isParticipant ? this.roomHub.leaveRoomGroup(this.roomId) : this.roomHub.leaveAsSpectator(this.roomId);
  }

  private goToMatch(): void {
    if (this.skipLeaveOnDestroy) {
      return; // already navigating
    }
    this.skipLeaveOnDestroy = true;
    this.router.navigate(['/rooms', this.roomId, 'play']);
  }
}
