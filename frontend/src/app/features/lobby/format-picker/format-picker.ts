import { Component, model, signal } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { MATCH_FORMATS, MatchFormat } from '../../../core/models/room.model';

/** "Modo de juego": how the match is won, with an information button beside each option. */
@Component({
  imports: [TranslocoPipe],
  selector: 'app-format-picker',
  styleUrl: './format-picker.scss',
  templateUrl: './format-picker.html'
})
export class FormatPicker {
  readonly value = model.required<MatchFormat>();

  readonly formats = MATCH_FORMATS;
  /** The option whose explanation is open, if any. */
  readonly explained = signal<MatchFormat | null>(null);

  toggleInfo(format: MatchFormat): void {
    this.explained.update((current) => (current === format ? null : format));
  }
}
