import { Component, ElementRef, HostListener, effect, inject, signal } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { AuthService } from './core/services/auth.service';
import { RoomHubService } from './core/services/room-hub.service';
import { ThemeService } from './core/services/theme.service';
import { StoreService } from './core/services/store.service';
import { ThemeKey } from './core/themes';

@Component({
  imports: [RouterOutlet, RouterLink, TranslocoPipe],
  selector: 'app-root',
  styleUrl: './app.scss',
  templateUrl: './app.html'
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly theme = inject(ThemeService);
  private readonly transloco = inject(TranslocoService);
  protected readonly roomHub = inject(RoomHubService);
  private readonly storeService = inject(StoreService);
  private readonly elementRef = inject(ElementRef<HTMLElement>);

  protected readonly activeLang = this.transloco.activeLang;
  protected readonly dropdownOpen = signal(false);
  /** Briefly confirms that a dropped connection came back (and the open room caught up). */
  protected readonly justReconnected = signal(false);
  private reconnectedTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    // The hub connection is app-wide, not tied to any one route or to being logged in — anonymous
    // visitors can spectate a room/match, so it's established unconditionally on bootstrap. A
    // connection's identity is fixed at handshake time (the JWT is read once via
    // accessTokenFactory), so any identity change needs a full reconnect. Keyed on the token, not
    // on isAuthenticated: a guest session signing up or logging in stays "authenticated" throughout,
    // but the hub must stop acting as the guest. Skips the effect's initial run.
    // A failed connect shows up as the 'lost' banner, with a retry button.
    this.roomHub.connect().catch(() => undefined);
    this.roomHub.reconnected.subscribe(() => {
      this.justReconnected.set(true);
      clearTimeout(this.reconnectedTimer);
      this.reconnectedTimer = setTimeout(() => this.justReconnected.set(false), 3000);
    });
    let previousToken = this.auth.token();
    effect(() => {
      const token = this.auth.token();
      if (token !== previousToken) {
        this.roomHub
          .disconnect()
          .then(() => this.roomHub.connect())
          .catch(() => undefined);
      }
      previousToken = token;
    });

    // Which premium styles this user owns follows the session too: signing out (or in as someone
    // else) must not keep a style that account didn't buy. Runs once on start as well.
    effect(() => {
      this.auth.token();
      this.refreshOwnedThemes();
    });
  }

  // First outside-click-to-close pattern in the codebase — everything else that opens/closes
  // (e.g. the reaction picker) only closes via re-click or an explicit action. A top-level settings
  // menu is more exposed to "opened and forgotten," so this one gets it.
  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent): void {
    if (this.dropdownOpen() && !this.elementRef.nativeElement.contains(event.target as Node)) {
      this.dropdownOpen.set(false);
    }
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    this.dropdownOpen.set(false);
  }

  retryConnection(): void {
    this.roomHub.retry().catch(() => undefined);
  }

  toggleDropdown(): void {
    this.dropdownOpen.set(!this.dropdownOpen());
  }

  setLang(lang: string): void {
    this.transloco.setActiveLang(lang);
  }

  setTheme(theme: ThemeKey): void {
    this.theme.setTheme(theme);
  }

  private refreshOwnedThemes(): void {
    // A failed request leaves things as they are rather than resetting someone's paid style.
    this.storeService.getCatalog().subscribe({ next: (catalog) => this.theme.syncOwnership(catalog), error: () => undefined });
  }

  logout(): void {
    this.dropdownOpen.set(false);
    this.auth.logout();
  }
}
