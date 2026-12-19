import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { TranscriptionPanel } from './transcription-panel';
import { QuestionRevealedEvent, QuestionStartedEvent } from '../../../../core/models/match.model';

const question: QuestionStartedEvent = {
  matchId: 'match-1',
  matchQuestionId: 'mq-7',
  index: 0,
  totalQuestions: 5,
  kind: 'transcription',
  text: 'Escucha el audio y escribe exactamente lo que oyes.',
  options: null,
  endsAtUtc: new Date(Date.now() + 20000).toISOString(),
  level: null
};

describe('TranscriptionPanel', () => {
  let component: TranscriptionPanel;
  let fixture: ComponentFixture<TranscriptionPanel>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TranscriptionPanel],
      providers: [provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })]
    }).compileComponents();

    fixture = TestBed.createComponent(TranscriptionPanel);
    component = fixture.componentInstance;
    fixture.componentRef.setInput('phase', 'question');
    fixture.componentRef.setInput('question', question);
    fixture.detectChanges();
  });

  it('plays the recording for the current question from its per-question audio endpoint', () => {
    const audio = (fixture.nativeElement as HTMLElement).querySelector('audio') as HTMLAudioElement;

    expect(component.audioUrl()).toBe('/api/matches/questions/mq-7/audio');
    expect(audio.getAttribute('src')).toBe('/api/matches/questions/mq-7/audio');
  });

  it('submits the transcription through the form without a native page-reloading submit', () => {
    let emitted: string | null = null;
    component.answerSubmitted.subscribe((v) => (emitted = v));

    const host = fixture.nativeElement as HTMLElement;
    const textarea = host.querySelector('textarea') as HTMLTextAreaElement;
    textarea.value = 'Hola, ¿cómo estás?';
    textarea.dispatchEvent(new Event('input'));

    const submit = new Event('submit', { cancelable: true });
    host.querySelector('.transcription-form')!.dispatchEvent(submit);

    expect(submit.defaultPrevented).toBe(true);
    expect(emitted).toBe('Hola, ¿cómo estás?');
  });

  it('does not emit a blank transcription', () => {
    let emitted: string | null = null;
    component.answerSubmitted.subscribe((v) => (emitted = v));
    component.answerControl.setValue('   ');
    component.submit();

    expect(emitted).toBeNull();
  });

  it('reveals the exact transcript after the question closes', () => {
    const reveal: QuestionRevealedEvent = {
      matchId: 'match-1',
      matchQuestionId: 'mq-7',
      index: 0,
      kind: 'transcription',
      correctOptionIndex: null,
      correctNumericAnswer: null,
      correctTextAnswer: 'Hola, ¿cómo estás?',
      explanation: '',
      endsAtUtc: new Date().toISOString(),
      scoreboard: []
    };
    fixture.componentRef.setInput('phase', 'reveal');
    fixture.componentRef.setInput('reveal', reveal);
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).textContent).toContain('Hola, ¿cómo estás?');
  });
});
