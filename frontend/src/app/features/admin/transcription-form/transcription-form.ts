import { Component, inject, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe } from '@jsverse/transloco';
import { QuestionService } from '../../../core/services/question.service';
import { QUESTION_TOPICS, RoomTopic } from '../../../core/models/room.model';
import { ErrorBanner } from '../../../shared/error-banner/error-banner';

@Component({
  imports: [ReactiveFormsModule, TranslocoPipe, ErrorBanner],
  selector: 'app-transcription-form',
  styleUrl: './transcription-form.scss',
  templateUrl: './transcription-form.html'
})
export class TranscriptionForm {
  private readonly fb = inject(FormBuilder);
  private readonly questionService = inject(QuestionService);

  readonly saved = output<void>();
  readonly cancelled = output<void>();

  readonly topics = QUESTION_TOPICS;
  readonly submitting = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly audioFile = signal<File | null>(null);

  readonly form = this.fb.nonNullable.group({
    topic: ['Math' as RoomTopic, [Validators.required]],
    language: ['es', [Validators.required]],
    transcript: ['', [Validators.required, Validators.minLength(5), Validators.maxLength(1000)]]
  });

  onAudioChange(event: Event): void {
    this.audioFile.set((event.target as HTMLInputElement).files?.[0] ?? null);
  }

  submit(): void {
    const file = this.audioFile();
    if (this.form.invalid || !file || this.submitting()) {
      return;
    }

    const values = this.form.getRawValue();
    const body = new FormData();
    body.append('topic', values.topic);
    body.append('language', values.language);
    body.append('transcript', values.transcript.trim());
    body.append('audio', file, file.name);

    this.errorMessage.set(null);
    this.submitting.set(true);
    this.questionService.createTranscription(body).subscribe({
      next: () => {
        this.submitting.set(false);
        this.form.reset({ topic: values.topic, language: values.language, transcript: '' });
        this.audioFile.set(null);
        this.saved.emit();
      },
      error: (err: { error?: { title?: string } }) => {
        this.submitting.set(false);
        this.errorMessage.set(err?.error?.title ?? null);
      }
    });
  }
}
