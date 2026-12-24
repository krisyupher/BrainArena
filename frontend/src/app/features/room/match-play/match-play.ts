import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { Subscription } from 'rxjs';
import { RoomHubService } from '../../../core/services/room-hub.service';
import { RoomService } from '../../../core/services/room.service';
import { AuthService } from '../../../core/services/auth.service';
import {
  FlashNumberEvent,
  MatchResyncEvent,
  MatchSpectatorSyncEvent,
  QuestionRevealedEvent,
  QuestionStartedEvent,
  ScoreboardEntry
} from '../../../core/models/match.model';
import { MatchFormat } from '../../../core/models/room.model';
import { MultipleChoicePanel } from './multiple-choice-panel/multiple-choice-panel';
import { CalculationPanel } from './calculation-panel/calculation-panel';
import { EquationPanel } from './equation-panel/equation-panel';
import { TranscriptionPanel } from './transcription-panel/transcription-panel';
import { FlashArithmeticPanel } from './flash-arithmetic-panel/flash-arithmetic-panel';
import { SimonMemoryPanel } from './simon-memory-panel/simon-memory-panel';
import { Chat } from '../chat/chat';
import { CompetitorsPanel, CompetitorViewModel } from '../competitors-panel/competitors-panel';

type Phase = 'countdown' | 'question' | 'reveal';

@Component({
  imports: [TranslocoPipe, RouterLink, MultipleChoicePanel, CalculationPanel, EquationPanel, TranscriptionPanel, FlashArithmeticPanel, SimonMemoryPanel, Chat, CompetitorsPanel],
  selector: 'app-match-play',
  styleUrl: './match-play.scss',
  templateUrl: './match-play.html'
})
export class MatchPlay implements OnInit, OnDestroy {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly roomHub = inject(RoomHubService);
  private readonly roomService = inject(RoomService);
  private readonly auth = inject(AuthService);

  readonly phase = signal<Phase>('countdown');
  readonly currentQuestion = signal<QuestionStartedEvent | null>(null);
  readonly reveal = signal<QuestionRevealedEvent | null>(null);
  readonly scoreboard = signal<ScoreboardEntry[]>([]);
  readonly selectedOption = signal<number | null>(null);
  readonly answerLocked = signal(false);
  readonly secondsLeft = signal(0);
  readonly errorMessage = signal<string | null>(null);
  /** Unknown until the room detail lookup resolves — the answer UI stays hidden until then. */
  readonly privateRoom = signal(false);
  /** How the match is won; null when it has a set number of questions (or before the room is known). */
  readonly format = signal<MatchFormat | null>(null);
  /** The two best scores, best first, to say who is ahead. */
  readonly standing = computed(() => {
    const [first, second] = [...this.scoreboard()].sort((a, b) => b.score - a.score);
    return first && second ? { name: first.displayName, top: first.score, next: second.score } : null;
  });
  readonly pointWinner = computed(() => {
    const winnerId = this.reveal()?.pointWinnerId;
    return this.scoreboard().find((entry) => entry.userId === winnerId)?.displayName ?? null;
  });
  readonly isParticipant = signal<boolean | null>(null);
  /** The latest server-paced presentation item (a flash number or Simon colour). */
  readonly flashNumber = signal<FlashNumberEvent | null>(null);
  /** Always true except while a server-paced presentation is still being shown. */
  readonly answerWindowOpen = signal(true);
  /** Nothing is running this match any more (server restart or failure): show that instead of a frozen countdown. */
  readonly interrupted = signal(false);

  /**
   * Flash-arithmetic HUD state — lives here, not in FlashArithmeticPanel, because match-play.html
   * mounts a fresh panel instance every time it switches between its question-panel and
   * reveal-panel @if blocks (structural directives destroy/recreate on phase change). If this
   * state lived in the panel it would silently reset to zero on every single reveal.
   */
  readonly mySubmittedAnswer = signal<number | null>(null);
  readonly flashStreak = signal(0);
  readonly flashBestStreak = signal(0);
  private flashAnsweredCount = 0;
  private flashCorrectCount = 0;
  readonly flashAccuracy = signal(0);

  protected roomId!: string;
  private endsAt: Date | null = null;
  private tickHandle?: ReturnType<typeof setInterval>;
  private readonly subscriptions = new Subscription();

  get myUserId(): string | undefined {
    return this.auth.currentUser()?.userId;
  }

  /** Any registered user can chat/react here, playing or spectating — not a guest practice session. */
  get isRegistered(): boolean {
    return this.auth.isRegistered();
  }

  get competitors(): CompetitorViewModel[] {
    return this.scoreboard().map((entry) => ({
      userId: entry.userId,
      displayName: entry.displayName,
      score: entry.score,
      isConnected: entry.isConnected
    }));
  }

  ngOnInit(): void {
    this.roomId = this.route.snapshot.paramMap.get('id')!;

    // Whether we can submit answers depends on room membership, which we don't know until this
    // resolves — join as a player (gets MatchResync) or a spectator (gets MatchSpectatorSync)
    // accordingly, rather than assuming player like the pre-spectator-mode code did.
    this.subscriptions.add(this.roomService.getById(this.roomId).subscribe({
      next: (room) => {
        if (this.leaveIfNotPlaying(room.status)) {
          return;
        }
        const userId = this.myUserId;
        const participant = !!userId && room.players.some((p) => p.userId === userId);
        this.privateRoom.set(room.isPrivate);
        this.format.set(room.format === 'FixedQuestions' ? null : room.format);
        this.isParticipant.set(participant);
        // Seeds the competitors panel before any live match event arrives (e.g. during the very
        // first question, before a reveal/resync has ever populated real ScoreboardEntry data).
        // Real data below (questionRevealed / applySync) always overwrites this afterwards.
        this.scoreboard.set(room.players.map((p) => ({ userId: p.userId, displayName: p.displayName, score: 0, isConnected: true })));
        if (participant) {
          this.roomHub.joinRoomGroup(this.roomId);
        } else {
          this.roomHub.joinAsSpectator(this.roomId);
        }
      },
      error: () => {
        // Not found / not visible (e.g. an anonymous visitor and a private room) — don't attempt
        // to join anything, the hub would reject it the same way.
        this.router.navigateByUrl('/lobby');
      }
    }));

    this.subscriptions.add(
      this.roomHub.matchStarting.subscribe((event) => {
        this.phase.set('countdown');
        this.setEndsAt(new Date(Date.now() + event.countdownSeconds * 1000));
      })
    );

    this.subscriptions.add(
      this.roomHub.questionStarted.subscribe((event) => {
        this.phase.set('question');
        this.currentQuestion.set(event);
        this.reveal.set(null);
        this.selectedOption.set(null);
        this.mySubmittedAnswer.set(null);
        this.flashNumber.set(null);
        this.answerWindowOpen.set(event.kind !== 'flash-arithmetic' && event.kind !== 'simon-memory');
        this.answerLocked.set(false);
        this.errorMessage.set(null);
        this.setEndsAt(new Date(event.endsAtUtc));
      })
    );

    this.subscriptions.add(
      this.roomHub.flashNumber.subscribe((event) => {
        if (event.matchQuestionId === this.currentQuestion()?.matchQuestionId) {
          this.flashNumber.set(event);
        }
      })
    );

    this.subscriptions.add(
      this.roomHub.answerWindowOpened.subscribe((event) => {
        if (event.matchQuestionId === this.currentQuestion()?.matchQuestionId) {
          this.answerWindowOpen.set(true);
          this.setEndsAt(new Date(event.endsAtUtc));
        }
      })
    );

    this.subscriptions.add(this.roomHub.answerAccepted.subscribe((id) => {
      if (id === this.currentQuestion()?.matchQuestionId) this.answerLocked.set(true);
    }));

    this.subscriptions.add(
      this.roomHub.questionRevealed.subscribe((event) => {
        this.phase.set('reveal');
        this.reveal.set(event);
        this.scoreboard.set(event.scoreboard);
        this.answerLocked.set(true);
        this.setEndsAt(new Date(event.endsAtUtc));

        // Streak/accuracy tallying — the client already has both the player's own last submission
        // and the revealed correct answer, so no new backend field is needed for these three.
        if (event.kind === 'flash-arithmetic') {
          const submitted = this.mySubmittedAnswer();
          if (submitted !== null) {
            this.flashAnsweredCount++;
            if (submitted === event.correctNumericAnswer) {
              this.flashCorrectCount++;
              this.flashStreak.update((s) => s + 1);
              this.flashBestStreak.update((b) => Math.max(b, this.flashStreak()));
            } else {
              this.flashStreak.set(0);
            }
            this.flashAccuracy.set(Math.round((this.flashCorrectCount / this.flashAnsweredCount) * 100));
          }
        }
      })
    );

    this.subscriptions.add(
      this.roomHub.playerConnectionChanged.subscribe(({ userId, isConnected }) =>
        this.scoreboard.update((entries) => entries.map((e) => (e.userId === userId ? { ...e, isConnected } : e)))
      )
    );

    this.subscriptions.add(
      this.roomHub.matchEnded.subscribe(() => {
        this.router.navigate(['/rooms', this.roomId, 'results']);
      })
    );

    this.subscriptions.add(this.roomHub.matchResync.subscribe((resync) => this.applySync(resync)));

    // The server says the room is marked in progress but nothing runs it; after a reconnect the match may
    // also have ended (or been closed by a restart) meanwhile. Either way, look at the room again.
    this.subscriptions.add(this.roomHub.matchUnavailable.subscribe(() => this.recheckRoom(true)));
    this.subscriptions.add(this.roomHub.reconnected.subscribe(() => this.recheckRoom(false)));

    // Non-personalized counterpart of matchResync, for a spectator joining mid-match.
    this.subscriptions.add(this.roomHub.matchSpectatorSync.subscribe((sync) => this.applySync(sync)));

    this.tickHandle = setInterval(() => this.tick(), 250);
  }

  ngOnDestroy(): void {
    this.subscriptions.unsubscribe();
    if (this.isParticipant() === true) void this.roomHub.leaveRoomGroup(this.roomId);
    if (this.isParticipant() === false) void this.roomHub.leaveAsSpectator(this.roomId);
    if (this.tickHandle) {
      clearInterval(this.tickHandle);
    }
  }

  submitOption(index: number): void {
    const question = this.currentQuestion();
    if (!this.isParticipant() || this.answerLocked() || this.phase() !== 'question' || !question) {
      return;
    }

    this.selectedOption.set(index);
    this.answerLocked.set(true);

    this.roomHub
      .submitOptionAnswer(this.roomId, question.matchQuestionId, index)
      .catch((err: Error) => this.errorMessage.set(err?.message ?? null));
  }

  submitNumeric(value: number): void {
    const question = this.currentQuestion();
    if (!this.isParticipant() || this.answerLocked() || this.phase() !== 'question' || !this.answerWindowOpen() || !question) {
      return;
    }

    this.mySubmittedAnswer.set(value);
    this.answerLocked.set(true);

    this.roomHub
      .submitNumericAnswer(this.roomId, question.matchQuestionId, value)
      .catch((err: Error) => this.errorMessage.set(err?.message ?? null));
  }

  submitText(value: string): void {
    const question = this.currentQuestion();
    if (!this.isParticipant() || this.answerLocked() || this.phase() !== 'question' || !this.answerWindowOpen() || !question) {
      return;
    }

    this.answerLocked.set(true);

    this.roomHub
      .submitTextAnswer(this.roomId, question.matchQuestionId, value)
      .catch((err: Error) => this.errorMessage.set(err?.message ?? null));
  }

  /** Finished: go to the results. Still waiting: back to the waiting room. Returns whether it navigated. */
  private leaveIfNotPlaying(status: string): boolean {
    if (status === 'Finished') {
      this.router.navigate(['/rooms', this.roomId, 'results']);
      return true;
    }
    if (status === 'Waiting') {
      this.router.navigate(['/rooms', this.roomId]);
      return true;
    }
    return false;
  }

  private recheckRoom(serverSaidUnavailable: boolean): void {
    this.subscriptions.add(this.roomService.getById(this.roomId).subscribe({
      next: (room) => {
        if (!this.leaveIfNotPlaying(room.status) && serverSaidUnavailable) {
          this.interrupted.set(true);
        }
      },
      error: () => this.interrupted.set(serverSaidUnavailable)
    }));
  }

  private applySync(sync: MatchResyncEvent | MatchSpectatorSyncEvent): void {
    this.scoreboard.set(sync.scoreboard);
    this.flashNumber.set(null);
    if ((sync.phase === 'Question' || sync.phase === 'Flash') && sync.currentQuestion) {
      this.phase.set('question');
      if (this.currentQuestion()?.matchQuestionId !== sync.currentQuestion.matchQuestionId) {
        this.selectedOption.set(null);
        this.mySubmittedAnswer.set(null);
      }
      this.answerLocked.set('hasAnsweredCurrentQuestion' in sync && sync.hasAnsweredCurrentQuestion);
      this.errorMessage.set(null);
      this.reveal.set(null);
      this.currentQuestion.set(sync.currentQuestion);
      // Mid-flash, the remaining numbers (and AnswerWindowOpened) still arrive live.
      this.answerWindowOpen.set(sync.phase === 'Question');
      this.setEndsAt(new Date(sync.currentQuestion.endsAtUtc));
    } else if (sync.phase === 'Reveal' && sync.currentReveal) {
      this.phase.set('reveal');
      this.reveal.set(sync.currentReveal);
      this.answerLocked.set(true);
      this.setEndsAt(new Date(sync.currentReveal.endsAtUtc));
    } else {
      this.phase.set('countdown');
      this.endsAt = null;
    }
  }

  private setEndsAt(endsAt: Date): void {
    this.endsAt = endsAt;
    this.tick();
  }

  private tick(): void {
    if (!this.endsAt) {
      this.secondsLeft.set(0);
      return;
    }
    const remainingMs = this.endsAt.getTime() - Date.now();
    this.secondsLeft.set(Math.max(0, Math.ceil(remainingMs / 1000)));
  }
}
