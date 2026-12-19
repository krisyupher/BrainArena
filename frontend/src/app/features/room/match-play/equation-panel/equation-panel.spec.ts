import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { EquationPanel } from './equation-panel';
import { QuestionStartedEvent } from '../../../../core/models/match.model';

const question: QuestionStartedEvent = {
  matchId: 'match-1',
  matchQuestionId: 'q-1',
  index: 0,
  totalQuestions: 5,
  kind: 'equations',
  text: 'Despeja x en términos de a, b y c: a·x + b = c',
  options: null,
  endsAtUtc: new Date(Date.now() + 20000).toISOString(),
  level: null
};

describe('EquationPanel', () => {
  let component: EquationPanel;
  let fixture: ComponentFixture<EquationPanel>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [EquationPanel],
      providers: [provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })]
    }).compileComponents();

    fixture = TestBed.createComponent(EquationPanel);
    component = fixture.componentInstance;
    fixture.componentRef.setInput('phase', 'question');
    fixture.componentRef.setInput('question', question);
    fixture.detectChanges();
  });

  it('submits the typed expression through the form without a native page-reloading submit', () => {
    let emitted: string | null = null;
    component.answerSubmitted.subscribe((v) => (emitted = v));

    const host = fixture.nativeElement as HTMLElement;
    const input = host.querySelector('.equation-form input') as HTMLInputElement;
    input.value = '(c - b)/a';
    input.dispatchEvent(new Event('input'));

    const submit = new Event('submit', { cancelable: true });
    host.querySelector('.equation-form')!.dispatchEvent(submit);

    expect(submit.defaultPrevented).toBe(true);
    expect(emitted).toBe('(c - b)/a');
  });

  it('does not emit a blank answer', () => {
    let emitted: string | null = null;
    component.answerSubmitted.subscribe((v) => (emitted = v));
    component.answerControl.setValue('   ');
    component.submit();

    expect(emitted).toBeNull();
  });

  it('shows the reference solution in the reveal phase', () => {
    fixture.componentRef.setInput('phase', 'reveal');
    fixture.componentRef.setInput('reveal', {
      matchId: 'match-1',
      matchQuestionId: 'q-1',
      index: 0,
      kind: 'equations',
      correctOptionIndex: null,
      correctNumericAnswer: null,
      correctTextAnswer: '(c - b)/a',
      explanation: 'x = (c - b)/a',
      endsAtUtc: new Date().toISOString(),
      scoreboard: []
    });
    fixture.detectChanges();

    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    expect(text).toContain('x = (c - b)/a');
  });
});
