import { AfterViewInit, Component, ElementRef, computed, inject, input, linkedSignal, output, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { GameMode, RoomSummary } from '../../../core/models/room.model';
import { GameAccessState } from '../../../core/models/store.model';
import { AuthService } from '../../../core/services/auth.service';
import { ErrorBanner } from '../../../shared/error-banner/error-banner';
import { CreateGameForm, GameKind } from '../create-game-form/create-game-form';

/** 'info' describes the game; 'setup' configures a match of it without leaving the window. */
export type GameDetailStage = 'info' | 'setup';

const MAX_LISTED_ROOMS = 4;

/** The window that opens over the lobby when a game is chosen: what it is, how it's played, and how to start. */
@Component({
  imports: [TranslocoPipe, RouterLink, CreateGameForm, ErrorBanner],
  selector: 'app-game-detail',
  styleUrl: './game-detail.scss',
  templateUrl: './game-detail.html'
})
export class GameDetail implements AfterViewInit {
  protected readonly auth = inject(AuthService);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  readonly mode = input.required<GameMode>();
  readonly glyph = input.required<string>();
  readonly access = input.required<{ state: GameAccessState; minutesLeft: number }>();
  readonly everythingFree = input(false);
  readonly noTimeLabel = input.required<string>();
  /** Shared rooms of this game, live or waiting for players. */
  readonly rooms = input<RoomSummary[]>([]);
  readonly initialStage = input<GameDetailStage>('info');
  readonly initialKind = input<GameKind>('multiplayer');
  readonly searchingOpponent = input(false);
  readonly quickMatchError = input<string | null>(null);

  readonly closed = output<void>();
  readonly findOpponent = output<void>();
  readonly joinRoom = output<RoomSummary>();
  readonly roomCreated = output<string>();
  readonly solitaryStarted = output<string>();
  readonly tournamentCreated = output<string>();

  readonly stage = linkedSignal(() => this.initialStage());
  readonly kind = linkedSignal(() => this.initialKind());

  readonly steps = [1, 2, 3];
  readonly liveCount = computed(() => this.rooms().filter((r) => r.status === 'InProgress').length);
  readonly waitingCount = computed(() => this.rooms().filter((r) => r.status === 'Waiting').length);
  /** Rooms you can still join come before the ones you can only watch. */
  readonly listedRooms = computed(() =>
    [...this.rooms()]
      .sort((a, b) => Number(b.status === 'Waiting') - Number(a.status === 'Waiting'))
      .slice(0, MAX_LISTED_ROOMS)
  );

  ngAfterViewInit(): void {
    // A native modal dialog brings the focus trap, Escape and the inert page behind it. (jsdom lacks showModal.)
    this.dialog().nativeElement.showModal?.();
  }

  setUp(kind: GameKind): void {
    this.kind.set(kind);
    this.showStage('setup');
  }

  showStage(stage: GameDetailStage): void {
    this.stage.set(stage);
    this.dialog().nativeElement.scrollTop = 0;
  }

  /** The dialog fills its own box, so a click whose target is the dialog itself landed on the backdrop. */
  onDialogClick(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) {
      this.closed.emit();
    }
  }
}
