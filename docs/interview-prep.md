# Interview Prep Guide — Caesars Poker Platform

### Senior & Principal C# / .NET Engineer Roles

---

## How to Use This Guide

Each section walks through a component of the platform and provides:

- **What it does** — the design decision and why it was made
- **How it works** — the key implementation detail
- **Likely interview questions** — with model answers drawn from the actual code

The same codebase is used for both levels; principal questions go deeper into trade-offs, scalability, and alternatives.

---

## 1. Overall Architecture

### Design

The platform is a microservices system with 7 independently deployable .NET services, a React/TypeScript frontend, and several infrastructure components.

```
Browser (React / SignalR)
    │
    ▼
Gateway :5000  (reverse proxy — routes /api/* and /hubs/*)
    ├── Auth        :5001  (ASP.NET Core Identity + JWT)
    ├── Game Engine :5002  (SignalR hub + relay endpoint)
    ├── Lobby       :5003  (table / seat management)
    ├── Player      :5004  (profiles + leaderboard)
    ├── Payment     :5005  (deposit / withdrawal)
    └── Simulation  :5006  (game state machines + bots)

Infrastructure
    PostgreSQL  — 4 databases (auth, lobby, player, payment)
    Redis       — sorted-set leaderboards + generic cache
    Kafka       — game.hand.completed topic
```

### Key architectural decisions

| Decision                                                                   | Reason                                                                                     |
| -------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------ |
| Game logic runs **inside** Simulation Worker, not in Game Engine API | Bots and human action share one `GameStateMachine`; no distributed coordination          |
| Game Engine API acts as a **relay + SignalR hub** only               | Separation of concerns; GE doesn't need to understand poker rules                          |
| `TableStateCache` (in-memory in GE API)                                  | Late-joining clients get a replay of current hand state without re-querying the simulation |
| Single SignalR instance with no Redis backplane                            | Single-instance deployment; avoids operational complexity for MVP                          |
| Kafka for hand completion                                                  | Decouples leaderboard/stats updates from the game hot path                                 |

### Senior questions

**Q: Why not keep the game state machine in the Game Engine API?**
A: Bots and humans need to share the same in-process state machine. Putting it in the Simulation Worker keeps everything in one process — the bot `ProcessBotActionAsync` tasks and human `ApplyHumanAction` calls operate on the same `GameStateMachine` instance with no IPC latency or distributed locking needed.

**Q: What's the purpose of the relay endpoint (`POST /api/games/internal/{id}/event`)?**
A: The Simulation Worker can't broadcast to SignalR clients directly (it has no hub reference). Instead it POSTs events to the Game Engine, which stores them in `TableStateCache` and fans out to all WebSocket connections in the `table:{id}` group. This keeps the SignalR hub isolated in one process.

### Principal questions

**Q: How would you scale the Game Engine API horizontally?**
A: Currently impossible without work — `TableStateCache` and `TableOrchestrator` are in-process singletons. Options: (1) sticky sessions with a load balancer keyed on `tableId`; (2) move `TableStateCache` to Redis (pub/sub for fan-out, sorted-set/hash for snapshot); (3) replace the relay pattern with a dedicated message bus (Kafka/RabbitMQ) so each GE instance consumes the same events. Option 2 is the lowest lift.

**Q: What failure modes exist between the Simulation Worker and Game Engine API?**
A: If the relay HTTP POST fails, the GE's `TableStateCache` and all connected clients miss the event. The simulation retries once (150 ms delay) but doesn't persist. Mitigation: use an outbox pattern — write events to a persistent store (Kafka or Postgres) first, then relay; at-least-once delivery with idempotent apply in the cache.

---

## 2. `GameStateMachine` — Poker Logic Core

### Design

`GameStateMachine` is a state machine (not a data class) with explicit `Status` transitions and a push-based event model.

```
Waiting → PreFlop → Flop → Turn → River → Showdown → Complete
```

State is entirely in-memory fields: `_deck`, `_holeCards`, `_communityCards`, `_seats`, `_streetBets`, `_actedThisRound`.

### Key implementation details

**`_actedThisRound: HashSet<Guid>`**
Pre-`_actedThisRound`, `IsRoundComplete()` checked only bet equality — a single post-flop check would immediately end the round because all `CurrentBet == 0`. Adding `_actedThisRound` requires every non-all-in active player to have explicitly acted before the round closes. It is cleared in `AdvanceStreet()` and on a raise (which re-opens action).

**Blind and street-bet accounting**
Blinds reduce `seat.Stack` and set `seat.CurrentBet` but do not add to `_streetBets`. Each `AdvanceStreet()` moves current bets into `_streetBets` and resets `seat.CurrentBet = 0`. `Showdown()` restores all accumulated bets from `_streetBets` before calling `PotCalculator`. This is the only way to reconstruct the full pot after multiple streets.

**`HandResult.NetAmount` semantics**
Instead of gross pot award, each result carries `NetAmount = award − own_contribution`. This eliminates a frontend lookup of a separate `contributions` dictionary (which had Guid case-sensitivity issues across the relay chain) and correctly reflects profit/loss in leaderboard updates.

**BB option (pre-flop special case)**
Pre-flop action starts at `GetNextActiveIndex(_bbIndex)` = UTG. Without `_actedThisRound`, the round could complete before BB exercises their raise option because all players' bets already equal `_currentBet`. `_actedThisRound` forces BB to act.

**`DealerSeat` in `GameStartedPayload`**
Uses `_seats[_dealerIndex].SeatNumber` (the seat's configured number) not `_dealerIndex` (array index). Without this fix, in a practice table where bots occupy seat numbers 4–5 and the user seat 1, the dealer index (0 or 1) would not match any seat number in the frontend's `occupiedNums` array, breaking the dealer button and blind labels.

### Senior questions

**Q: Walk through what happens when the last player folds.**
A: `ApplyAction(Fold)` sets `seat.IsFolded = true`. `AdvanceAction()` checks `ActiveSeats().Count() <= 1` first — if true it calls `AdvanceStreet()` immediately, bypassing `IsRoundComplete()`. `AdvanceStreet()` accumulates bets, then calls `Showdown()` because only one active player remains.

**Q: How do you prevent a stale auto-fold from firing on the wrong street?**
A: `ProcessBotActionAsync` starts a 30-second timer for each human `ActionRequired`. When it fires, it checks `machine.CurrentActionDeadline <= ar.TimeoutAt`. If the game has advanced to a new street, `_actionDeadline` is updated by `PublishActionRequired()` for the new street's first actor, so `CurrentActionDeadline > ar.TimeoutAt` and the fold is skipped.

**Q: How is the Fisher-Yates shuffle made cryptographically secure?**
A: `Deck.Shuffle()` uses `RandomNumberGenerator.GetInt32(0, i + 1)` (from `System.Security.Cryptography`) instead of `System.Random`. This provides uniform distribution and unpredictability — the chi-squared statistical test in `GameIntegrityStatisticalTests` verifies this against 10,000 shuffles.

### Principal questions

**Q: `GameStateMachine` is not thread-safe. How would you make it safe if multiple tasks could call `ApplyAction` concurrently?**
A: Options: (1) a `SemaphoreSlim(1,1)` lock around `ApplyAction` — simple but serialises all actions; (2) a dedicated single-threaded `Channel<ActionRequest>` / actor model so the state machine processes one action at a time without locks; (3) make the state machine immutable and use atomic compare-and-swap on a version counter, discarding stale actions. Option 2 is idiomatic in modern .NET for game loops.

**Q: How would you persist game state so a server restart can resume a hand?**
A: Snapshot pattern: before each state transition, serialise the full `GameStateMachine` to Redis (or Postgres JSONB) with a version number. On startup, `TableOrchestrator` rehydrates machines from snapshots and re-publishes the latest `ActionRequired`. The main challenge is re-subscribing `OnEvent` handlers (bots, relay) without double-firing past events — solved with a "rehydrated" flag that skips `OnEvent` during load.

---

## 3. Auth Service

### Design

ASP.NET Core Identity backed by PostgreSQL (`poker_auth`). JWT access tokens (8-hour expiry) + opaque refresh tokens (7-day expiry, stored hashed in DB).

### Key implementation details

**Token generation flow:**

1. `TokenService.GenerateAccessToken` — HS256 JWT with `sub`, `email`, `display_name`, `jti`, and role claims. Signed with `Jwt:Key` from configuration.
2. `CreateRefreshTokenAsync` — `RandomNumberGenerator.GetBytes(64)` converted to Base64 (96 chars), stored in `RefreshTokens` table with `ExpiresAt`.
3. Refresh invalidation — single-use: on each refresh call, the old token is deleted and a new one issued. This provides refresh token rotation.

**SignalR auth:**

```csharp
OnMessageReceived = ctx => {
    var token = ctx.Request.Query["access_token"];
    if (!string.IsNullOrEmpty(token) && ctx.HttpContext.Request.Path.StartsWithSegments("/hubs"))
        ctx.Token = token;
    return Task.CompletedTask;
};
```

WebSocket upgrades can't carry `Authorization` headers; the client passes the JWT as a query parameter, and this handler promotes it to the standard bearer token position before the JWT middleware validates it.

**Frontend auto-refresh:**
`getValidToken()` in `useTableHub.ts` checks `payload.exp * 1000 < Date.now() + 60_000` (token expires within 60s) and calls `POST /api/auth/refresh` before the SignalR `accessTokenFactory` returns. This avoids mid-session disconnects for long table sessions.

### Senior questions

**Q: Why use an opaque refresh token stored in the database rather than a JWT refresh token?**
A: JWTs are self-contained and cannot be revoked without a blocklist. Opaque tokens stored in DB can be instantly revoked on logout, compromised account, or password change with a single row delete. For a gambling platform, revocability is non-negotiable.

**Q: What's the security risk of passing the JWT as a query parameter for SignalR?**
A: Query parameters appear in server access logs, proxy logs, and browser history. Mitigations: use short-lived tokens (8h here); ensure TLS so the query string is encrypted in transit; consider a one-time upgrade token issued specifically for the WebSocket handshake.

### Principal questions

**Q: How would you implement role-based table access (e.g., VIP tables require a "VIP" role)?**
A: Add a `RequiredRole` column to `TableEntity`. In `LobbyController.JoinTable`, read the `ClaimTypes.Role` from the JWT and reject if the role doesn't match. The role is embedded in the JWT at login time by `TokenService` via `userManager.GetRolesAsync(user)`. No additional round-trips needed.

---

## 4. Lobby Service

### Design

PostgreSQL-backed seat management. All game event fan-out from lobby operations (player join/leave) goes through the Game Engine relay endpoint, keeping the Lobby purely concerned with seat assignment.

### Key implementation details

**Seat assignment with optimistic locking:**
`JoinTable` loads the table with all seats in one query (`Include(t => t.Seats)`), finds a free seat, updates it, and calls `SaveChangesAsync`. EF Core's optimistic concurrency (default for Postgres) will throw a `DbUpdateConcurrencyException` if two requests try to claim the same seat simultaneously — the second gets a 409.

**Practice table seat numbering:**
Bots occupy seat numbers 4–N (starting at 4) so they never collide with the user's lobby seat (always seat 1 for the creator, 2–3 for additional humans). This is critical because `PlayerJoined` cache entries are keyed by `seatNumber`; a collision would overwrite the user's seat with a bot's data.

**Auto-start for human-vs-human tables:**
When a join brings a non-practice table to 2+ occupied seats, `LobbyController` POSTs to the simulation's `start-practice?botCount=0` endpoint. `StartPracticeTableAsync` creates an empty machine; `RunTableLoopAsync` picks up human seats via `GetHumanSeatsAsync` before the first hand. The simulation's `if (_tables.ContainsKey(tableId)) return` prevents duplicate machines.

**Leave cleanup:**
`LeaveTable` sends `PlayerLeft` to the Game Engine relay (clears the seat in the frontend), then sends `DELETE /api/simulation/tables/{id}/player/{playerId}` to call `machine.LeaveSeat`. Mid-hand: sets `IsSittingOut = true` → `ActiveSeats()` drops to 1 → `AdvanceAction()` triggers `Showdown()` immediately. Between hands: the seat sync loop removes them before the next `StartHand`.

### Senior questions

**Q: What happens if the Game Engine relay call in `NotifyPlayerJoinedAsync` fails?**
A: The lobby returns `200 OK` to the client regardless (`_ = NotifyPlayerJoinedAsync(...)` is fire-and-forget). The client's own store update sets the seat state optimistically. The `TableStateCache` won't have the event but `GameStarted` at the next hand replaces seat state anyway. For production, this should use a transactional outbox.

**Q: How does the waitlist work?**
A: A `Waitlist` table tracks `PlayerId`, `TableId`, and `JoinedAt`. When a seat frees up (`LeaveTable`), the lobby could auto-seat the first waitlisted player. Currently the join logic doesn't auto-trigger from leave — this is a known gap; the lobby returns available seats on `GET /api/lobby/tables/{id}` which the frontend polls or reacts to via SignalR.

### Principal questions

**Q: This system holds seat state in both PostgreSQL (Lobby DB) and in-memory (GameStateMachine._seats). How do you keep them consistent?**
A: Currently via reconciliation: `RunTableLoopAsync` calls `GetHumanSeatsAsync` before each hand and calls `JoinSeat`/`LeaveSeat` to sync. The lobby is the source of truth for who is seated; the game machine is the runtime view. This means there's a window (during a hand) where the two can diverge — handled by `IsSittingOut` for mid-hand leaves. For a production system, the game machine's view should be derived from an event stream originating in the lobby, not polled.

---

## 5. Game Engine API — Hub & Relay

### Design

The GE API has two responsibilities:

1. **SignalR hub** — broadcast game events to connected browser clients
2. **Relay endpoint** — receive events from the Simulation Worker and fan them out

It owns no game logic and no persistent state beyond the in-memory `TableStateCache`.

### Key implementation details

**`TableStateCache` snapshot pattern:**
Stores a `TableSnapshot` per table in a `ConcurrentDictionary`. On `HandComplete`: clears `GameStarted`, `StreetAdvanced`, `ActionRequired`. On `GameStarted`: rebuilds the `Seats` dictionary from `payload.seats`. Each `PlayerJoined`/`PlayerLeft` incrementally updates `Seats`. `SendSnapshotAsync` replays `PlayerJoined` for all current seats first, then `GameStarted`/`StreetAdvanced`/`ActionRequired` — so a late joiner sees the current seat layout AND the mid-hand state.

**JWT auth for WebSocket:**
The hub is decorated `[Authorize]`; the `JwtBearerEvents.OnMessageReceived` handler in `Program.cs` extracts the token from the `access_token` query parameter for all paths starting with `/hubs`.

**`CardsDealt` — per-player private relay:**
Hole cards are sensitive. The simulation POSTs to `GET /api/games/internal/{tableId}/event/{playerId}?eventName=CardsDealt`, which broadcasts only to the specific player's SignalR connection ID rather than the entire table group. This requires the client's connection to be in a per-player group: `table:{tableId}:player:{playerId}`.

**80 ms relay delay for `ActionRequired`:**
`StreetAdvanced` and `ActionRequired` fire synchronously in the same `AdvanceStreet()` call. The relay is fire-and-forget async — without the delay, `ActionRequired` can reach the browser before `StreetAdvanced`, causing the browser to clear `actionRequired` to `null` when `StreetAdvanced` arrives. The 80 ms gap ensures ordering without a formal queue.

### Senior questions

**Q: Why not use a Redis backplane for SignalR to allow multiple GE instances?**
A: The relay pattern is the bottleneck: the simulation posts HTTP to a specific GE instance's URL. Even with a Redis backplane, all clients on other instances would receive the fan-out but the relay would only hit one. Fixing this requires the simulation to publish to a shared bus (Kafka/Redis pub-sub) that all GE instances consume. For MVP, single instance + no backplane is simpler and sufficient.

**Q: Explain the race condition the 80 ms delay solves and why it's a workaround.**
A: `AdvanceStreet()` fires `StreetAdvanced` then immediately calls `PublishActionRequired()` which fires `ActionRequired`. Both are relayed via fire-and-forget tasks. If `ActionRequired` is relayed first (smaller HTTP latency that round), the browser's `StreetAdvanced` handler later clears `actionRequired = null`, hiding the action buttons. The 80 ms delay is a heuristic — the proper fix is to relay events in a guaranteed-order single channel (e.g., Kafka partition per table, or a per-table `Channel<T>` within the simulation).

---

## 6. Simulation Worker

### Design

Runs all `GameStateMachine` instances in-process. For each table, `RunTableLoopAsync` runs a hand loop, bots decide actions via `ProcessBotActionAsync`, and all events are relayed to the Game Engine API.

### Key implementation details

**Bot decision model:**
`BotPlayer.DecideActionAsync` is a pure function: given valid actions, pot odds, and a `handStrength` (random double for MVP), it applies a simple strategy table (call with >X pot odds, raise with strong hands). The `ActionDelayMinMs/MaxMs` per profile (100–2500 ms) is scaled by `speedMultiplier` for simulation mode.

**`ProcessBotActionAsync` for humans:**
When `ActionRequired` is for a human, the method waits until `ar.TimeoutAt` then checks `machine.CurrentActionDeadline <= ar.TimeoutAt`. If the deadline has advanced (new street started), the fold is stale and skipped. This prevents auto-folding the user on later streets when the pre-flop timer fires late.

**`_actedThisRound` and BB option (simulation consistency):**
Without `_actedThisRound`, the flop's first bot check would cause `IsRoundComplete() = true` immediately (all `CurrentBet == 0`), ending the flop before the other players acted. The fix tracks who has voluntarily acted this round; a raise clears the set (re-opening action).

**Play mode vs Simulation mode:**
`SimulationConfig.PlayMode = true` skips `SetupTablesAsync` entirely. Only practice tables (created on demand) and human-vs-human tables (auto-started on second seat join) get game machines. This prevents bots from flooding real-money tables in production.

**`RunTableLoopAsync` resilience:**
Before calling `StartHand`, the loop counts `activePlayers.Count`. If < 2, it sleeps 5 seconds and retries. This prevents an infinite `InvalidOperationException` loop when a player leaves between hands. When the second player joins, `JoinSeat` is called in the same loop iteration, and the hand starts cleanly.

### Senior questions

**Q: How do bots and humans share the same `GameStateMachine` without race conditions?**
A: Bot actions are fire-and-forget async tasks; human actions arrive via HTTP. Both call `machine.ApplyAction(playerId, action, amount)`. The `NotYourTurn` check (`_seats[_actionIndex].PlayerId != playerId`) is the first guard — only one player is the action player at any time. However, `ApplyAction` itself is not locked, so true concurrent calls could corrupt `_actedThisRound` or `_streetBets`. In practice, bot random delays (100–2500 ms) make concurrent calls rare, but a production system would need a lock or actor model.

**Q: How is the leaderboard updated from hand results?**
A: `UpdateLeaderboardAsync` is called per `HandComplete` event inside the simulation. It calls `RedisLeaderboard.IncrementScoreAsync` with `result.NetAmount` (net profit — positive for winners, negative for losers). `WinRateBb100` uses a running weighted average: `(prev * (hands-1) + bb100) / hands`. This is an approximation; a true time-series store would be more accurate.

### Principal questions

**Q: How would you remove the 10-second inter-hand delay while still giving the browser time to show the win result?**
A: Use an event-driven approach: the browser sends a `ReadyForNextHand` message over SignalR once the win overlay dismissal animation completes (or after N seconds). The simulation waits for all human players in the table to send this signal (or times out after 15 s). This decouples the delay from a fixed wall-clock value, works at any speed multiplier, and lets the client control UX timing.

**Q: The simulation calls `httpFactory.CreateClient().PostAsync(...)` with no retry policy. What would you do instead?**
A: Use Polly (now built into `IHttpClientFactory` via `AddStandardResilienceHandler` in .NET 8+): exponential backoff with jitter for transient HTTP failures, circuit breaker to avoid hammering a down GE, and fallback to a local event queue. For the relay specifically, the right long-term answer is replacing HTTP calls with a Kafka producer — the relay becomes a consumer in the GE API and gains durability + ordering guarantees.

---

## 7. Payment Service

### Design

Provider-abstracted payment processing with an `IPaymentProvider` interface. Three simulated providers (card, bank, wallet) with different success rates and latencies. Daily deposit limit enforced in the application layer.

### Key implementation details

**`IPaymentProvider` strategy pattern:**

```csharp
interface IPaymentProvider {
    string ProviderName { get; }
    Task<PaymentResult> ChargeAsync(ChargeRequest req);
    Task<PaymentResult> RefundAsync(string providerRef, long amount);
    Task<BalanceCheckResult> CheckBalanceAsync(string accountRef);
}
```

The controller resolves the correct provider by matching `req.Provider` string against `IEnumerable<IPaymentProvider>` registered in DI. No switch statements — open/closed principle.

**Daily limit:**
`AccountEntity.DailyDepositTotal` and `DailyResetAt` track rolling 24-hour limits. No cron job: `CheckAndResetDailyLimit()` is called inline on each deposit and resets the counter if `DailyResetAt < UtcNow`.

**Luhn check:**
`SimulatedCardProvider.PassesLuhn(cardNumber)` runs the standard algorithm. Cards failing Luhn return `PaymentResult { Success = false, Error = "Invalid card number" }` without calling the provider.

### Senior questions

**Q: How would you add a real Stripe provider without touching the controller?**
A: Implement `IPaymentProvider` in a new `StripePaymentProvider` class, register it in DI, and deploy. The controller's provider resolution by name requires the client to pass `"Stripe"` as the provider. No controller changes.

---

## 8. Player Service

### Design

Stateless REST API over `poker_player` PostgreSQL. Redis sorted sets for leaderboards. Kafka consumer for async stats updates.

### Key implementation details

**`HandCompletedConsumer` — Kafka consumer group:**
Group id `player-stats-updater` with `EnableAutoCommit = false`. Commits only after all results for a hand are persisted to both PostgreSQL and Redis. Guarantees at-least-once delivery — a crash before commit causes a replay on restart. Stats updates must be idempotent (or idempotency keys stored) to handle replays.

**WinRateBb100 rolling average:**

```csharp
double bb100 = ((double)result.NetAmount / hcp.BigBlind) * 100.0;
double rate  = ((prev * (hands - 1)) + bb100) / hands;
await _leaderboard!.UpdateScoreAsync(LeaderboardMetric.WinRateBb100.ToString(), id, rate);
```

Running weighted average. `prev` is the current Redis score. This avoids storing individual hand results but introduces precision loss with very large `hands` values.

**Auto-create on first GET `/api/players/me`:**
No registration endpoint. The JWT `display_name` claim is used to seed the player record. This means Auth and Player share the same user identifier (Guid) but have independent databases — loose coupling.

### Senior questions

**Q: The Kafka consumer uses `AutoOffsetReset.Earliest`. What does this mean and what are the implications?**
A: If no committed offset exists for the group (first run, or after the group is deleted), the consumer starts from the earliest available message in the partition. This means all historical hands are replayed and stats are recomputed from scratch. This is intentional — it makes the stats pipeline self-healing after a data loss event.

**Q: What's wrong with the rolling WinRateBb100 average approach?**
A: It's not idempotent — replaying the same hand twice inflates `hands` and updates the average incorrectly. A production implementation would store a `HandId` set (Redis SSET) and check membership before processing. Alternatively, store raw `(netAmount, bigBlind)` pairs in a time-series store (InfluxDB, TimescaleDB) and compute rates as aggregate queries.

---

## 9. Frontend Architecture (React / TypeScript / Zustand)

### Design

Single-page application built with Vite + React 19. Global state via Zustand (`tableStore`, `authStore`). SignalR connection managed per table page via `useTableHub` hook. API calls via Axios in `api/client.ts`.

---

### Real-time update pipeline (SignalR)

#### Connection lifecycle — `useTableHub.ts`

```
Browser mounts PokerTable
    │
    ├── new HubConnectionBuilder()
    │       .withUrl('/hubs/table', { accessTokenFactory: getValidToken })
    │       .withAutomaticReconnect([1000, 2000, 4000, 8000, 16000, 30000])
    │       .build()
    │
    ├── Register handlers for every event name
    │   events.forEach(e => connection.on(e, payload => updateFromEvent(e, payload)))
    │
    ├── connection.start()
    │       → browser sends WebSocket upgrade to /hubs/table?access_token=<jwt>
    │       → Gateway proxies to Game Engine :5002
    │       → JWT is extracted from query param (JwtBearerEvents.OnMessageReceived)
    │       → Hub [Authorize] attribute validates it
    │
    ├── connection.invoke('JoinTable', tableId)
    │       → Hub adds connection to SignalR group "table:{tableId}"
    │       → Hub calls SendSnapshotAsync (replay of current state)
    │
    └── onreconnected: re-invoke 'JoinTable' (re-enters the group, re-replays snapshot)
```

**JWT for WebSocket:**  
HTTP headers cannot be set on a WebSocket upgrade; the client passes `access_token` as a query parameter. The backend's `JwtBearerEvents.OnMessageReceived` handler promotes it to the standard bearer position before the JWT middleware validates it.

**Token auto-refresh before connect:**  
`getValidToken()` is an async function passed to `accessTokenFactory`. It inspects `payload.exp * 1000 < Date.now() + 60_000` — if the token expires within 60 seconds it calls `POST /api/auth/refresh` first. This prevents mid-session token expiry from disconnecting the WebSocket (the factory is called on every reconnect).

**Automatic reconnect:**  
`withAutomaticReconnect([1000, 2000, 4000, 8000, 16000, 30000])` retries with exponential-ish backoff. Each reconnect calls `onreconnected`, which re-invokes `JoinTable` to re-enter the SignalR group and receive a fresh state snapshot — so the browser recovers correctly from temporary network drops.

---

#### Event flow from server to browser

```
GameStateMachine.OnEvent fires (in Simulation Worker process)
    │
    ▼
RelayEventAsync (Simulation Worker)
    ├── Serialise payload with JsonNamingPolicy.CamelCase
    ├── [ActionRequired only] await Task.Delay(80)   ← ordering fix
    └── POST http://localhost:5002/api/games/internal/{tableId}/event?eventName={name}
            │
            ▼
        GameController.RelayEvent (Game Engine API)
            ├── TableStateCache.Update(tableId, eventName, payload)   ← persists snapshot
            └── hub.Clients.Group("table:{tableId}").SendAsync(eventName, payload)
                        │
                        ▼
                    SignalR WebSocket frames → all connected browsers
                            │
                            ▼
                        connection.on(eventName, payload => updateFromEvent(eventName, payload))
                                │
                                ▼
                            tableStore.updateFromEvent(event, payload)
                                │
                                └── Zustand set() → React re-render
```

**`CardsDealt` is different:**  
Hole cards are private — they go to `POST /api/games/internal/{tableId}/event/{playerId}?eventName=CardsDealt`, which broadcasts only to the connection(s) in the per-player group `table:{tableId}:player:{playerId}`. Every other event goes to the full table group.

---

#### `tableStore.updateFromEvent` — event-to-state mapping

All 10+ event types are handled in a single `switch` statement. The design is intentional: one place to reason about how server events mutate client state.

| Event | Key state changes |
|---|---|
| `GameStarted` | Merge seat data into existing array (preserves visual positions), reset `communityCards`, `seatActions`, `pot` from blinds |
| `CardsDealt` | Set `myCards` (overwrites previous hand's cards) |
| `HoleCardsDealt` | *(internal — not forwarded to browser directly)* |
| `StreetAdvanced` | Update `communityCards`, set `status`, clear `actionRequired` |
| `ActionRequired` | Set `actionRequired` payload, set `activePlayerId` |
| `PlayerActed` | Update `seatActions`, update `pot`, clear `actionRequired` only if it matches the acting player |
| `HandComplete` | Set `status = Complete`, update `seats.stack` from `finalStacks`, set `showdownHands` cards, set `lastResults`, schedule `nextHandAt` |
| `PlayerJoined` | Update the matching seat's `playerId`, `displayName`, `stack` |
| `PlayerLeft` | Clear the matching seat's `playerId`, `displayName`, `stack` |

**Why clear `actionRequired` only when it matches the acting player?**  
If `ActionRequired` for player B arrives before `PlayerActed` for player A (a rare network reorder), clearing indiscriminately would hide B's buttons. The guard `s.actionRequired?.playerId === payload.playerId` prevents this.

---

#### Late-join snapshot replay

When a user opens a table that is mid-hand, `SendSnapshotAsync` replays state in this order:

```
1. PlayerJoined × N   ← all currently seated players (from snap.Seats)
2. GameStarted        ← current hand number, dealer, stacks (if hand in progress)
3. StreetAdvanced     ← flop/turn/river community cards (if past pre-flop)
4. ActionRequired     ← whose turn it is and what actions are available
```

Each is applied by the same `updateFromEvent` switch, so the browser ends up in exactly the same state as a browser that has been connected from the start.

**`HandComplete` clears `StreetAdvanced`** in the cache, so a user joining *between* hands never sees stale community cards from the previous hand.

---

### Key implementation details

**`tableStore.updateFromEvent` as the single event handler:**
All SignalR events are routed through one switch/case in `updateFromEvent`. This makes event processing deterministic and testable. Each case mutates only the relevant slice of state.

**`GameStarted` merging strategy:**
Instead of replacing the entire `seats` array (which would rearrange visual positions), `GameStarted` merges data into the existing array: `s.seats.map(seat => { const gs = payload.seats.find(g => g.seatNumber === seat.seatNumber); return { ...seat, ...(gs ? { ...gs } : {}) }; })`. This keeps the user at the same visual position throughout the session.

**`myCards` persistence across streets:**
`myCards` is not cleared in `HandComplete` — it persists until the next `CardsDealt` overwrites it. This keeps the user's hole cards visible through the win result display and inter-hand countdown.

**React Query cache invalidation on leave:**
`queryClient.removeQueries({ queryKey: ['table', id] })` is called in `leaveTable()`. This deletes the cached table data so that re-entry fetches fresh data, preventing the stale cache from auto-setting the user to player mode (bypassing the buy-in dialog) on their first re-visit.

### Senior questions

**Q: Why use Zustand instead of Redux or React Context?**
A: Zustand is minimal, doesn't require a provider tree, and allows direct store reads without re-render subscriptions that don't match. For a game table, only specific components (the seat with the active timer, the betting controls) need to re-render on each `ActionRequired` — Zustand's selector-based subscription avoids cascading re-renders that Context would cause for the whole table component tree.

**Q: Explain the race condition the 80 ms relay delay prevents from the frontend's perspective.**
A: `StreetAdvanced` handler sets `actionRequired: null`. Without the delay, `ActionRequired` can arrive first (setting the new street's action), then `StreetAdvanced` arrives and clears it. The user sees the action buttons flash and disappear. With the 80 ms gap, `StreetAdvanced` always arrives first, correctly clearing the stale action, and `ActionRequired` then sets the fresh one.

**Q: What happens when the SignalR connection drops mid-hand and reconnects?**
A: `withAutomaticReconnect` retries. On each successful reconnect, `onreconnected` calls `JoinTable` again. The hub re-adds the connection to the table group and calls `SendSnapshotAsync`, which replays `PlayerJoined`, `GameStarted`, `StreetAdvanced`, and `ActionRequired` from the cache. The browser rebuilds its full state from the snapshot, as if it had just joined. Any events missed during the disconnect that caused state transitions (e.g., a street advancing) are covered by the snapshot replay.

**Q: How does the frontend know whose turn it is to act?**
A: The `ActionRequired` event payload contains `playerId`. The `useTableStore` sets `actionRequired = payload`. In `PokerTable.tsx`, `isMyTurn = !!actionRequired && actionRequired.playerId.toLowerCase() === userId.toLowerCase()`. `BettingControls` renders only when `isMyTurn` is true. All other clients see the same `ActionRequired` event but their `userId` doesn't match, so they see "Waiting for your turn…" instead.

### Principal questions

**Q: `tableStore` uses a large flat state object. How would you refactor it for a production-scale table with 9 players and multiple side pots?**
A: Normalise by extracting `seats`, `pots`, and `actions` into separate sub-stores or slices. Use `useShallow` from Zustand to prevent re-renders when unrelated slices change. For side pots, replace the single `pot: number` with `pots: SidePot[]` already defined in the interface but not fully utilised. The `contributions` and `finalStacks` maps should be derived computations rather than stored separately.

**Q: The 80 ms delay is a heuristic. How would you eliminate it properly?**
A: Publish events to a per-table Kafka partition (key = `tableId`). The partition guarantees ordering. The Game Engine API consumes the partition and broadcasts in consumption order — `StreetAdvanced` always precedes `ActionRequired` because they were produced in that order. Alternatively, within the Simulation Worker, use a per-table `Channel<GameEvent>` (bounded, single-reader) and always flush the channel before returning from `AdvanceStreet`; the relay task processes events in FIFO order with no arbitrary delay needed.

---

## 10. Testing Strategy

### Unit tests (60 tests in `PokerPlatform.GameEngine.Tests`)

| Test class                        | Coverage                                                                                  |
| --------------------------------- | ----------------------------------------------------------------------------------------- |
| `GameStateMachineTests`         | BB option, pre-flop action order, post-flop both players act, fold-to-one                 |
| `HandEvaluatorTests`            | All 9 hand ranks, 7-card best-5 selection, tie-breaking                                   |
| `GameIntegrityStatisticalTests` | 1,000 full hands — chip conservation, deck fairness (chi-squared), no duplicate shuffles |
| `EdgeCaseTests`                 | 9-way all-in, split pot odd cent, 1-chip stack, min/max raise validation                  |
| `GameControllerTests`           | HTTP layer with `FakeHttpMessageHandler`, `TableOrchestrator` count                   |

**Chip conservation property test:**

```csharp
long before = seats.Sum(s => s.Stack);
// ... run N hands ...
long after = machine.AllSeatsSnapshot().Sum(s => s.Stack);
Assert.Equal(before, after);
```

### Senior questions

**Q: How would you test `ProcessBotActionAsync` for the stale fold scenario?**
A: Inject a fake `DateTimeOffset` provider so you can control `UtcNow`. Start a hand, advance the street, then fire the pre-flop timer by setting `UtcNow > ar.TimeoutAt`. Assert that `ApplyAction` was not called (stale fold skipped). Alternatively, use `TaskCompletionSource` to control the timer completion in tests.

### Principal questions

**Q: What's missing from the current test suite for a production gambling platform?**
A: (1) Integration tests hitting real Postgres/Redis (use Testcontainers); (2) property-based tests for `PotCalculator` (Arbitrary inputs, assert total chips in = total chips out); (3) load tests for `RunTableLoopAsync` at 100× speed with 50 concurrent tables; (4) security tests: JWT forgery, replay attack on refresh tokens, SQL injection via `DisplayName`; (5) chaos tests: kill Kafka mid-hand, kill Redis during leaderboard update.

---

## 11. Operational Concerns

### Observability stack

| Component                      | Purpose                                                                                           |
| ------------------------------ | ------------------------------------------------------------------------------------------------- |
| Prometheus + blackbox exporter | Probes `/health/live` on each service; records `probe_success` and `probe_duration_seconds` |
| Grafana `:3001`              | Dashboards for service health and simulation metrics                                              |
| Jaeger `:16686`              | Distributed tracing (OTLP not wired; ready for `AddOpenTelemetry()`)                            |
| Kafka UI `:8090`             | Consumer group lag, topic inspection                                                              |

**Gap:** The .NET services don't expose a Prometheus `/metrics` endpoint. Adding `OpenTelemetry.Exporter.Prometheus.AspNetCore` and `app.UseOpenTelemetryPrometheusScrapingEndpoint()` to each `Program.cs` would enable CPU, memory, GC pause, and HTTP request rate metrics.

### Principal questions

**Q: How would you detect and alert on a game machine that has been stuck for 10+ minutes?**
A: Expose a `/api/simulation/metrics` endpoint that includes per-table `LastHandCompletedAt`. A Prometheus recording rule `time() - last_hand_completed_at > 600` would fire an alert. Alternatively, `RunTableLoopAsync` could expose a health probe that marks the service unhealthy if any table exceeds a configurable idle threshold.

**Q: What would a production deployment look like for this system?**
A: Kubernetes: each service as a Deployment with `readinessProbe` on `/health/live`. PostgreSQL as a managed service (AWS RDS / Azure Database). Redis Cluster for HA leaderboard. Kafka with 3-broker replication. The Simulation Worker and Game Engine API are co-located (or at least sticky-routed) because of the in-process state coupling. Secret management via Vault (already in the docker-compose). CI: automated `dotnet test` + container image build on every PR. CD: Helm chart with rolling deployment, automated smoke test against `/health/live`.

---

## 12. Technology Choices — Rationale & Alternatives

Each table shows the technology used, why it was chosen, and its trade-offs against the most common alternatives.

---

### 12.1 SignalR (ASP.NET Core)

**Used for:** Pushing game events (ActionRequired, StreetAdvanced, PlayerActed, etc.) to browser clients in real time.

| Technology | Transport | Pros | Cons |
|---|---|---|---|
| **SignalR** ✓ | WebSocket (falls back to Server-Sent Events / long-poll) | First-class .NET integration; hub model maps cleanly to table groups; automatic fallback; built-in JWT auth via `accessTokenFactory` | Single-instance only without Redis backplane; not suitable for binary game state sync at high frequency |
| **Raw WebSocket** | WebSocket | Full protocol control; lower overhead than SignalR envelope | No group management, no fallback, reconnect must be hand-rolled |
| **Server-Sent Events (SSE)** | HTTP/1.1 unidirectional | Simple; works through most proxies without upgrade; no library needed | Server→client only; client actions still need REST; no multiplexing per connection |
| **gRPC streaming** | HTTP/2 bidirectional | Strongly typed (Protobuf); low overhead; bidirectional streaming | Poor browser support (needs gRPC-Web proxy); complex client library; harder to debug |
| **Socket.IO** | WebSocket + polling | Dominant in Node.js ecosystem; rooms built in | Node.js only server-side; would require a separate process or sidecar |

**Why SignalR here:** The backend is 100% .NET, the hub group abstraction maps directly to `table:{id}` broadcast groups, and fallback transports let it work through corporate proxies. The in-process singleton constraint (no Redis backplane) is acceptable for a single-instance MVP.

---

### 12.2 Kafka (Apache Kafka 4.0 KRaft)

**Used for:** Publishing `game.hand.completed` events that the Player service consumes to update stats and leaderboards.

| Technology | Model | Pros | Cons |
|---|---|---|---|
| **Kafka** ✓ | Partitioned log, durable, consumer groups | Durable replay; at-least-once delivery; consumer group offset tracking makes stats pipeline restartable from scratch; high throughput | Operational complexity; requires separate broker cluster; overkill for low message rates |
| **RabbitMQ** | Broker-based queue, AMQP | Simpler ops; push-based delivery; flexible routing (exchanges, bindings) | Messages deleted after ack (no replay); redelivery on crash needs dead-letter queue config |
| **Azure Service Bus / AWS SQS** | Managed queue/topic | Zero ops; built-in dead-letter; ordering per session | Cloud vendor lock-in; latency higher than local; cost at scale |
| **In-process `Channel<T>`** | In-memory queue | Zero latency; zero ops | Lost on process restart; no cross-service delivery |
| **Direct HTTP call** | Synchronous | Simplest; no middleware | Tight coupling; backpressure blocks game hot path; stats update is on the critical path |

**Why Kafka here:** The `AutoOffsetReset.Earliest` + `EnableAutoCommit = false` pattern lets the stats consumer replay all historical hands on restart — a self-healing mechanism for data loss events. Durable log storage is a correctness requirement for a gambling platform.

---

### 12.3 Redis

**Used for:** Leaderboard sorted sets and generic key-value cache.

| Technology | Data structure | Pros | Cons |
|---|---|---|---|
| **Redis** ✓ | In-memory, sorted sets, strings, hashes | O(log N) rank queries via `ZRANK`; `ZINCRBY` is atomic; sub-millisecond reads; sorted-set semantics match leaderboard exactly | In-memory only (data lost on restart without AOF/RDB); not suited for complex relational queries |
| **PostgreSQL** | Relational | Durable; SQL aggregates for ranking (`RANK() OVER`) | Much slower for top-N queries on write-heavy leaderboards; requires periodic materialised view refresh |
| **DynamoDB / Cosmos DB** | NoSQL document/key-value | Managed; global distribution; auto-scaling | Leaderboard requires complex secondary index design; sorted-set semantics not native |
| **Memcached** | In-memory key-value | Faster than Redis for simple get/set | No sorted sets; no atomic increment; no Lua scripting |

**Why Redis here:** `ZRANGEBYSCORE` / `ZINCRBY` are native O(log N) operations that match the leaderboard use case exactly. The Simulation Worker also calls `RedisLeaderboard` directly after each hand without a Kafka round-trip, enabling near-real-time rank updates.

---

### 12.4 PostgreSQL

**Used for:** Persistent storage for Auth (`poker_auth`), Lobby (`poker_lobby`), Player profiles (`poker_player`), and Payment (`poker_payment`) — four independent databases, one per service.

| Technology | Type | Pros | Cons |
|---|---|---|---|
| **PostgreSQL** ✓ | Relational RDBMS | ACID transactions; EF Core first-class support; JSONB for schemaless columns; row-level security available | Vertical scaling only without Citus/partitioning; write contention on hot tables (e.g., seat assignment) |
| **Microsoft SQL Server** | Relational RDBMS | Deep EF Core integration; Azure-native | License cost; Linux support improving but historically weaker |
| **MySQL / MariaDB** | Relational RDBMS | Wide hosting support; familiar | Weaker window function support; different EF Core provider semantics |
| **MongoDB** | Document store | Schema flexibility; horizontal scale | No native joins; transactions added later (less mature); EF Core support via MongoDB EF provider is limited |
| **SQLite** | Embedded | Zero ops for dev/test | Not suitable for concurrent multi-process writes; no connection pooling |

**Why four separate databases:** Each service owns its schema and can evolve independently. A lobby schema migration never risks a player stats regression. The downside is no cross-service joins — the Player service resolves display names by joining its own `Players` table against Redis member IDs, not by querying the Auth database.

---

### 12.5 ASP.NET Core Identity

**Used for:** User registration, password hashing, and role management in the Auth service.

| Technology | Pros | Cons |
|---|---|---|
| **ASP.NET Core Identity** ✓ | Built-in; EF Core integration; `UserManager<T>` abstracts password hashing (BCrypt/Argon2 depending on version); roles, claims, and two-factor built in | Heavy for simple use cases; generates many EF migrations; `ApplicationUser` inheritance is rigid |
| **Custom user table + BCrypt.Net** | Minimal; full control | Re-implementing password hashing, lockout, and claim generation is error-prone |
| **Auth0 / Okta / Azure AD B2C** | Managed IdP; OAuth2/OIDC flows; social login | External dependency; latency per auth call; cost at scale; less control over token claims |
| **OpenIddict** | OpenID Connect server on top of EF Core | Standards-based; more flexible than Identity alone | More moving parts; requires OIDC client configuration |

**Why ASP.NET Core Identity:** The platform needs full control over user data (gambling regulations require data residency), custom JWT claims (`display_name`, roles), and an on-premises deployment. Identity + EF Core satisfies all three with minimal code.

---

### 12.6 Entity Framework Core

**Used for:** ORM for all four PostgreSQL databases.

| Technology | Pros | Cons |
|---|---|---|
| **EF Core** ✓ | LINQ queries; migrations; change tracking; `Include()` for eager loading; works with Postgres via Npgsql | N+1 query risk; migration conflicts in teams; change tracker overhead for high-volume writes |
| **Dapper** | Raw SQL control; minimal overhead; great for complex queries | No migrations; no change tracking; more boilerplate for CRUD | 
| **NHibernate** | Mature; session factory; lazy loading | Steeper learning curve; heavier than EF Core; smaller community now |
| **Raw ADO.NET** | Maximum performance and control | Entirely hand-written SQL; no migration tooling |

**When EF Core is a liability in this codebase:** `LobbyController.JoinTable` loads a table with all seats via `Include(t => t.Seats)`. Under high concurrency this loads the full seat list on every join request. Dapper with a targeted `SELECT` + optimistic concurrency token would be faster. EF Core is the right default for CRUD-heavy services (Player, Payment) but overkill for the Lobby's hot paths.

---

### 12.7 xUnit + Moq + FluentAssertions

**Used for:** 60 unit tests in `PokerPlatform.GameEngine.Tests`.

| Technology | Pros | Cons |
|---|---|---|
| **xUnit** ✓ | Parallelism by default; `[Theory]` + `[InlineData]` for data-driven tests; no `[Setup]`/`[TearDown]` (constructors); strongly favoured by ASP.NET Core team | Minor: no built-in parameterised test name formatting |
| **NUnit** | Established; `[TestCase]`; rich constraints | Less idiomatic for async tests; `[Setup]` global state can cause test pollution |
| **MSTest** | Microsoft-native; Visual Studio integration | Slowest of the three; least modern API |
| **Moq** ✓ | Simple mock setup; `Mock.Of<T>()`; `Verify()` | Reflection-based; slower compile-time feedback; `Moq.Strict` mode helps but verbose |
| **NSubstitute** | More readable `Arg.Any<T>()` syntax | Less familiar in .NET ecosystem |
| **FluentAssertions** ✓ | Readable: `.Should().Be()`, `.Should().ContainKey()` | Additional NuGet dependency |

---

### 12.8 Zustand (Frontend State)

**Used for:** Global client state — `tableStore` (all table/game state), `authStore` (JWT + user identity).

| Technology | Model | Pros | Cons |
|---|---|---|---|
| **Zustand** ✓ | Minimal flux; direct mutation via `set()` | No provider boilerplate; selector-based subscription prevents unnecessary re-renders; action and state co-located; easy to call outside React (e.g., from SignalR handler) | Small ecosystem; devtools extension less polished than Redux |
| **Redux Toolkit** | Flux with immer; slices | Excellent devtools; predictable; large ecosystem; time-travel debugging | Verbose even with RTK; `createSlice` + `createAsyncThunk` add ceremony for simple cases |
| **React Context + useReducer** | Built-in React | Zero dependencies | Context re-renders every consumer on any change; must memoize carefully; not suitable for high-frequency updates (game events) |
| **Jotai / Recoil** | Atomic; fine-grained reactivity | Atom-level subscriptions avoid re-renders | Atomic model is harder to reason about for a large interconnected game state object |
| **MobX** | Observable/reactive | Auto-tracking; minimal boilerplate | Implicit reactivity can hide bugs; decorators still not standard |

**Why Zustand here:** `updateFromEvent` is called from a SignalR callback (outside React). Zustand's `useTableStore.getState().updateFromEvent(...)` and `useTableStore.setState(...)` work without a React context. Redux would require dispatching to a store outside the Provider, which is possible but awkward.

---

### 12.9 TanStack Query (React Query)

**Used for:** Fetching lobby table data (`GET /api/lobby/tables/{id}`) with caching, background revalidation, and cache invalidation on leave.

| Technology | Pros | Cons |
|---|---|---|
| **TanStack Query** ✓ | Declarative fetching; automatic background revalidation; `staleTime` / `gcTime` control; `invalidateQueries` / `removeQueries` for precise cache control; loading/error states built in | Adds 13 KB (gzipped); abstraction can hide raw `fetch` behavior |
| **SWR** | Similar feature set; smaller; Vercel-backed | Less control over mutation flow; `mutate()` less flexible than TQ's `invalidateQueries` |
| **Redux RTK Query** | Integrated with Redux; auto-generated hooks from endpoint definitions | Only worthwhile if already using Redux; overkill otherwise |
| **Axios + useEffect** | Full manual control; familiar | Boilerplate for loading/error/caching states; easy to introduce stale-closure bugs |
| **Raw `fetch` + SWR** | Minimal dependencies | Same trade-offs as SWR |

**Cache invalidation bug this project fixed:** After leaving a table, the stale TanStack Query cache showed the user as still seated. On re-entry, the `useEffect` auto-set mode to `'player'`, bypassing the buy-in dialog. The fix: `queryClient.removeQueries({ queryKey: ['table', id] })` in `leaveTable()`. `staleTime: 0` alone doesn't prevent this — TanStack Query can still serve cached data while revalidating in the background.

---

### 12.10 Vite (Frontend Build Tool)

**Used for:** Development server with HMR, production bundling, TypeScript transpilation.

| Technology | Pros | Cons |
|---|---|---|
| **Vite** ✓ | ESM-native dev server (sub-50ms HMR); `esbuild` for pre-bundling; Rollup for production; TypeScript out of the box; `vite.config.ts` proxy for WSL2 networking | Less mature plugin ecosystem than webpack; full type-checking requires separate `tsc` run |
| **Create React App (webpack)** | Zero-config; established; well-documented | Slow HMR (500ms+); deprecated in favour of framework-specific tools |
| **Next.js** | SSR/SSG; file-based routing; edge functions | Full framework overhead; SSR not needed for a table game that requires real-time WS state |
| **webpack 5 (manual)** | Maximum configurability | Steep config learning curve; slow cold start |
| **Parcel** | Zero config | Less control; smaller ecosystem |

---

## 13. Concurrent Seat Assignment — Race Condition Analysis

### How `JoinTable` works today

```csharp
// 1. Load table + all seats in one query
var table = await db.Tables.Include(t => t.Seats).FirstOrDefaultAsync(t => t.Id == id);

// 2. Find the first free seat
var freeSeat = table.Seats.FirstOrDefault(s => s.PlayerId == null);

// 3. Claim it
freeSeat.PlayerId = playerId;
await db.SaveChangesAsync();
```

Steps 2 and 3 are **not atomic**. EF Core's default `SaveChangesAsync` issues an `UPDATE ... WHERE Id = @id` with no row-version guard. It does not check whether `PlayerId` is still `NULL` at the time of the update.

### The race condition

```
Time  Request A (Player 1)         Request B (Player 2)
 T0   SELECT seats → seat #3 free  SELECT seats → seat #3 free
 T1   freeSeat = seat #3            freeSeat = seat #3
 T2   UPDATE seat SET PlayerId=P1   UPDATE seat SET PlayerId=P2
 T3   SaveChanges → OK              SaveChanges → OK  ← P1 silently overwritten
```

Both requests return `200 OK` with `SeatNumber = 3`. Player 1 is now invisible — they paid the buy-in and believe they're seated, but the row belongs to Player 2. The game machine will only receive `PlayerJoined` for Player 2 (the last write wins).

**Is this currently handled gracefully?** No. There is no optimistic concurrency token and no SELECT FOR UPDATE / advisory lock. Under low concurrency (the current MVP scale) it will rarely manifest, but it is a correctness bug.

### Fixes (from simplest to most robust)

**Option 1 — Optimistic concurrency token (minimal change)**

Add a `RowVersion` column to `TableSeatEntity`:

```csharp
// Entity
[Timestamp]
public byte[] RowVersion { get; set; } = [];

// DbContext
entity.Property(e => e.RowVersion).IsRowVersion();
```

EF Core generates `UPDATE ... WHERE Id = @id AND RowVersion = @original`. If the row has been updated since the read, `SaveChangesAsync` throws `DbUpdateConcurrencyException`. The controller catches it and returns `409 Conflict`. The client retries — this time it reads an occupied seat and receives a proper "No seats available" error.

```csharp
try
{
    await db.SaveChangesAsync();
}
catch (DbUpdateConcurrencyException)
{
    return Conflict(new { Error = "Seat was taken. Please choose another." });
}
```

**Option 2 — Atomic UPDATE with affected-row check**

Skip the read entirely. Issue a single `UPDATE` that claims a free seat only if it is still free:

```sql
UPDATE "TableSeats"
SET "PlayerId" = @playerId, "DisplayName" = @displayName, "Stack" = @stack
WHERE "TableId" = @tableId
  AND "PlayerId" IS NULL
  AND "SeatNumber" = (
      SELECT "SeatNumber" FROM "TableSeats"
      WHERE "TableId" = @tableId AND "PlayerId" IS NULL
      ORDER BY "SeatNumber"
      LIMIT 1
      FOR UPDATE SKIP LOCKED   -- skip seats being claimed by concurrent transactions
  )
RETURNING "SeatNumber";
```

`FOR UPDATE SKIP LOCKED` is a PostgreSQL extension that skips seats already locked by other concurrent transactions. If the result set is empty, return `409`. This is fully atomic and scales to any number of concurrent requests.

**Option 3 — Serializable transaction**

Wrap the read-modify-write in a `SERIALIZABLE` transaction. PostgreSQL detects the read/write conflict and aborts one of the concurrent transactions with a serialisation error. The application retries. This is the safest option but adds latency and retry logic.

**Option 4 — Distributed lock (Redis SETNX)**

Acquire a Redis lock keyed on `table:{id}:seat-assignment` before reading seats. Only one request holds the lock at a time; others wait (or fail fast). This works across multiple Lobby service instances without changing the DB schema.

### Senior Q&A

**Q: Describe the exact SQL EF Core generates for `SaveChangesAsync` without a concurrency token.**
A: `UPDATE "TableSeats" SET "PlayerId"=@p0, "DisplayName"=@p1, "Stack"=@p2 WHERE "Id"=@p3` — there is no `WHERE "RowVersion"=@p4` clause. The database will apply the update regardless of what another transaction wrote between the read and the write.

**Q: What does `FOR UPDATE SKIP LOCKED` do and why is it useful here?**
A: PostgreSQL locks the selected row for the duration of the transaction. Other transactions trying to lock the same row immediately move on to the next unlocked row (`SKIP LOCKED`) rather than waiting. This is ideal for work-queue / seat-claim patterns: each concurrent claim picks a different free seat atomically, with no blocking.

### Principal Q&A

**Q: If the Lobby service is scaled to 3 replicas behind a load balancer, which of the four options above still work?**
A: Option 1 (RowVersion) works — the database enforces it, not the app. Option 2 (`FOR UPDATE SKIP LOCKED`) works — it's enforced at the database level. Option 3 (SERIALIZABLE transaction) works — also database-enforced. Option 4 (Redis SETNX) works — Redis is shared across replicas. The only approach that *fails* at scale is the current code with no guard.

**Q: The 2-second poll in the Lobby page means 2 seats could appear free simultaneously to two browsers. Even after fixing the backend, how does the frontend experience degrade?**
A: Browser A and Browser B both see seat #3 as free. Both submit `JoinTable`. With Option 1/2/3, one gets `200` and the other gets `409`. Browser B needs to show a user-friendly message ("Seat just taken — please pick another") and re-fetch the table. The 2-second polling lag means this will happen occasionally; the fix is either pushing a `TableUpdated` SignalR event from the lobby (via the existing `LobbyHub`) or reducing the poll interval to 500 ms.

---

## 14. Production Readiness Roadmap

### What MVP ≠ production

The current platform is a fully functional, working poker application. The gaps below are not bugs — they are deliberate simplifications for a single-instance, single-region MVP.

---

### 14.1 Stateful Services — Horizontal Scaling

| Service | Current constraint | Production path |
|---|---|---|
| **Game Engine API** | `TableOrchestrator` and `TableStateCache` are in-process singletons | Sticky routing (load balancer hash on `tableId`) OR move state to Redis (hash for snapshot, pub/sub for fan-out) |
| **Simulation Worker** | `GameStateMachine` instances live in one process | Same sticky routing; or extract game logic into an isolated "table actor" (Orleans, Akka.NET) per table, schedulable across nodes |
| **SignalR hub** | No Redis backplane → events only reach clients on the same instance | Add `builder.Services.AddSignalR().AddStackExchangeRedis(...)` — one NuGet package; groups are replicated across all instances |

The minimum-change path to multi-instance: sticky sessions + Redis backplane for SignalR. The relay pattern (Simulation → HTTP → GE) must also target the correct instance — solvable with Kafka (all instances consume the same topic, filtered by `tableId`).

---

### 14.2 Concurrent Seat Assignment

As detailed in §13, `JoinTable` has a lost-update race condition.

**Recommended fix for production:** PostgreSQL `FOR UPDATE SKIP LOCKED` in a raw Dapper query, or add `[Timestamp]` / `RowVersion` to `TableSeatEntity` for EF Core optimistic concurrency. Either can be shipped as a one-day change.

---

### 14.3 Persistence & Durability

| Component | Current | Production |
|---|---|---|
| Game state (`GameStateMachine`) | In-memory only; lost on restart | Snapshot to Redis or Postgres before each state transition; rehydrate on startup |
| Relay event delivery | Fire-and-forget HTTP; lost on GE restart | Kafka producer in Simulation Worker; GE API subscribes — at-least-once, ordered per partition |
| Refresh tokens | Postgres row; deleted on use | Same; add `IsRevoked` flag + background sweep for expired tokens |
| Redis leaderboard | No AOF/RDB persistence configured | Enable `appendonly yes` in Redis config; use Redis Sentinel or Cluster for HA |

---

### 14.4 Security Hardening

| Item | Current state | Production requirement |
|---|---|---|
| JWT signing key | Plaintext in `appsettings.json` | Inject from Vault / Azure Key Vault at startup; rotate quarterly |
| Refresh token storage | Plain Base64 in DB | Hash with SHA-256 before storage; compare hash on refresh |
| HTTPS | Not enforced (HTTP only on each service) | Terminate TLS at the Gateway (nginx/Caddy); HSTS header; redirect HTTP → HTTPS |
| Rate limiting | None | `Microsoft.AspNetCore.RateLimiting` on login/register (prevent brute force) and on `JoinTable` / `PostAction` (prevent replay spam) |
| Input validation | Partial (`Math.Clamp` on bots, buy-in checks) | FluentValidation on all request DTOs; maximum field lengths; XSS in display names |
| SQL injection | EF Core parameterises by default | Audit any raw SQL (Dapper queries); never interpolate user input into queries |
| `AllowAnonymous` on internal endpoints | `RelayEvent` and `CardsDealt` are `[AllowAnonymous]` | Add a shared secret header (`X-Internal-Key`) or move to a private network segment inaccessible from the internet |
| Audit log | None | Log every bet, fold, seat join/leave with player ID and timestamp (required for gaming licences) |

---

### 14.5 Observability

| Gap | Fix |
|---|---|
| No `.NET` Prometheus metrics | Add `OpenTelemetry.Exporter.Prometheus.AspNetCore`; expose `/metrics`; collect GC pause, HTTP latency, queue depth |
| Jaeger traces not wired | `AddOpenTelemetry().WithTracing(b => b.AddAspNetCoreInstrumentation().AddOtlpExporter())` in each `Program.cs` |
| No alerting | Prometheus AlertManager rules: `probe_success == 0` for any service, hand-stuck > 10 min, relay error rate > 1% |
| Logs not aggregated | Ship Serilog output to Loki (via `Serilog.Sinks.Grafana.Loki`) or ElasticSearch; Grafana dashboards over structured logs |

---

### 14.6 Database Operational Readiness

| Item | Action |
|---|---|
| Connection pooling | `Npgsql` uses a default pool; set `Max Pool Size` based on `max_connections` on the Postgres instance (default 100; plan for 10 services × 10 connections each) |
| Migrations in production | Run `dotnet ef database update` as part of the deployment pipeline, not at startup (`app.MigrateDatabase()` anti-pattern causes downtime under multiple replicas) |
| Index audit | `TableSeats (TableId, PlayerId)` index missing — every seat lookup does a full scan on the seats table for the target table. Add: `CREATE INDEX ... ON "TableSeats" ("TableId") WHERE "PlayerId" IS NULL` |
| Read replicas | Add a `NpgsqlDataSourceBuilder` with read-replica connection string for `GET` endpoints (profile reads, leaderboard display name lookups) |
| Backup | Automated pg_dump to S3/MinIO nightly; test restore quarterly |

---

### 14.7 Gameplay Correctness for Real Money

| Item | Current state | Required for real money |
|---|---|---|
| Rake | Formula exists (`PotCalculator.CalculateRake`) but never called | Enable rake; track in a `RakeTransactions` table; reconcile daily |
| Player balance enforcement | `BuyIn` is accepted at face value; no payment check before seating | Deduct from `AccountEntity.Balance` atomically with seat claim (two-phase: reserve → seat → confirm) |
| Hand history | Not persisted | Write immutable hand records (players, actions, outcome) to append-only storage; required for dispute resolution |
| RNG audit | CSPRNG (`RandomNumberGenerator.GetInt32`) used; statistical tests pass | Third-party RNG certification (eCOGRA / iTech Labs); RNG seed log for reproducibility audit |
| Self-exclusion | `IsActive` flag on `ApplicationUser`; checked at login | Also check at seat join; integrate with national self-exclusion registers (GamStop in UK) |
| AML / KYC | None | Identity verification before first withdrawal; transaction monitoring for suspicious patterns |

---

### Senior Q&A

**Q: Which single change would have the highest impact on reliability for real-money play?**
A: Persisting game state snapshots. Currently a Simulation Worker restart loses all in-progress hands — players lose their bet amounts mid-hand with no recourse. Snapshotting to Redis before each state transition means any restart can resume exactly where the hand left off.

**Q: The relay uses fire-and-forget HTTP. What is the blast radius if the Game Engine API goes down for 30 seconds?**
A: All `PlayerActed`, `StreetAdvanced`, `ActionRequired` events during the outage are lost. Active games are stuck — players see no updates and cannot act. The 30-second action timer will expire, triggering auto-folds in the simulation, but those folds are also never relayed. When GE comes back up, the browsers reconnect via SignalR and receive a snapshot — but the snapshot only captures the latest cached state, not the missed transitions. The fix is Kafka: the simulation publishes events durably; GE restarts and replays from the last committed offset.

### Principal Q&A

**Q: Design the data model for hand history that satisfies both a dispute-resolution audit and a statistical analysis use case.**
A: Two tables. `hand_records (hand_id PK, table_id, started_at, ended_at, community_cards JSONB, big_blind)` — one row per hand. `hand_actions (id PK, hand_id FK, sequence_num, player_id, action_type, amount, street, acted_at)` — one row per action, ordered by `sequence_num`. `hand_outcomes (hand_id FK, player_id, net_amount, hand_rank)` — one row per player per hand. For dispute resolution: replay `hand_actions` in order and re-derive the game state. For statistics: aggregate over `hand_outcomes` grouped by `player_id`. Use Postgres `JSONB` for community cards / hole cards since the schema is fixed-size but it's cleaner than 5 nullable card columns. Append-only: no UPDATEs ever; compliance requires immutability.

**Q: How would you roll out the RowVersion concurrency fix without downtime?**
A: Blue/green: (1) add the `RowVersion` column with `DEFAULT gen_random_bytes(8)` — a non-breaking schema migration; (2) deploy new Lobby service version that reads and writes the token; (3) if the new version needs to be rolled back, the old version still works (it ignores the column). Zero downtime because the migration is additive. The concurrency check only activates when the new service writes `WHERE RowVersion = @original`.
