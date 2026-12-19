import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { TranscriptionForm } from './transcription-form';

describe('TranscriptionForm', () => {
  let fixture: ComponentFixture<TranscriptionForm>;
  let component: TranscriptionForm;
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [TranscriptionForm],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } })
      ]
    }).compileComponents();

    fixture = TestBed.createComponent(TranscriptionForm);
    component = fixture.componentInstance;
    http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('will not submit without a recording', () => {
    component.form.patchValue({ transcript: 'Hola a todos desde Bogotá' });
    component.submit();

    http.expectNone('/api/questions/transcription');
  });

  it('uploads the recording and transcript as multipart form data, then reports saved', () => {
    const saved = vi.fn();
    component.saved.subscribe(saved);
    component.form.patchValue({ topic: 'Geography', language: 'es', transcript: 'Hola a todos desde Bogotá' });
    component.audioFile.set(new File([new Uint8Array([1, 2, 3])], 'clip.mp3', { type: 'audio/mpeg' }));

    component.submit();

    const request = http.expectOne('/api/questions/transcription');
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toBeInstanceOf(FormData);
    const body = request.request.body as FormData;
    expect(body.get('topic')).toBe('Geography');
    expect(body.get('transcript')).toBe('Hola a todos desde Bogotá');
    expect(body.get('audio')).toBeInstanceOf(File);

    request.flush({ id: 'q-1', topic: 'Geography', language: 'es', transcript: 'Hola a todos desde Bogotá' });
    expect(saved).toHaveBeenCalled();
  });
});
