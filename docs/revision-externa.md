# BrainArena: features and brief for an external review

Date: 2026-12-20. Branch: `main`, last commit `7db2d3d`. **The changes from this session are not committed**: they are in the working tree (see §2).

## 0. Rules for the reviewer (mandatory)

- **Read-only.** Don't commit, push, deploy or publish anything. Don't edit files; report findings and propose patches as text.
- **Don't touch existing data.** Don't stop, recreate or modify the `brainarena-postgres` container. Don't touch the databases `brainarena_visual_20261219_161713_5848` or `brainarena_simon_candidate_visual_20261219_163328_2173`, and don't use or delete their data.
- **Integration tests use their own database.** Each fixture creates and drops `brainarena_test_{guid}`. Compare the list of databases before and after the run: it must be identical.
- **Secrets.** Don't print or copy values from `appsettings*.json` (connection string, JWT, Mercado Pago, Twilio, Facebook). Mask them if you have to cite them.
- **Running app.** It may be up on `http://localhost:4200` (Angular) and `:5260` (API, `brainarena` database). If you need your own instance, use other ports.
- Don't install anything.

## 1. Stack and how to run it

- Frontend: Angular 22 (standalone components, signals, zoneless), Vitest, Transloco (es/en, Spanish is the default).
- Backend: ASP.NET Core .NET 10, SignalR, EF Core + Npgsql, PostgreSQL. Layers: `Domain → Application → Infrastructure → Api`. `Application` never references `Infrastructure` or `Api`; it defines interfaces in `Application/Abstractions/`.
- Read `CLAUDE.md` at the repo root first: it documents architecture, decisions and known gotchas.

```bash
docker compose up -d postgres                          # only if it isn't already running
cd backend && dotnet run --project src/BrainArena.Api   # :5260, applies migrations on startup
cd frontend && npm start                                # :4200, proxies /api and /hubs

dotnet build backend/BrainArena.slnx
dotnet test backend/tests/BrainArena.Application.Tests     # unit, no external dependencies
dotnet test backend/tests/BrainArena.IntegrationTests      # needs Postgres; about 2 min
cd frontend && npx ng test --watch=false                   # NOT `npm test -- --run`
cd frontend && npx ng build --output-path <tmp-folder>
```

**Current state (2026-12-20):**
- Backend: unit 249/249, integration 51/51.
- Frontend: 60/60. The build passes with one pre-existing warning: the `lobby.scss` budget (5.35 kB > 4 kB).

## 2. Review scope

**Priority: uncommitted changes** (`git status`):

1. **Elo + ranking + matchmaking** (§3.1), entirely new.
2. **Sign-in with Google, Facebook and phone; confirm password; show/hide password** (§3.2).
3. Fix to the SMS resend cooldown (§3.2, "Phone").
4. "Buscar rival" ("Find an opponent") button in the lobby, Elo change on the results page.

New migrations: `20261220001938_AddExternalLogins` and `20261220171815_AddPlayerRatings`.

**Already in `main`, for context or regression checks** (§4): rooms, matches, game modes, spectators, chat, reactions, tournaments, practice, guests, store, Netflix-style lobby, theme.

## 3. New features (main focus)

### 3.1 Elo, leaderboards and quick match

**Model**
- One rating per game mode: `PlayerRating`, primary key `(UserId, GameMode)`, with `Rating`, `PeakRating`, `GamesPlayed`, `Wins`, `UpdatedAt`.
- The **overall** rating is not stored. It is the unweighted average of the modes with games > 0; with none it is 1200.
- Start at 1200, floor 100. **Provisional** ("?" in the UI) under 10 games.
- `MatchPlayer.RatingBefore` / `RatingAfter` store each match's change.

**Formula** (`Application/Ratings/EloCalculator.cs`)
- Pairwise multiplayer Elo. Each player is compared with every other by final score: higher = 1, tie = 0.5, lower = 0.
- `E = 1 / (1 + 10^((R_opp − R)/400))`, `Δ = K × Σ(S − E) / (N − 1)`. In a 1v1 this is classic Elo.
- K per player: 40 under 30 games in that mode, 20 after, 10 from 2400. It isn't necessarily zero-sum (each player uses their own K), as on chess.com.
- Rounding `AwayFromZero`, then the floor of 100.

**When it's applied** (`RatingService.ApplyMatchResultAsync`)
- Called from `MatchOrchestrator.FinalizeMatchAsync`, after saving final ranks and **before** tournament advancement, inside its own try/catch. If it fails, it must not block results or the bracket.
- Only rated if: the match is `Finished`, the room is `RoomKind.Multiplayer` (tournament rounds included, Solitary never), and ≥ 2 registered players (guests excluded).
- Idempotent: if any `MatchPlayer.RatingAfter` already exists, it isn't recomputed.
- `Wins++` only for `FinalRank == 1`.
- Concurrency: a static `SemaphoreSlim` (assumes a single instance, like `MatchOrchestrator`).
- `RankingEntry` carries `RatingBefore/RatingAfter` in the SignalR `MatchEnded` event and in `GET /api/rooms/{id}/results`.

**Quick match** (`Application/Ratings/MatchmakingService.cs`)
- `POST /api/ratings/quick-match` with `{ gameMode, name, topic }`. Registered users only, `room-creation` rate limit.
- Steps:
  1. Validates the mode against `IGameModeRegistry`.
  2. Candidates are waiting, public, Multiplayer rooms of that mode.
  3. If the user is already in one, it returns that room.
  4. Otherwise it joins the room with a free seat whose average player rating is closest to theirs, within a band of 150 + 50 per 10 s the room has waited (max 800).
  5. Otherwise it creates a 2-player room with 10 questions of 20 s through `RoomService.CreateRoomAsync`, so `RoomValidation` and the store check apply.
- In a paid mode without a purchase, joining an existing room works, but **creating** one returns 403.
- The name comes from the client (`"Clasificatoria: {mode}"`); fallback `"Ranked"`.

**Endpoints** (`Api/Controllers/RatingsController.cs`)
- `GET /api/ratings/leaderboard/{overall|modeKey}?take=50`: anonymous; unknown scope = 404; max 100.
- `GET /api/ratings/players/{userId}`: anonymous.
- `GET /api/ratings/me`: registered users.
- `POST /api/ratings/quick-match`: registered users.

**Frontend**
- `/ranking` (`features/ranking/`, link in the header menu):
  - Your overall rating, plus a table of all modes: rating, peak, games, wins, with unplayed modes at 1200?. "Buscar rival" button per mode.
  - Leaderboard with tabs for General and each mode (`?scope=`), your own row highlighted. Ignores late responses from a tab already left.
- Lobby: "Buscar rival" in the banner (featured mode `multiple-choice`) for registered users.
- Results page: ± change per player (green or red), only when the match was rated.
- Service `core/services/rating.service.ts`; models `core/models/rating.model.ts`.

**Tests**
- `Application.Tests/Ratings/EloCalculatorTests.cs` and `RatingServiceTests.cs` (they include matchmaking).
- `frontend/.../ranking.spec.ts`, plus an Elo test in `match-results.spec.ts`.

**Questions for the reviewer**
- Is it correct to rate a player who disconnected mid-match? Today they are rated with their final score.
- The overall rating is an unweighted average: is it easy to game by playing a single mode?
- Quick match also accepts rooms created manually, with any configuration (8 players, 60 s…). Should it filter only its own rooms?
- A quick-match room is public and visible in the lobby; anyone can join it manually outside the band.
- "Already in a room" only checks rooms of the same mode.
- There is no backfill of past matches, and no rating decay or seasons.
- Is the order applying ratings → `MatchEnded` → tournament advancement right?
- Does the static semaphore + EF `DbContext` per scope hold up under concurrent match endings?

### 3.2 Sign-in and registration

**Email + password** (pre-existing, adjusted)
- PBKDF2 via Identity's `PasswordHasher`.
- Registration now asks to confirm the password. The `passwordsMatch` group validator is frontend-only; the backend doesn't receive `confirmPassword`.
- Show/hide password toggle on login and registration.

**Provider discovery**
- `GET /api/auth/providers` returns `{ googleClientId, facebookAppId, phoneEnabled }`; it isn't rate-limited.
- Each method is off until configured. The frontend (`features/auth/social-login/`) shows only the enabled buttons.

**Google** (`Infrastructure/ExternalAuth/GoogleTokenVerifier.cs`)
- The frontend gets an ID token with Google Identity Services (SDK loaded dynamically) and sends it to `POST /api/auth/google`.
- The ID token is verified locally against Google's JWKS (cache of about 6 h): signature, issuer (`accounts.google.com` or `https://accounts.google.com`), audience = `Auth:Google:ClientId`, expiry.
- Not configured = 404; invalid token = 401.

**Facebook** (`FacebookTokenVerifier.cs`)
- `POST /api/auth/facebook` with the user access token.
- `debug_token` checks `app_id` and validity, then `/me` is called with `appsecret_proof`.

**Phone** (`Application/Auth/PhoneVerificationStore.cs`, `AuthService.PhoneStartAsync/PhoneVerifyAsync`, `Infrastructure/ExternalAuth/SmsSenders.cs`)
- `POST /api/auth/phone/start` returns 204 and sends a 6-digit code by SMS.
- `POST /api/auth/phone/verify` with `{ phoneNumber, code, displayName? }`. The name is required only when creating the account.
- Normalisation to E.164. A bare 10-digit number starting with 3 is taken as Colombian (+57).
- Codes are in memory (singleton) and hashed with SHA-256, constant-time comparison.
- Code lifetime 10 min; 5 wrong attempts burn the code; 60 s resend cooldown per number.
- **Fixed today:** the cooldown used to live on the code itself and was lost when the code was used or burned. That allowed "ask → 6 wrong tries → ask" with no limit (SMS flooding). Now the last send time is stored separately. Only a failed SMS send clears it. There are unit and integration tests for it.
- SMS sender `Sms:Provider`: `None` (default), `Simulated` (code to the log, only in `appsettings.Development.json`), `Twilio`.

**Shared rules**
- Accounts from Google, Facebook or phone have an empty `PasswordHash`, so password login always fails for them.
- If the provider gives no email, a synthetic one is used.
- **An email that already belongs to an account → 409, no auto-linking.** Registration doesn't verify email, so auto-linking would allow an account takeover by pre-registering someone else's email.
- Unique indexes on `GoogleSubject`, `FacebookId`, `PhoneNumber`.
- The whole `AuthController` is under the per-IP `auth` rate limit, except `providers`.

**Tests**
- `Application.Tests/Auth/AuthServiceExternalTests.cs`.
- `IntegrationTests/ExternalSignInTests.cs` (phone end to end with a captured SMS).
- `register.spec.ts` and the social-login specs.

**Questions for the reviewer**
- **Possible phone-number enumeration:** `phone/verify` with an unregistered number and no name returns 400 ("enter your name") before checking the code. A registered number returns 401. Does this reveal whether a number has an account, without the code?
- Is `auth` per IP enough against SMS bombing across many different numbers? There is no global daily limit or captcha.
- Codes are lost on restart, and the design doesn't work across more than one instance.
- CSP / supply chain: the Google and Facebook SDKs are injected at runtime.
- Phone normalisation and other countries.
- Email registration doesn't verify the address.

## 4. Existing features (in `main`; check for regressions)

- **Lobby** `/lobby` (Netflix style):
  - Banner for the featured mode (`FEATURED_GAME_MODE` in `lobby.ts`).
  - Rows: other games (open the create form with the mode preset), live matches to watch as a spectator, open rooms, tournaments.
  - A single create form (`CreateGameForm`) for Multiplayer, Tournament and Solitary; names are generated automatically.
- **Rooms and matches:**
  - REST to create and join, SignalR (`RoomHub`) for live play.
  - The server is the only authority over time, correctness and scoring. The correct answer is never sent before a question closes.
  - Countdown 5 s, reveal 5 s, answer window 10–60 s.
  - Auto-start when a room fills, or `StartNow` by the host.
  - Reconnection with `MatchResync`.
- **Game modes** (`IGameMode`): multiple choice (question bank), calculation, flash mental arithmetic (numbers sent by the server one at a time; adaptive difficulty only in Solitary), Simon memory, equations (symbolic comparison with exact rationals), audio transcription (deterministic scoring by edit distance, audio served only while its question is open).
- **Scoring:** 100 + a speed bonus up to 50. Strict ranking: score → correct answers → less time → join order.
- **Spectators** without an account, for public rooms; private rooms appear as 404 to non-members.
- **Chat** (registered users; profanity filter; per-user rate limit; reports are flagged only) and **reactions** (fixed set of emoji, ephemeral).
- **Mini-tournaments:** elimination brackets of normal rooms; top K advance; per-tournament lock for advancement.
- **Solo practice** without an account: creates a guest user with a JWT. Guests can't access anything shared (`RegisteredUser` policy). `GuestCleanupService` deletes them hourly.
- **Store** `/tienda`: sells the paid modes. Practicing any mode is free; hosting shared rooms or tournaments of a paid mode needs a purchase. Payments are `Simulated` by default, or Mercado Pago Checkout Pro with an HMAC-signed webhook, re-checked against the provider (the webhook alone never grants access).
- **Admin:** question bank (CRUD + import), transcription upload. Bank queries filter by question type.
- **Rate limiting:** token buckets for `auth` and `room-creation`; behind nginx, trust `X-Forwarded-For` only in Docker.
- Light/dark theme (no flash on load), header settings menu, es/en i18n.

**Earlier observations about Simon** (from the review of the candidate in a separate worktree; **check whether they apply to `main`**):
- The results page doesn't draw the correct Simon pattern.
- The 409 path for a late answer has no test.
- A theoretical race between `TryAdd` and the score `+=`.
- A disconnected or never-connected player stops the question from closing early.
- `Questions.Add` races with enumeration in flash Solitary.

## 5. What to deliver

1. Findings ordered by severity (critical / high / medium / low). For each: file:line, concrete reproduction scenario, impact (reproducible vs. hypothetical) and a minimal proposed fix.
2. Answers to the "Questions for the reviewer" in §3.1 and §3.2.
3. Results of running build, unit, integration and frontend tests, with exact numbers. Confirm that the list of databases is the same before and after.
4. Manual end-to-end check of the ranking (instructions below).

**Manual Elo check**
1. Use two windows, one of them incognito, signed in as two different accounts.
2. In both, click "Buscar rival" on the same free mode (multiple choice or calculation).
3. The first creates a 1v1 room; the second joins it and the match starts automatically.
4. At the end, check ±Δ in the results (≈ +20 / −20 when both start at 1200).
5. On `/ranking`, both appear in General and in that mode's tab, with "?".
6. Check in the database that `MatchPlayers.RatingBefore/After` and `PlayerRatings` match.
