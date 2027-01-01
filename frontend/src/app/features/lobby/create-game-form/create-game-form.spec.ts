import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { CreateGameForm, GameKind } from './create-game-form';

const AUTH_STORAGE_KEY = 'brainarena.auth';
const registeredSession = { token: 't', userId: 'u-1', displayName: 'Player One', role: 'Player' };
const guestSession = { token: 't', userId: 'g-1', displayName: 'Guest', role: 'Guest' };

async function createForm(session: object | null, initialKind?: GameKind): Promise<ComponentFixture<CreateGameForm>> {
  if (session) {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify(session));
  }

  await TestBed.configureTestingModule({
    imports: [CreateGameForm],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(CreateGameForm);
  if (initialKind) {
    fixture.componentRef.setInput('initialKind', initialKind);
  }
  fixture.detectChanges();
  await fixture.whenStable();
  return fixture;
}

describe('CreateGameForm', () => {
  afterEach(() => localStorage.removeItem(AUTH_STORAGE_KEY));

  it('defaults to the multiplayer kind and starts valid since every field has a sensible default', async () => {
    const component = (await createForm(registeredSession)).componentInstance;

    expect(component.form.controls.kind.value).toBe('multiplayer');
    expect(component.form.valid).toBe(true);
  });

  it('pre-selects the kind of the lobby tab it was opened from', async () => {
    const component = (await createForm(registeredSession, 'tournament')).componentInstance;

    expect(component.form.controls.kind.value).toBe('tournament');
  });

  it('never asks for a difficulty: a levelled game explains it follows the players\' Elo', async () => {
    const fixture = await createForm(registeredSession);
    fixture.componentInstance.form.controls.gameMode.setValue('simon-memory');
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('select[formControlName="difficulty"]')).toBeNull();
    expect(el.querySelector('.difficulty-hint')).not.toBeNull();
    expect('difficulty' in fixture.componentInstance.form.controls).toBe(false);
  });

  it('offers every topic at once for multiple choice, which gets harder unlike transcription', async () => {
    const fixture = await createForm(registeredSession);
    const el = fixture.nativeElement as HTMLElement;
    fixture.componentInstance.form.controls.gameMode.setValue('multiple-choice');
    fixture.detectChanges();

    const topics = [...el.querySelectorAll<HTMLOptionElement>('select[formControlName="topic"] option')].map((o) => o.value);
    expect(topics).toEqual(['Math', 'Geography', 'Chemistry', 'IcfesGeneral', 'All']);
    expect(el.querySelector('.difficulty-hint')).not.toBeNull();
    expect(fixture.componentInstance.getsHarder).toBe(true);

    fixture.componentInstance.form.controls.gameMode.setValue('transcription');
    expect(fixture.componentInstance.getsHarder).toBe(false);
  });

  it('names a practice after its topic alone when the full name is over the server limit', async () => {
    const component = (await createForm(registeredSession, 'solitary')).componentInstance;
    component.form.patchValue({ gameMode: 'multiple-choice', topic: 'All' });
    component.submit();

    // Untranslated keys are long, like "Práctica: Opción múltiple · Todos los temas" (43 characters; the limit is 40).
    const request = TestBed.inject(HttpTestingController).expectOne('/api/rooms').request;
    expect(request.body.name).toBe('createRoom.practicePrefix: lobby.topic.All');
    expect(request.body.topic).toBe('All');
  });

  it('switching to solitary hides the multiplayer-only fields but keeps the form valid', async () => {
    const fixture = await createForm(registeredSession);
    fixture.componentInstance.setKind('solitary');
    fixture.detectChanges();

    expect(fixture.componentInstance.form.controls.kind.value).toBe('solitary');
    expect(fixture.componentInstance.form.valid).toBe(true);
  });

  it('switching to tournament keeps the form valid with its own defaults', async () => {
    const fixture = await createForm(registeredSession);
    fixture.componentInstance.setKind('tournament');
    fixture.detectChanges();

    expect(fixture.componentInstance.form.controls.kind.value).toBe('tournament');
    expect(fixture.componentInstance.form.valid).toBe(true);
  });

  it('asks for the maximum and minimum again if the server stops fixing the size', async () => {
    const fixture = await createForm(registeredSession);
    TestBed.inject(HttpTestingController).expectOne('/api/rooms/settings').flush({ fixedPlayers: null, defaultFormat: 'LeadBy3' });
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('.duel-hint')).toBeNull();
    expect(el.querySelector('input[formControlName="maxPlayers"]')).not.toBeNull();
    expect(el.querySelector('input[formControlName="minPlayersToStart"]')).not.toBeNull();
    fixture.componentInstance.form.controls.maxPlayers.setValue(1);
    expect(fixture.componentInstance.invalidFieldLabels()).toEqual(['createRoom.maxPlayers']);
  });

  it('never asks how many players a multiplayer room has: it is always one against one', async () => {
    const fixture = await createForm(registeredSession);
    const el = fixture.nativeElement as HTMLElement;

    expect(el.querySelector('.duel-hint')).not.toBeNull();
    expect(el.querySelector('input[formControlName="maxPlayers"]')).toBeNull();
    expect(el.querySelector('input[formControlName="minPlayersToStart"]')).toBeNull();

    el.querySelectorAll<HTMLButtonElement>('.kind-switch button')[2].click(); // tournament
    fixture.detectChanges();
    expect(el.querySelector('.duel-hint')).toBeNull();
    expect(el.querySelector('input[formControlName="tournamentSize"]')).not.toBeNull();
    expect(el.querySelector('input[formControlName="minPlayersToStart"]')).not.toBeNull();
  });

  it('asks a multiplayer host how the match is won instead of a number of questions, with an explanation per mode', async () => {
    const fixture = await createForm(registeredSession);
    const el = fixture.nativeElement as HTMLElement;
    // A bad number left behind in another kind doesn't block a match that doesn't use it.
    fixture.componentInstance.setKind('solitary');
    fixture.componentInstance.form.controls.questionCount.setValue(3);
    fixture.componentInstance.setKind('multiplayer');
    fixture.detectChanges();

    expect(el.querySelector('input[formControlName="questionCount"]')).toBeNull();
    const options = el.querySelectorAll<HTMLInputElement>('app-format-picker input[type="radio"]');
    expect([...options].map((o) => o.value)).toEqual(['BestOf5', 'BestOf7', 'BestOf9', 'LeadBy2', 'LeadBy3', 'SuddenDeath']);
    expect(options[4].checked).toBe(true);

    const info = el.querySelectorAll<HTMLButtonElement>('app-format-picker .info');
    expect(info.length).toBe(6);
    info[5].click();
    fixture.detectChanges();
    expect(el.querySelector('app-format-picker .explanation')?.textContent).toContain('createRoom.format.info.SuddenDeath');
    expect(options[4].checked).toBe(true); // reading about a mode doesn't choose it

    options[5].click();
    fixture.componentInstance.submit();
    const request = TestBed.inject(HttpTestingController).expectOne('/api/rooms').request;
    expect(request.body.format).toBe('SuddenDeath');
  });

  it('asks for the number of questions in practice, and everywhere if the server turns the modes off', async () => {
    const fixture = await createForm(registeredSession);
    const el = fixture.nativeElement as HTMLElement;
    const kinds = el.querySelectorAll<HTMLButtonElement>('.kind-switch button');
    kinds[0].click(); // solitary
    fixture.detectChanges();
    expect(el.querySelector('app-format-picker')).toBeNull();
    expect(el.querySelector('input[formControlName="questionCount"]')).not.toBeNull();

    TestBed.inject(HttpTestingController).expectOne('/api/rooms/settings').flush({ fixedPlayers: 2, defaultFormat: null });
    kinds[1].click(); // multiplayer
    fixture.detectChanges();
    expect(el.querySelector('app-format-picker')).toBeNull();
    expect(el.querySelector('input[formControlName="questionCount"]')).not.toBeNull();
  });

  it('offers only solitary practice to an anonymous visitor, whatever tab it was opened from', async () => {
    const component = (await createForm(null, 'multiplayer')).componentInstance;

    expect(component.kinds()).toEqual(['solitary']);
    expect(component.form.controls.kind.value).toBe('solitary');

    component.setKind('tournament');
    expect(component.form.controls.kind.value).toBe('solitary');
  });

  it('offers only solitary practice to a guest session too', async () => {
    const component = (await createForm(guestSession, 'tournament')).componentInstance;

    expect(component.kinds()).toEqual(['solitary']);
    expect(component.form.controls.kind.value).toBe('solitary');
  });
  it('says why "Create" is disabled when a number is out of range', async () => {
    const fixture = await createForm(null);
    fixture.componentInstance.form.controls.questionCount.setValue(3);
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    const hint = el.querySelector('input[formControlName="questionCount"] + .field-hint');
    expect(hint?.classList.contains('field-error')).toBe(true);
    expect(el.querySelector('button[type="submit"]')?.hasAttribute('disabled')).toBe(true);
    // The summary names the field to fix (keys, since this test loads no translations).
    expect(fixture.componentInstance.invalidFieldLabels()).toEqual(['createRoom.questionCount']);
  });

  it('shows progress while creating and a message if it fails without one from the server', async () => {
    const fixture = await createForm(null);
    const http = TestBed.inject(HttpTestingController);
    fixture.componentInstance.submit();
    fixture.detectChanges();

    const button = (fixture.nativeElement as HTMLElement).querySelector('button[type="submit"]')!;
    expect(button.querySelector('.spinner')).not.toBeNull();
    expect(button.getAttribute('aria-busy')).toBe('true');

    http.expectOne('/api/rooms').flush(null, { status: 0, statusText: 'Network error' });
    fixture.detectChanges();
    expect(fixture.componentInstance.submitting()).toBe(false);
    expect(fixture.componentInstance.errorMessage()).toBe('createRoom.createFailed');
  });

  it('explains the tournament lock without offering checkout if payments are disabled', async () => {
    const fixture = await createForm(registeredSession);
    TestBed.inject(HttpTestingController).expectOne('/api/store/products').flush({
      paymentMode: 'Disabled',
      freeMinutesPerDay: 20,
      products: [{ key: 'multiple-choice', name: 'x', priceCop: 1, owned: false, kind: 'Game', freeSecondsLeft: 600 }]
    });
    fixture.componentInstance.setKind('tournament');
    fixture.detectChanges();
    const lock = (fixture.nativeElement as HTMLElement).querySelector('.store-lock');
    expect(lock?.textContent).toContain('lobby.tournamentsNeedGame');
    expect(lock?.querySelector('a')).toBeNull();
  });

  it('locks a game out of free time today, and tournaments of any game not bought', async () => {
    const fixture = await createForm(registeredSession);
    const http = TestBed.inject(HttpTestingController);
    http.expectOne('/api/store/products').flush({
      paymentMode: 'Simulated',
      freeMinutesPerDay: 20,
      products: [
        { key: 'multiple-choice', name: 'x', priceCop: 1, owned: false, kind: 'Game', freeSecondsLeft: 600 },
        { key: 'calculation', name: 'y', priceCop: 1, owned: false, kind: 'Game', freeSecondsLeft: 0 }
      ]
    });
    const component = fixture.componentInstance;

    expect(component.lockReason).toBeNull();
    component.setKind('tournament');
    expect(component.lockReason).toBe('lockedTournament');
    component.setKind('solitary');
    component.form.controls.gameMode.setValue('calculation');
    expect(component.lockReason).toBe('lockedNoTime');
  });
});
