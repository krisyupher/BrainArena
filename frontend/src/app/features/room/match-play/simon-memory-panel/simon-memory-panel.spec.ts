import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { FlashNumberEvent, QuestionRevealedEvent, QuestionStartedEvent } from '../../../../core/models/match.model';
import { SimonMemoryPanel } from './simon-memory-panel';

function question(): QuestionStartedEvent {
  return {
    matchId: 'match-1',
    matchQuestionId: 'q-1',
    index: 0,
    totalQuestions: 5,
    kind: 'simon-memory',
    text: '',
    options: null,
    endsAtUtc: new Date(Date.now() + 20000).toISOString(),
    level: 1
  };
}

function flash(position: number, value: number, count = 3, visibleMs = 800): FlashNumberEvent {
  return { matchQuestionId: 'q-1', position, count, value, visibleMs };
}

describe('SimonMemoryPanel', () => {
  let component: SimonMemoryPanel;
  let fixture: ComponentFixture<SimonMemoryPanel>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [SimonMemoryPanel],
      providers: [provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })]
    }).compileComponents();

    fixture = TestBed.createComponent(SimonMemoryPanel);
    component = fixture.componentInstance;
    fixture.componentRef.setInput('phase', 'question');
    fixture.componentRef.setInput('question', question());
  });

  afterEach(() => vi.useRealTimers());

  it('shows only the currently server-sent colour and keeps the pads disabled until answering opens', () => {
    vi.useFakeTimers();
    fixture.componentRef.setInput('flashNumber', flash(0, 2));
    fixture.detectChanges();

    expect(component.litColour()).toBe(2);
    expect(component.stage()).toBe('showing');
    expect((fixture.nativeElement as HTMLElement).querySelectorAll('button:disabled')).toHaveLength(4);

    vi.advanceTimersByTime(800);
    fixture.detectChanges();
    expect(component.litColour()).toBeNull();
    expect(component.stage()).toBe('waiting');
  });

  it('emits one ordered serialised answer only after the full pattern is repeated', () => {
    vi.useFakeTimers();
    fixture.detectChanges();
    fixture.componentRef.setInput('flashNumber', flash(2, 1));
    fixture.componentRef.setInput('answerWindowOpen', true);
    fixture.detectChanges();
    vi.advanceTimersByTime(800);
    fixture.detectChanges();

    let emitted: string | null = null;
    component.answerSubmitted.subscribe((value) => (emitted = value));

    component.chooseColour(1);
    component.chooseColour(0);
    expect(emitted).toBeNull();

    component.chooseColour(3);
    expect(emitted).toBe('1,0,3');
    expect(component.submitted()).toBe(true);

    component.chooseColour(2);
    expect(emitted).toBe('1,0,3');
  });

  it('shows the level and how many colours the round has', () => {
    vi.useFakeTimers();
    fixture.componentRef.setInput('question', { ...question(), level: 4 });
    fixture.detectChanges();
    fixture.componentRef.setInput('flashNumber', flash(0, 2, 6));
    fixture.detectChanges();

    expect((fixture.nativeElement as HTMLElement).querySelector('.simon-level')).not.toBeNull();
    expect((fixture.nativeElement as HTMLElement).querySelector('.simon-level span')).not.toBeNull();
    expect(component.patternLength()).toBe(6);
  });

  it('renders the server-revealed pattern only in the reveal phase', () => {
    const reveal: QuestionRevealedEvent = {
      matchId: 'match-1',
      matchQuestionId: 'q-1',
      index: 0,
      kind: 'simon-memory',
      correctOptionIndex: null,
      correctNumericAnswer: null,
      correctTextAnswer: 'rojo → azul → verde',
      explanation: 'Patrón correcto: rojo → azul → verde',
      endsAtUtc: new Date().toISOString(),
      scoreboard: []
    };

    fixture.componentRef.setInput('phase', 'reveal');
    fixture.componentRef.setInput('reveal', reveal);
    fixture.detectChanges();

    const shown = [...(fixture.nativeElement as HTMLElement).querySelectorAll('.simon-reveal li')].map((li) => li.className);
    expect(shown).toEqual(['red', 'blue', 'green']);
  });
});
