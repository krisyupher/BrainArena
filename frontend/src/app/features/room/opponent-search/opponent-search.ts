import { Component, computed, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';

/** The waiting room's "you vs. ?" animation: searches until the opponent arrives, then shows who it is. */
@Component({
  imports: [TranslocoPipe],
  selector: 'app-opponent-search',
  styleUrl: './opponent-search.scss',
  templateUrl: './opponent-search.html'
})
export class OpponentSearch {
  readonly myName = input.required<string>();
  /** Null while nobody has joined yet. */
  readonly opponentName = input<string | null>(null);
  /** A private room waits for someone invited with its code instead of searching the lobby. */
  readonly invited = input(false);

  readonly titleKey = computed(() => {
    if (this.opponentName()) {
      return 'room.opponentFound';
    }
    return this.invited() ? 'room.waitingForInvited' : 'room.searchingOpponent';
  });

  readonly hintKey = computed(() => {
    if (this.opponentName()) {
      return 'room.startingMatch';
    }
    return this.invited() ? 'room.waitingForInvitedHint' : 'room.searchingOpponentHint';
  });

  initial(name: string): string {
    return name.charAt(0).toUpperCase();
  }
}
