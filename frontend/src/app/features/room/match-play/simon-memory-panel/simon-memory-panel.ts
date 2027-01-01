import { Component, OnDestroy, computed, effect, input, output, signal } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { FlashNumberEvent, QuestionRevealedEvent, QuestionStartedEvent } from '../../../../core/models/match.model';
import { ErrorBanner } from '../../../../shared/error-banner/error-banner';

type Stage = 'showing' | 'waiting' | 'answering';

interface SimonColour {
  readonly id: number;
  readonly key: 'red' | 'blue' | 'green' | 'yellow';
}

const COLOURS: readonly SimonColour[] = [
  { id: 0, key: 'red' },
  { id: 1, key: 'blue' },
  { id: 2, key: 'green' },
  { id: 3, key: 'yellow' }
];

/** How the server names each colour when it reveals the pattern. */
const REVEALED_NAMES: Record<string, SimonColour['key']> = { rojo: 'red', azul: 'blue', verde: 'green', amarillo: 'yellow' };

/**
 * Simon board. It receives one colour at a time from the server and only sends a serialised
 * answer once the player has repeated the complete pattern in order.
 */
@Component({
  imports: [TranslocoPipe, ErrorBanner],
  selector: 'app-simon-memory-panel',
  styleUrl: './simon-memory-panel.scss',
  templateUrl: './simon-memory-panel.html'
})
export class SimonMemoryPanel implements OnDestroy {
  readonly phase = input.required<'question' | 'reveal'>();
  readonly question = input.required<QuestionStartedEvent>();
  readonly reveal = input<QuestionRevealedEvent | null>(null);
  readonly flashNumber = input<FlashNumberEvent | null>(null);
  readonly answerWindowOpen = input(false);
  readonly answerLocked = input(false);
  readonly canAnswer = input(true);
  readonly errorMessage = input<string | null>(null);
  readonly answerSubmitted = output<string>();

  readonly colours = COLOURS;
  readonly litColour = signal<number | null>(null);
  readonly selected = signal<number[]>([]);
  readonly submitted = signal(false);
  readonly patternLength = signal(0);
  readonly stage = computed<Stage>(() =>
    this.litColour() !== null ? 'showing' : this.answerWindowOpen() ? 'answering' : 'waiting'
  );

  readonly revealed = computed(() =>
    (this.reveal()?.correctTextAnswer ?? '')
      .split(' → ')
      .map((name) => REVEALED_NAMES[name])
      .filter((key) => !!key)
  );

  private hideTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    effect(() => {
      this.question();
      this.selected.set([]);
      this.submitted.set(false);
      this.patternLength.set(0);
      this.litColour.set(null);
    });

    effect(() => {
      const flash = this.flashNumber();
      clearTimeout(this.hideTimer);
      if (!flash) {
        this.litColour.set(null);
        return;
      }

      this.patternLength.set(flash.count);
      this.litColour.set(flash.value);
      this.hideTimer = setTimeout(() => this.litColour.set(null), flash.visibleMs);
    });
  }

  ngOnDestroy(): void {
    clearTimeout(this.hideTimer);
  }

  chooseColour(colour: number): void {
    if (!this.canAnswer() || this.answerLocked() || this.submitted() || this.phase() !== 'question' || this.stage() !== 'answering') {
      return;
    }

    const next = [...this.selected(), colour];
    this.selected.set(next);
    if (next.length === this.patternLength()) {
      this.submitted.set(true);
      this.answerSubmitted.emit(next.join(','));
    }
  }

  isLit(colour: number): boolean {
    return this.litColour() === colour;
  }
}
