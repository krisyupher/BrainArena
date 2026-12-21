import { Injectable } from '@angular/core';
import { Translation, TranslocoLoader } from '@jsverse/transloco';
import { Observable, from } from 'rxjs';

/**
 * Translations are bundled as lazy chunks instead of fetched from /i18n/*.json: a chunk's file name carries a
 * hash of its content, so a new release can never be shown with an older cached copy. (A fixed URL like
 * /i18n/es.json was cached by browsers from older builds, and every key added since showed up raw, e.g.
 * "lobby.rows.myGames".) public/i18n/*.json stay the single source of truth.
 */
const TRANSLATIONS: Record<string, () => Promise<{ default: Translation }>> = {
  es: () => import('../../../../public/i18n/es.json'),
  en: () => import('../../../../public/i18n/en.json')
};

@Injectable({ providedIn: 'root' })
export class TranslocoHttpLoader implements TranslocoLoader {
  getTranslation(lang: string): Observable<Translation> {
    const load = TRANSLATIONS[lang] ?? TRANSLATIONS['es'];
    return from(load().then((module) => module.default));
  }
}
