import { Component, OnInit, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { ReactiveFormsModule, FormBuilder, Validators } from '@angular/forms';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { RoomService } from '../../../core/services/room.service';
import { TournamentService } from '../../../core/services/tournament.service';
import { AuthService } from '../../../core/services/auth.service';
import { RoomHubService } from '../../../core/services/room-hub.service';
import { StoreService } from '../../../core/services/store.service';
import { RouterLink } from '@angular/router';
import { GAME_MODES, GameMode, MatchFormat, ROOM_TOPICS, RoomKind, RoomTopic } from '../../../core/models/room.model';
import { StoreProduct } from '../../../core/models/store.model';
import { FormatPicker } from '../format-picker/format-picker';

/** UI-level kind selector — a superset of the wire-level RoomKind, since "tournament" isn't a Room at all. */
export type GameKind = 'solitary' | 'multiplayer' | 'tournament';

const GAME_KINDS: GameKind[] = ['solitary', 'multiplayer', 'tournament'];

/** Same limit as RoomValidation and TournamentValidation on the server. */
const MAX_NAME_LENGTH = 40;

@Component({
  imports: [ReactiveFormsModule, TranslocoPipe, RouterLink, FormatPicker],
  selector: 'app-create-game-form',
  styleUrl: './create-game-form.scss',
  templateUrl: './create-game-form.html'
})
export class CreateGameForm implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly roomService = inject(RoomService);
  private readonly tournamentService = inject(TournamentService);
  private readonly auth = inject(AuthService);
  private readonly roomHub = inject(RoomHubService);
  private readonly storeService = inject(StoreService);
  private readonly transloco = inject(TranslocoService);

  /** Pre-selects the form's kind to match whichever lobby tab was active when it was opened. */
  readonly initialKind = input<GameKind>('multiplayer');
  /** Pre-selects the game mode when the form is opened from one of the lobby's game cards. */
  readonly initialGameMode = input<GameMode | null>(null);

  /** The game is already chosen (its detail window is open), so the form doesn't ask for it again. */
  readonly gameModeFixed = input(false);

  readonly roomCreated = output<string>();
  readonly solitaryStarted = output<string>();
  readonly tournamentCreated = output<string>();
  readonly cancelled = output<void>();

  /** Without a real account (anonymous or a guest session) only Solitary practice is playable. */
  readonly kinds = computed<GameKind[]>(() => (this.auth.isRegistered() ? GAME_KINDS : ['solitary']));
  readonly topics = ROOM_TOPICS;
  readonly gameModes = GAME_MODES;
  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);
  /** Players in every multiplayer room, set by the server; null lets the host choose the maximum and minimum. */
  readonly fixedPlayers = signal<number | null>(2);
  /** Set by the server; null brings back a set number of questions for multiplayer. */
  readonly defaultFormat = signal<MatchFormat | null>('LeadBy3');
  /** How this multiplayer match will be won. */
  readonly format = linkedSignal<MatchFormat>(() => this.defaultFormat() ?? 'FixedQuestions');
  readonly createdShareCode = signal<string | null>(null);
  private createdRoomId: string | null = null;

  readonly form = this.fb.nonNullable.group({
    kind: 'multiplayer' as GameKind,
    gameMode: ['multiple-choice' as GameMode, [Validators.required]],
    topic: ['Math' as RoomTopic, [Validators.required]],
    questionCount: [10, [Validators.required, Validators.min(5), Validators.max(20)]],
    secondsPerQuestion: [20, [Validators.required, Validators.min(10), Validators.max(60)]],
    maxPlayers: [6, [Validators.required, Validators.min(2), Validators.max(10)]],
    minPlayersToStart: [2, [Validators.required, Validators.min(2)]],
    isPrivate: [false],
    tournamentSize: [8, [Validators.required, Validators.min(4), Validators.max(64)]],
    roomSize: [2, [Validators.required, Validators.min(2), Validators.max(10)]],
    advancesPerRoom: [1, [Validators.required, Validators.min(1)]]
  });

  /** Multiplayer matches end by points, not after a number of questions. */
  get choosesFormat(): boolean {
    return this.form.controls.kind.value === 'multiplayer' && this.defaultFormat() !== null;
  }

  /** Recordings all have the same level; every other game gets harder as the match goes on. */
  get getsHarder(): boolean {
    return this.form.controls.gameMode.value !== 'transcription';
  }

  /** Topic only drives bank-backed modes — generated modes create their own round content. */
  get isTopicRelevant(): boolean {
    return this.form.controls.gameMode.value === 'multiple-choice' || this.form.controls.gameMode.value === 'transcription';
  }

  /** Modes with levels: the server picks the level from the players' Elo when the match starts. */
  get isDifficultyRelevant(): boolean {
    const mode = this.form.controls.gameMode.value;
    return mode === 'multiple-choice' || mode === 'flash-arithmetic' || mode === 'simon-memory' || mode === 'equations';
  }

  /** The store's game products (key -> product); a mode missing here isn't sold and is never locked. The server enforces this too. */
  readonly games = signal<Map<string, StoreProduct>>(new Map());
  readonly checkoutDisabled = signal(false);

  /**
   * Why this combination can't be created, as an i18n key under createRoom, or null. Rooms of a game not bought
   * are fine while today's free minutes last; tournaments need the game bought.
   */
  get lockReason(): 'lockedTournament' | 'lockedNoTime' | null {
    const product = this.games().get(this.form.controls.gameMode.value);
    if (!product || product.owned) {
      return null;
    }
    if (this.form.controls.kind.value === 'tournament') {
      return 'lockedTournament';
    }
    return product.freeSecondsLeft === 0 ? 'lockedNoTime' : null;
  }

  /** The visible fields that block "Create", by their label, so the summary says exactly what to fix. */
  invalidFieldLabels(): string[] {
    const kind = this.form.controls.kind.value;
    const fields: [keyof typeof this.form.controls, string][] = [
      ['questionCount', 'createRoom.questionCount'],
      ['secondsPerQuestion', 'createRoom.secondsPerQuestion']
    ];
    if (kind === 'multiplayer' && this.fixedPlayers() === null) {
      fields.push(['maxPlayers', 'createRoom.maxPlayers'], ['minPlayersToStart', 'createRoom.minPlayersToStart']);
    }
    if (kind === 'tournament') {
      fields.push(
        ['tournamentSize', 'tournaments.tournamentSize'],
        ['roomSize', 'tournaments.roomSize'],
        ['advancesPerRoom', 'tournaments.advancesPerRoom'],
        ['minPlayersToStart', 'createRoom.minPlayersToStart']
      );
    }
    return fields.filter(([control]) => this.isInvalid(control)).map(([, label]) => this.transloco.translate(label));
  }

  /** Out of range: its hint turns into an error so the user sees why "Create" is disabled. */
  isInvalid(control: keyof typeof this.form.controls): boolean {
    return this.form.controls[control].invalid;
  }

  ngOnInit(): void {
    // Not in the form's field initializer: signal inputs aren't bound yet when those run.
    this.setKind(this.initialKind());
    const mode = this.initialGameMode();
    if (mode) {
      this.form.controls.gameMode.setValue(mode);
    }

    this.roomService.getSettings().subscribe({
      next: (settings) => {
        this.fixedPlayers.set(settings.fixedPlayers);
        this.defaultFormat.set(settings.defaultFormat);
        this.syncQuestionCount();
      },
      error: () => undefined
    });

    this.storeService.getCatalog().subscribe({
      next: (catalog) => {
        this.checkoutDisabled.set(catalog.paymentMode === 'Disabled');
        this.games.set(new Map(catalog.products.filter((p) => p.kind === 'Game').map((p) => [p.key, p])));
      },
      error: () => undefined
    });
  }

  setKind(kind: GameKind): void {
    this.form.controls.kind.setValue(this.kinds().includes(kind) ? kind : 'solitary');
    this.syncQuestionCount();
  }

  /** Disabled while hidden, so a number left out of range there can't block "Create". */
  private syncQuestionCount(): void {
    const control = this.form.controls.questionCount;
    if (this.choosesFormat) {
      control.disable();
    } else {
      control.enable();
    }
  }

  submit(): void {
    if (this.form.invalid || this.submitting() || this.lockReason) {
      return;
    }

    this.errorMessage.set(null);
    this.submitting.set(true);

    const values = this.form.getRawValue();
    const name = this.computeName(values.kind, values.gameMode, values.topic);

    if (values.kind === 'tournament') {
      this.tournamentService
        .create({
          name,
          topic: values.topic,
          gameMode: values.gameMode,
          questionCount: values.questionCount,
          secondsPerQuestion: values.secondsPerQuestion,
          tournamentSize: values.tournamentSize,
          roomSize: values.roomSize,
          advancesPerRoom: values.advancesPerRoom,
          minPlayersToStart: values.minPlayersToStart
        })
        .subscribe({
          next: (tournament) => {
            this.submitting.set(false);
            this.tournamentCreated.emit(tournament.id);
          },
          error: (err) => this.handleError(err)
        });
      return;
    }

    const kind: RoomKind = values.kind === 'solitary' ? 'Solitary' : 'Multiplayer';

    this.roomService
      .create({
        name,
        topic: values.topic,
        gameMode: values.gameMode,
        questionCount: values.questionCount,
        secondsPerQuestion: values.secondsPerQuestion,
        maxPlayers: values.maxPlayers,
        minPlayersToStart: values.minPlayersToStart,
        isPrivate: values.isPrivate,
        kind,
        ...(this.choosesFormat ? { format: this.format() } : {})
      })
      .subscribe({
        next: async (result) => {
          this.submitting.set(false);
          const room = result.room;

          if (result.guestAuth) {
            // Anonymous Solitary creation minted a throwaway guest account — apply its session and
            // wait for the hub to reconnect under the new identity before navigating, so MatchPlay's
            // upcoming joinRoomGroup call (which requires auth) doesn't race an in-flight reconnect.
            this.auth.applyAuth(result.guestAuth);
            await this.roomHub.disconnect();
            await this.roomHub.connect();
          }

          if (values.kind === 'solitary') {
            // A solitary room auto-starts synchronously inside the create call — if it's not
            // already InProgress by the time the response comes back, question generation failed
            // (e.g. not enough content for the topic) and it never will retry, since nobody else
            // can ever join a 1/1 room. Surface that as a creation failure, not a waiting room.
            if (room.status === 'InProgress') {
              this.solitaryStarted.emit(room.id);
            } else {
              this.errorMessage.set(this.transloco.translate('createRoom.solitaryStartFailed'));
            }
            return;
          }

          this.createdRoomId = room.id;
          if (room.isPrivate && room.shareCode) {
            this.createdShareCode.set(room.shareCode);
          } else {
            this.roomCreated.emit(room.id);
          }
        },
        error: (err) => this.handleError(err)
      });
  }

  continueToRoom(): void {
    if (this.createdRoomId) {
      this.roomCreated.emit(this.createdRoomId);
    }
  }

  cancel(): void {
    this.cancelled.emit();
  }

  /** The server's own message when it gave one (e.g. out of free time), otherwise a generic one: never a silent failure. */
  private handleError(err: { error?: { title?: string } }): void {
    this.submitting.set(false);
    this.errorMessage.set(err?.error?.title ?? this.transloco.translate('createRoom.createFailed'));
  }

  private computeName(kind: GameKind, gameMode: GameMode, topic: RoomTopic): string {
    const modeLabel = this.transloco.translate('createRoom.gameModeOption.' + gameMode);
    const topicLabel = gameMode === 'multiple-choice' ? this.transloco.translate('lobby.topic.' + topic) : null;
    const base = topicLabel ? `${modeLabel} · ${topicLabel}` : modeLabel;

    if (kind === 'multiplayer') {
      return base;
    }

    const prefix = this.transloco.translate(kind === 'solitary' ? 'createRoom.practicePrefix' : 'createRoom.tournamentPrefix');
    const name = `${prefix}: ${base}`;
    // The server rejects longer names ("Práctica: Opción múltiple · Cultura general"): the topic alone still says it.
    return name.length <= MAX_NAME_LENGTH ? name : `${prefix}: ${topicLabel ?? modeLabel}`;
  }
}
