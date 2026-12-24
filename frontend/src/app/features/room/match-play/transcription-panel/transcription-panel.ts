import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { backendUrl } from '../../../../core/backend';
import { QuestionRevealedEvent, QuestionStartedEvent } from '../../../../core/models/match.model';
import { ErrorBanner } from '../../../../shared/error-banner/error-banner';

@Component({
  imports: [ReactiveFormsModule, TranslocoPipe, ErrorBanner],
  selector: 'app-transcription-panel',
  styleUrl: './transcription-panel.scss',
  templateUrl: './transcription-panel.html'
})
export class TranscriptionPanel {
  readonly phase = input.required<'question' | 'reveal'>();
  readonly question = input.required<QuestionStartedEvent>();
  /** Only set once the question has closed. */
  readonly reveal = input<QuestionRevealedEvent | null>(null);
  readonly answerLocked = input(false);
  /** False for a spectator — the recording plays, but the answer box is hidden. */
  readonly canAnswer = input(true);
  readonly errorMessage = input<string | null>(null);

  readonly answerSubmitted = output<string>();
  readonly privateRoom = input(false);
  private readonly http = inject(HttpClient);
  readonly privateAudio = signal<string | null>(null);
  readonly audioFailed = signal(false);

  /** The server streams the recording only while this question is open, so a replay after closing gets nothing. */
  readonly audioUrl = computed(() => backendUrl(`/api/matches/questions/${this.question().matchQuestionId}/audio`));

  readonly answerControl = new FormControl('', { nonNullable: true, validators: [Validators.required] });
  // (ngSubmit) only exists under a FormGroupDirective — without one, the native submit reloads the page.
  readonly answerForm = new FormGroup({ answer: this.answerControl });

  constructor() {
    // A native audio element cannot attach the bearer token. Keep public streaming
    // and use the existing HTTP interceptor for member-only recordings.
    effect((onCleanup) => {
      if (!this.privateRoom() || this.phase() !== 'question') return;
      this.privateAudio.set(null);
      this.audioFailed.set(false);
      let url: string | undefined;
      const request = this.http.get(this.audioUrl(), { responseType: 'blob' }).subscribe({
        next: (blob) => {
          url = URL.createObjectURL(blob);
          this.privateAudio.set(url);
        },
        error: () => this.audioFailed.set(true)
      });
      onCleanup(() => {
        request.unsubscribe();
        if (url) URL.revokeObjectURL(url);
      });
    });

    effect(() => {
      this.question();
      this.answerControl.reset('');
    });

    effect(() => {
      const shouldDisable = this.answerLocked() || this.phase() !== 'question' || !this.canAnswer();
      if (shouldDisable) {
        this.answerControl.disable();
      } else {
        this.answerControl.enable();
      }
    });
  }

  submit(): void {
    const value = this.answerControl.value.trim();
    if (!this.canAnswer() || this.answerLocked() || this.phase() !== 'question' || this.answerControl.invalid || !value) {
      return;
    }

    this.answerSubmitted.emit(value);
  }
}
