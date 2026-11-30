# Testing Plan

Traces every functional requirement from the implementation plan to a specific test. Organised by layer — unit → integration → end-to-end → load → security → chaos.

**Current status (2026-11-26):**

| Layer | Location | Tests | Status |
|---|---|---|---|
| Unit | `src/backend/**/*.Tests/` | **172** (57 GameEngine, 14 Auth, 5 Lobby, 24 Payment, 15 Player, 15 Simulation) | ✅ All passing |
| Integration | `src/backend/Tests/PokerPlatform.IntegrationTests/` | 11 (Auth AI-01..04, Lobby LI-01..04, Payment PI-01..05) | ⚡ Needs Docker (Testcontainers) |
| E2E | `tests/e2e/` | 15 (auth, lobby, admin/leaderboard specs) | ⚡ Needs full stack running |
| Load | `tests/load/` | 4 scripts (api-baseline, websocket-scale, table-scale, full-day-simulation) | ⚡ Needs full stack + k6 |
| Security | Manual + OWASP ZAP | 22 checks | 📋 Manual procedure |
| Simulation verification | `Simulation.Tests` | 7 (SV-01..08) | ✅ Passing |
| Chaos | Manual k3d | 12 scenarios | 📋 Manual procedure |

> **Note on player ranking:** The player ranking/leaderboard feature has been implemented (`/api/leaderboard`, Redis sorted sets, `HandCompletedConsumer` updating stats). Tests for it are included throughout each relevant section below.
>
> **Note on Admin Dashboard:** The admin dashboard (`/admin`) is implemented with simulation controls and service health monitoring. E2E tests are in `tests/e2e/admin.spec.ts`.
>
> **Note on operational scripts:** `scripts/` contains start/stop/health-check/reset/seed-tables/run-simulation scripts for local dev operations.

---

## Test Pyramid Overview

```
                    ┌──────────────────┐
                    │  Chaos / RES     │  ~12 scenarios
                   ┌┴──────────────────┴┐
                   │  Full-Day Sim      │  3 scripts
                  ┌┴────────────────────┴┐
                  │  Load (k6)           │  ~8 scripts
                 ┌┴──────────────────────┴┐
                 │  Security              │  ~25 checks
                ┌┴────────────────────────┴┐
                │  End-to-End (Playwright)  │  ~20 flows
               ┌┴──────────────────────────┴┐
               │  Integration (Testcontainers) │  ~65 tests
              ┌┴──────────────────────────────┴┐
              │       Unit (xUnit + Moq)         │  51 ✅ → target 100+
              └──────────────────────────────────┘
```

---

## 1. Unit Tests — Current Status & Gaps

### 1.1 Already Passing (51 tests)

| Project | Tests | Requirement Covered |
|---|---|---|
| `GameEngine.Tests` | 19 | §5 Game Engine Core — all hand ranks, state machine, pot calculator, rake |
| `Auth.Tests` | 6 | §6.1 Auth — token generation, claims, refresh lifecycle |
| `Payment.Tests` | 13 | §8 Payment — Luhn, all 3 providers, rake calculation |
| `Lobby.Tests` | 5 | §3 Lobby — table CRUD, seat management |
| `Simulation.Tests` | 8 | §13 Simulation — bot profiles, decision logic, metrics |

### 1.2 Gaps — Tests to Add

**Tool:** xUnit + Moq + EF InMemory (no external infrastructure needed)

#### `GameEngine.Tests` — additional coverage needed to reach 90%

| Test ID | Test Name | Requirement |
|---|---|---|
| GE-20 | `AutoFold_WhenTimerExpires_SeatFolded` | §5.3 Action timer |
| GE-21 | `AllIn_CreatesCorrectSidePot_ThreeWayAllIn` | §5.2 PotCalculator |
| GE-22 | `Raise_BelowMinimum_ReturnsInvalidAction` | §5.3 Action validation |
| GE-23 | `Check_WhenFacingBet_ReturnsInvalidAction` | §5.3 Action validation |
| GE-24 | `DealerButton_RotatesCorrectly_MultiHand` | §5.2 TableOrchestrator |
| GE-25 | `BlindsPosted_CorrectAmounts_SmallAndBig` | §5.2 GameStateMachine |
| GE-26 | `Showdown_SplitPot_WhenHandsTie` | §5.2 Showdown |
| GE-27 | `HoleCards_ArePrivate_NotBroadcastToGroup` | §6.1 SignalR security |
| GE-28 | `StreetAdvances_AfterAllPlayersActed` | §5.1 State machine |
| GE-29 | `HandComplete_Event_ContainsAllResults` | §5.4 Hand history |

#### `Auth.Tests` — additional tests

| Test ID | Test Name | Requirement |
|---|---|---|
| AU-07 | `Register_DuplicateEmail_ReturnsBadRequest` | §Auth Service |
| AU-08 | `Register_WeakPassword_ReturnsBadRequest` | §14 Security |
| AU-09 | `Login_InactiveAccount_ReturnsForbidden` | §Auth Service |
| AU-10 | `JwtToken_ExpiresAfter15Minutes` | §14 Security — short token lifetime |

#### `Payment.Tests` — additional tests

| Test ID | Test Name | Requirement |
|---|---|---|
| PA-14 | `Deposit_ExceedsDailyLimit_ReturnsBadRequest` | §8.4 Responsible gambling |
| PA-15 | `SelfExcluded_Player_CannotDeposit` | §8.4 Responsible gambling |
| PA-16 | `Withdrawal_InsufficientBalance_ReturnsBadRequest` | §8.3 Payment flow |
| PA-17 | `Deposit_UpdatesChipBalance_Atomically` | §8.3 Atomic DB transaction |
| PA-18 | `DailyLimit_ResetsAtMidnight` | §8.4 Daily reset |

#### `Lobby.Tests` — additional tests

| Test ID | Test Name | Requirement |
|---|---|---|
| LB-06 | `JoinTable_AlreadySeated_ReturnsConflict` | §Lobby join flow |
| LB-07 | `JoinTable_RequestedSeatTaken_ReturnsConflict` | §Lobby join flow |
| LB-08 | `LeaveTable_ClearsSeat_Stack` | §Lobby leave flow |
| LB-09 | `FilterTables_ByType_ReturnsOnlyMatchingType` | §3 Lobby filtering |

---

## 2. Integration Tests

**Tool:** xUnit + **Testcontainers** (spins up real PostgreSQL, Redis, Kafka in Docker)  
**Project to create:** `PokerPlatform.IntegrationTests` (one project, shared containers)  
**Setup pattern:** `IClassFixture<IntegrationTestFixture>` with shared container lifetime

### 2.1 Infrastructure: `IntegrationTestFixture`

```csharp
// Starts real PostgreSQL 17, Redis 7, Kafka 4.0 containers
// Seeds migrations via dotnet-ef
// Provides HttpClient pointed at each service's TestServer
// Provides real SignalR HubConnection for WebSocket tests
```

### 2.2 Auth Service Integration

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| AI-01 | Full register → login → refresh cycle | POST register, POST login, POST refresh | Each returns 200 with tokens; refresh invalidates previous token |
| AI-02 | Duplicate username rejected | POST register twice with same username | Second returns 409 |
| AI-03 | Expired access token rejected | Use token past 15 min | 401 on protected endpoint |
| AI-04 | Revoked refresh token cannot be reused | POST refresh, then POST refresh again with same token | Second returns 401 |
| AI-05 | Logout invalidates session | POST logout, then GET /api/players/me | 401 |
| AI-06 | Tokens stored and retrieved from PostgreSQL | Register, check `refresh_tokens` table directly | Row exists with correct userId |

### 2.3 Game Engine Integration

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| GI-01 | Full 2-player hand to completion | Seat 2 bots, start hand, drive all actions to showdown | `HandComplete` event fired; winning player stack increases |
| GI-02 | Fold ends hand immediately | 2 players, P1 folds on first action | `HandComplete` with 1 winner; P2 stack unchanged (won blinds) |
| GI-03 | All-in side pot resolved correctly | 3 players, P1 all-in at 50, P2/P3 at 100, best hand wins side pot | Correct chip distribution per pot result |
| GI-04 | Action timer auto-fold | Do not submit action within timer window | Player is auto-folded; `PlayerActed(Fold, AutoFolded=true)` event |
| GI-05 | Invalid action rejected with 400 | POST Check when facing a bet | 400 `InvalidAction` |
| GI-06 | Game state persists to Redis | Start hand, check Redis `table:{id}:state` | Hash contains current street and pot |
| GI-07 | Reconnecting client receives current state | Connect, start hand, disconnect, reconnect | Client can re-query state via GET `/api/games/{tableId}/current` |
| GI-08 | Hand history written to PostgreSQL | Complete hand | `game_actions` rows exist with correct sequence |

### 2.4 Lobby Service Integration

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| LI-01 | Create table, verify in DB | POST create (admin), GET tables | Table appears in listing |
| LI-02 | Join and leave table updates seats | Authenticated POST join, POST leave | Seat shows playerId then null |
| LI-03 | Waitlist entry created when table full | Fill all seats, POST join by new player | Waitlist entry created |
| LI-04 | Closed tables excluded from listing | Create + close a table, GET tables | Closed table absent from results |
| LI-05 | Lobby cache invalidated after seat change | Join table, check Redis `lobby:tables` within 5s | Player count updated |

### 2.5 Payment Service Integration

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| PI-01 | Deposit with SimulatedWallet updates balance | POST deposit (wallet), GET balance | `chipBalance` increased by deposit amount |
| PI-02 | Failed card charge does not update balance | POST deposit (card, fail token), GET balance | Balance unchanged; transaction status = `Failed` |
| PI-03 | Withdrawal queued as Pending | POST withdraw, check transaction | Status = `Pending`; balance reduced |
| PI-04 | Deposit publishes `payment.completed` to Kafka | Deposit, consume from Kafka topic | Message received with correct playerId and amount |
| PI-05 | Daily limit enforced across multiple deposits | Two deposits summing > $1,000 in same day | Second deposit returns 400 |
| PI-06 | Deposit transaction recorded in DB | Successful deposit, query `transactions` table | Row with type=`Deposit`, status=`Completed` |

### 2.6 SignalR Integration

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| SI-01 | Client receives `CardsDealt` on hand start | Connect, join table, start hand | `CardsDealt` event received with 2 cards |
| SI-02 | Hole cards not visible to other players | Two clients on same table | Each `CardsDealt` only contains their own cards |
| SI-03 | `ActionRequired` delivered to correct player | Start hand, observe whose turn | Event's `playerId` matches the acting player |
| SI-04 | Client rejoins group after reconnect | Connect, disconnect, reconnect | `JoinTable` succeeds; subsequent events received |
| SI-05 | LobbyHub broadcasts table updates | Join table, check `LobbyHub` group | `TableUpdated` broadcast contains updated player count |
| SI-06 | Redis backplane routes to correct client | Two clients on separate server instances | Action by P1 triggers event at P2's connection |
| SI-07 | Unauthenticated WebSocket rejected | Connect without JWT | Connection rejected with 401 |

### 2.7 Player Service Integration

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| PL-01 | GET /api/players/me returns own profile | Authenticated request | 200 with correct displayName |
| PL-02 | Unauthenticated GET returns 401 | No token | 401 |
| PL-03 | PUT updates display name | PUT /api/players/me {displayName: "New"} | GET confirms new name |

---

## 3. End-to-End Tests

**Tool:** Playwright (TypeScript) for web; Detox for mobile (optional MVP scope)  
**Target:** Full-stack running via Docker Compose  
**Project to create:** `tests/e2e/` at repo root

### 3.1 Authentication Flows

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-AU-01 | Register new account | Navigate to /register, fill form, submit | Redirected to /lobby; display name shown in nav |
| E2E-AU-02 | Login with existing account | Navigate to /login, submit valid credentials | Redirected to /lobby |
| E2E-AU-03 | Invalid credentials show error | Submit wrong password | Error message displayed |
| E2E-AU-04 | Protected route redirects unauthenticated | Navigate directly to /lobby without token | Redirected to /login |
| E2E-AU-05 | Token auto-refresh transparent to user | Stay logged in past 15 min | Requests continue to succeed without manual re-login |

### 3.2 Lobby Flows

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-LB-01 | Lobby shows available tables | Log in, view /lobby | Table cards visible with stakes and player count |
| E2E-LB-02 | Lobby updates live | Open two browser tabs; second joins a table | First tab's player count increments within 3s |
| E2E-LB-03 | Join table navigates to table view | Click "Join" on a table card | Navigated to /table/:id |
| E2E-LB-04 | Full table shows "Watch" instead of "Join" | Fill all seats | Button label changes to "Watch" |

### 3.3 Game Play Flows

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-GP-01 | Complete 2-player hand via UI | Two browsers seated; submit all actions | Hand reaches Showdown; winner highlighted; stacks updated |
| E2E-GP-02 | Fold ends hand immediately | Player 1 folds on first action | Table shows hand complete; P2 wins pot |
| E2E-GP-03 | Hole cards private between players | Two browser sessions on same table | Each player sees only their own cards face-up |
| E2E-GP-04 | Community cards revealed street by street | Play through Flop/Turn/River | 3 cards shown on Flop, 4 on Turn, 5 on River |
| E2E-GP-05 | Betting controls disabled when not player's turn | Observe controls | Fold/Call/Raise buttons absent/disabled until `ActionRequired` |
| E2E-GP-06 | Action timer visible and counts down | On `ActionRequired`, observe timer bar | Timer bar depletes; player auto-folded on expiry |
| E2E-GP-07 | Reconnect mid-hand restores state | Refresh browser during active hand | Current street, community cards, and pot shown correctly |

### 3.4 Cashier Flows

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-CA-01 | Deposit with SimulatedWallet | Navigate to /cashier, select Wallet, deposit $100 | Balance increases by $100 |
| E2E-CA-02 | Deposit with invalid card fails gracefully | Select Card, enter invalid number | Error message shown; balance unchanged |
| E2E-CA-03 | Withdrawal queued as Pending | Submit withdrawal, check transaction history | Pending transaction appears |
| E2E-CA-04 | Transaction history paginates | Make 25+ transactions | Page 2 returns different rows |

### 3.5 Simulation Admin Flow

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-SI-01 | Start simulation via admin panel | POST /api/simulation/start {tableCount:5, botsPerTable:4} | Metrics endpoint shows 5 active tables, 20 bots |
| E2E-SI-02 | Simulation hands increment counter | Wait 10s after start | `handsCompleted` counter > 0 |
| E2E-SI-03 | Stop simulation clears tables | POST /api/simulation/stop | Metrics shows 0 active tables |
| E2E-SI-04 | Speed multiplier compresses time | Start with speedMultiplier=10 | Hands-per-minute ~10x higher than 1× baseline |

---

## 4. Load & Performance Tests

**Tool:** k6 (JavaScript scripts)  
**Location:** `tests/load/` at repo root  
**NFR targets from §18 of implementation plan**

### 4.1 Baseline API Throughput

**Script:** `tests/load/api-baseline.js`

```
Scenario: 1,000 virtual users, 60s ramp-up, 120s steady state
Endpoints: POST /api/auth/login, GET /api/lobby/tables, GET /api/players/me
```

| Metric | Target |
|---|---|
| P99 response time | < 150ms |
| Error rate | < 0.1% |
| Requests/sec | > 2,000 |

### 4.2 WebSocket Concurrency

**Script:** `tests/load/websocket-scale.js`

```
Scenario: Ramp to 50,000 concurrent WebSocket connections
         Each connection joins a unique table group
         Simulate one action per table per 30s
```

| Metric | Target |
|---|---|
| Concurrent connections held | 50,000 |
| Connection establishment time (P95) | < 500ms |
| `ActionRequired` delivery latency (P99) | < 150ms |
| Reconnect after drop (P99) | < 3s |

### 4.3 Concurrent Tables

**Script:** `tests/load/table-scale.js`

```
Scenario: Spin up 5,000 simultaneous tables via Simulation Engine
         Each table runs 6 bots at speedMultiplier=5
         Measure hands-per-minute and action latency
```

| Metric | Target |
|---|---|
| Active tables sustained | 5,000 |
| Active players sustained | 30,000+ |
| P99 action latency (server-side) | < 150ms |
| Kafka consumer lag (`game.action.audit`) | < 1,000 messages |

### 4.4 Database Query Performance

**Script:** `tests/load/db-queries.js`

```
Scenario: 500 VUs hammering read-heavy endpoints for 60s
         GET /api/lobby/tables (without cache)
         GET /api/players/{id}/stats
         GET /api/cashier/transactions
```

| Metric | Target |
|---|---|
| P95 DB query time | < 50ms |
| P99 response time (cached) | < 20ms |
| PostgreSQL connection pool exhaustion | 0 occurrences |

### 4.5 Payment Throughput

**Script:** `tests/load/payment-load.js`

```
Scenario: 200 VUs making parallel deposit requests for 60s
         Mix of Card (95% success), Bank (98% success), Wallet (100%)
```

| Metric | Target |
|---|---|
| P99 response time (Wallet) | < 200ms |
| P99 response time (Card, with latency) | < 1,000ms |
| Duplicate balance increments | 0 (atomicity) |

### 4.6 Failover Recovery

**Script:** `tests/load/failover.js`

```
1. Run 1,000 VUs for 60s (baseline)
2. Kill primary PostgreSQL pod
3. Measure time until requests succeed again (failover RTO)
```

| Metric | Target |
|---|---|
| PostgreSQL failover RTO | < 30s |
| Redis failover RTO | < 15s |
| Requests failing during failover window | < 2% (health probes route away from dead pod) |

---

## 5. Security Tests

**Tool:** Manual + OWASP ZAP (automated scan) + custom xUnit security tests

### 5.1 Authentication & Authorisation

| Test ID | Test | Expected |
|---|---|---|
| SEC-01 | Access protected endpoint without JWT | 401 |
| SEC-02 | Use expired access token | 401 |
| SEC-03 | Tamper with JWT signature | 401 |
| SEC-04 | Use token from different user to act at another player's seat | 403 or `NotYourTurn` |
| SEC-05 | Submit game action for a seat you don't own | `NotYourTurn` returned |
| SEC-06 | Brute-force login (100 attempts/min) | Rate limiter returns 429 after threshold |
| SEC-07 | WebSocket connect without JWT query param | Connection refused |
| SEC-08 | Reuse refresh token after it was consumed | 401 |

### 5.2 Input Validation & Injection

| Test ID | Test | Expected |
|---|---|---|
| SEC-09 | SQL injection in `email` field on login | No SQL executed; validation rejects input |
| SEC-10 | XSS payload in `displayName` field | Stored as literal string; never executed in browser |
| SEC-11 | Oversized payload (10 MB POST body) | 413 Payload Too Large |
| SEC-12 | Negative `amount` on deposit | 400 Bad Request |
| SEC-13 | Raise `amount` = `long.MaxValue` | 400 — overflow prevented by validation |
| SEC-14 | Missing required fields on register | 400 with field-level validation errors |

### 5.3 Transport & Headers

| Test ID | Test | Expected |
|---|---|---|
| SEC-15 | CORS request from unlisted origin | 403 or preflight blocked |
| SEC-16 | CORS request from allowed origin (localhost:5173) | 200 with correct `Access-Control-Allow-Origin` |
| SEC-17 | HSTS header present on HTTPS response | `Strict-Transport-Security` header present |
| SEC-18 | No secrets in HTTP response bodies or headers | Automated ZAP scan: 0 secret leaks |

### 5.4 Game Integrity (Anti-Cheat)

| Test ID | Test | Expected |
|---|---|---|
| SEC-19 | Request other player's hole cards via API | 403 — cards only sent to card owner via SignalR |
| SEC-20 | Submit two actions in the same turn | Second action returns `NotYourTurn` |
| SEC-21 | Act out of turn (not awaiting `ActionRequired`) | `NotYourTurn` |
| SEC-22 | Replay a previous valid action request | Idempotency check; second request rejected or ignored |

---

## 6. Simulation Verification Tests

These verify the simulation engine produces realistic and statistically valid behaviour at scale. Run as a separate xUnit test project `PokerPlatform.Simulation.IntegrationTests`.

| Test ID | Test | Method | Expected |
|---|---|---|---|
| SV-01 | TAG bot VPIP is within expected range | Run 1,000 hands; count voluntary entries | 15–30% (profile: 22%) |
| SV-02 | Nit bot folds more than LAG bot | 500 hands each; count folds | Nit fold % > LAG fold % |
| SV-03 | Speed multiplier compresses hand duration | Run 100 hands at 1× and 10× | Average hand duration at 10× < average at 1× ÷ 8 |
| SV-04 | Warmup mode ramps table count gradually | Start with mode=Warmup, 10 target tables | Tables increase by 1 per interval until 10 reached |
| SV-05 | Spike mode temporarily doubles table count | Start with 10 tables, trigger Spike | Tables reach 20, then return to 10 |
| SV-06 | Drain mode reaches 0 tables | Start with 10 tables, trigger Drain | Active tables reach 0 within drain window |
| SV-07 | Chaos mode produces recoverable state | Run Chaos mode for 30s | No unhandled exceptions; active tables > 0 at end |
| SV-08 | Metrics hands-per-minute is non-zero | Run for 30s, GET /api/simulation/metrics | `handsPerMinute` > 0 |
| SV-09 | Rake is collected from every completed hand | Run 100 hands with $1,000 pots | Total rake approaches $5,000 (5% × $1,000 × 100) |
| SV-10 | 5,000 tables can be sustained | Start steadyState with 5,000 tables, 2 bots each | No OOM; metrics stable after 60s |

---

## 7. Chaos & Resilience Tests

**Tool:** Manual procedure + k6 during fault injection. Run against the k3d local Kubernetes cluster.

### 7.1 Database Failover

| Test ID | Scenario | Fault Injection | Expected Recovery |
|---|---|---|---|
| CH-01 | PostgreSQL primary pod killed | `kubectl delete pod postgres-primary-0` | Patroni promotes replica; services resume within 30s |
| CH-02 | PostgreSQL pod killed mid-transaction | Kill pod during deposit | Transaction rolled back; no partial balance credit |
| CH-03 | All PostgreSQL replicas unavailable | Delete replica pods | Write operations succeed on primary; reads fail gracefully |

### 7.2 Redis Failover

| Test ID | Scenario | Fault Injection | Expected Recovery |
|---|---|---|---|
| CH-04 | Redis primary shard killed | Kill one cluster shard | Cluster elects new primary; SignalR backplane recovers |
| CH-05 | Redis completely unavailable | Stop Redis container | Game actions still processed (Redis non-critical for action path); cache misses graceful |

### 7.3 Kafka Failover

| Test ID | Scenario | Fault Injection | Expected Recovery |
|---|---|---|---|
| CH-06 | One Kafka broker killed | Kill kafka-1 container | With replication-factor=3, consumers continue on remaining brokers |
| CH-07 | All Kafka brokers killed | Stop all Kafka containers | Game Engine continues processing actions (Kafka is outbound-only); events queued on restart |

### 7.4 Service Pod Failures

| Test ID | Scenario | Fault Injection | Expected Recovery |
|---|---|---|---|
| CH-08 | Game Engine pod killed mid-hand | `kubectl delete pod game-engine-xxx` | Active hand state reloaded from Redis; timers restart; play continues within 5s |
| CH-09 | All Game Engine pods replaced (rolling update) | `kubectl rollout restart deployment/game-engine` | Zero active hands dropped (60s preStop drain hook) |
| CH-10 | Gateway pod killed | Delete one gateway pod | Traffic routes to remaining pod; no client impact |

### 7.5 Network Partitions

| Test ID | Scenario | Fault Injection | Expected Recovery |
|---|---|---|---|
| CH-11 | Clients drop WebSocket connections | Terminate all TCP connections | Clients reconnect with exponential backoff; rejoin table within 3s |
| CH-12 | Partial network partition between services | Block traffic from Lobby to Postgres | 503s on lobby endpoints; other services unaffected |

---

## 8. Observability Verification

Verify that metrics, traces, and logs are correctly emitted and queryable.

| Test ID | What to Verify | How |
|---|---|---|
| OB-01 | Prometheus scrapes `/metrics` on all services | `curl localhost:9090/api/v1/targets` — all 6 services show `UP` |
| OB-02 | `poker_active_tables_total` gauge updates on table create/close | Create table; query Prometheus; value increments |
| OB-03 | `poker_hands_completed_total` counter increments per hand | Complete 10 hands; query counter; value = 10 |
| OB-04 | `poker_action_latency_seconds` histogram populated | Run 100 actions; query P99 bucket |
| OB-05 | Jaeger traces span across Gateway → Game Engine | Make action request; check Jaeger for multi-service trace |
| OB-06 | Structured log includes `tableId` and `playerId` | Submit action; check Loki log entry |
| OB-07 | Health endpoints respond correctly | `GET /health/live` and `/health/ready` on all services return 200 |
| OB-08 | Grafana dashboard shows real-time data | Open Grafana; active tables panel updates within 15s of simulation start |

---

## 9. CI/CD Pipeline Verification

Verify the GitHub Actions pipeline enforces quality gates.

| Test ID | Gate | Verification |
|---|---|---|
| CI-01 | Build fails on compile error | Introduce a syntax error; push to branch | Pipeline fails at build step |
| CI-02 | Build fails when any test fails | Make one test assert false; push | Pipeline fails at test step |
| CI-03 | Coverage gate blocks merge below 80% | Delete several tests; check pipeline | Coverage report shows < 80%; merge blocked |
| CI-04 | Docker images built on merge to main | Merge a PR | `docker-build` job produces tagged images |
| CI-05 | Staging deploy triggered on merge to main | Merge a PR | `deploy-staging` job runs; smoke test passes |

---

## 10. Requirements Traceability Matrix

Maps each functional requirement from §17 implementation phases to its test coverage.

| Phase | Requirement | Unit | Integration | E2E | Load |
|---|---|---|---|---|---|
| 1 | Monorepo builds cleanly | ✅ CI-01 | — | — | — |
| 1 | Docker Compose starts all services | — | AI-01 (infra) | — | — |
| 1 | Auth: register | AU-07 | AI-01 | E2E-AU-01 | — |
| 1 | Auth: login + JWT | ✅ AU-01..06 | AI-02..06 | E2E-AU-02 | Load 4.1 |
| 1 | Auth: refresh token | ✅ AU-03..06 | AI-03, AI-04 | E2E-AU-05 | — |
| 1 | API Gateway routing | — | AI-01 (via gateway) | All E2E-* | — |
| 2 | Deck: CSPRNG shuffle | ✅ GE-04 | — | — | — |
| 2 | HandEvaluator: all 10 hand ranks | ✅ GE-01..10 | — | — | — |
| 2 | PotCalculator: side pots | ✅ GE-05..07 | GI-03 | — | — |
| 2 | GameStateMachine: full flow | ✅ GE-08..09 | GI-01, GI-02 | E2E-GP-01..02 | Load 4.3 |
| 2 | Action timer & auto-fold | GE-20 | GI-04 | E2E-GP-06 | — |
| 2 | Action validation rules | GE-22..23 | GI-05 | E2E-GP-05 | — |
| 3 | Table CRUD | ✅ LB-01..05 | LI-01..04 | E2E-LB-01 | — |
| 3 | Seat join/leave | LB-06..08 | LI-02 | E2E-LB-03 | — |
| 3 | Lobby listing + filtering | LB-09 | LI-04 | E2E-LB-01..02 | Load 4.1 |
| 4 | SignalR `TableHub` events | GE-27 | SI-01..07 | E2E-GP-01..07 | Load 4.2 |
| 4 | Redis backplane | — | SI-06 | — | Load 4.2 |
| 4 | WebSocket reconnect | — | SI-04 | E2E-GP-07 | Load 4.2 |
| 5 | Web login/register UI | — | — | E2E-AU-01..05 | — |
| 5 | Web lobby page | — | — | E2E-LB-01..04 | — |
| 5 | Web table view + controls | — | — | E2E-GP-01..07 | — |
| 5 | Web cashier | — | — | E2E-CA-01..04 | — |
| 6 | Simulated payment providers | ✅ PA-01..13 | PI-01..06 | E2E-CA-01..02 | Load 4.5 |
| 6 | Atomic balance update | PA-17 | PI-02 | — | Load 4.5 |
| 6 | Daily deposit limit | PA-14, PA-18 | PI-05 | — | — |
| 6 | Self-exclusion | PA-15 | — | — | — |
| 6 | Kafka `payment.completed` event | — | PI-04 | — | — |
| 7 | 5 bot profiles | ✅ SIM-01..03 | SV-01..02 | E2E-SI-01..04 | — |
| 7 | Speed multiplier | ✅ SIM-07 | SV-03 | E2E-SI-04 | — |
| 7 | Simulation modes | ✅ SIM-04..06 | SV-04..07 | E2E-SI-01..03 | SV-10 |
| 7 | Simulation metrics API | ✅ SIM-08 | SV-08..09 | E2E-SI-02 | — |
| 8 | Mobile auth screens | — | — | (Detox) | — |
| 8 | Mobile lobby + table screens | — | — | (Detox) | — |
| 9 | Kubernetes HPA scales on CPU | — | — | — | Load 4.3 |
| 9 | NGINX sticky sessions for WS | — | SI-06 | — | Load 4.2 |
| 9 | PostgreSQL failover | — | — | — | CH-01..03 |
| 9 | Redis failover | — | — | — | CH-04..05 |
| 9 | Game Engine crash recovery < 5s | — | — | — | CH-08 |
| 10 | OpenTelemetry traces | — | OB-05 | — | — |
| 10 | Prometheus metrics | — | OB-01..04 | — | — |
| 10 | Health endpoints | — | OB-07 | — | CH-* |

---

## 11. Recommended Test Execution Order

```mermaid
flowchart LR
    UNIT["1. Unit Tests\ndotnet test\n~30s"]
    BUILD["2. Build Gates\nCI pipeline\n~2min"]
    INTEGRATION["3. Integration Tests\nTestcontainers\n~5min"]
    E2E["4. E2E Tests\nPlaywright\n~10min"]
    PERF["5. Load Tests\nk6\n~30min"]
    SEC["6. Security Scan\nOWASP ZAP\n~15min"]
    CHAOS["7. Chaos Tests\nManual / k3d\n~2h"]

    UNIT --> BUILD --> INTEGRATION --> E2E --> PERF --> SEC --> CHAOS
```

**Automation targets:**
- Steps 1–4 run automatically on every pull request
- Step 5 (load) runs nightly and on release candidates
- Step 6 (security) runs weekly and on release candidates
- Step 7 (chaos) runs manually before major releases

---

## 12. Test Project Structure to Create

```
tests/
├── PokerPlatform.IntegrationTests/
│   ├── Fixtures/
│   │   └── IntegrationTestFixture.cs   # Testcontainers setup
│   ├── Auth/
│   │   └── AuthIntegrationTests.cs     # AI-01..06
│   ├── GameEngine/
│   │   └── GameEngineIntegrationTests.cs  # GI-01..08
│   ├── Lobby/
│   │   └── LobbyIntegrationTests.cs    # LI-01..05
│   ├── Payment/
│   │   └── PaymentIntegrationTests.cs  # PI-01..06
│   └── SignalR/
│       └── SignalRIntegrationTests.cs  # SI-01..07
├── PokerPlatform.Simulation.IntegrationTests/
│   └── SimulationVerificationTests.cs  # SV-01..10
├── e2e/
│   ├── playwright.config.ts
│   ├── auth.spec.ts                    # E2E-AU-*
│   ├── lobby.spec.ts                   # E2E-LB-*
│   ├── gameplay.spec.ts                # E2E-GP-*
│   ├── cashier.spec.ts                 # E2E-CA-*
│   ├── simulation.spec.ts              # E2E-SI-*
│   ├── leaderboard.spec.ts             # E2E-RK-*
│   └── spectator.spec.ts               # E2E-SP-*
└── load/
    ├── api-baseline.js                 # Load 4.1
    ├── websocket-scale.js              # Load 4.2
    ├── table-scale.js                  # Load 4.3
    ├── db-queries.js                   # Load 4.4
    ├── payment-load.js                 # Load 4.5
    ├── failover.js                     # Load 4.6
    └── full-day-simulation.js          # §A Full-Day Simulation
```

---

## Appendix A — Full-Day Simulation Test

### A.1 Objective

Compress 24 hours of real poker operations into 30–60 minutes of wall-clock time. During this test a human operator can:
- Watch tables via the web UI as a **spectator** (unauthenticated or authenticated)
- Join any table as a **player** alongside bots
- Monitor the **leaderboard** updating in real-time as hands complete
- Observe the **simulation dashboard** (hands/min, rake/hr, latency)

### A.2 Speed Settings

| Target duration | SpeedMultiplier | Simulated hours |
|---|---|---|
| 30 minutes | 48× | 24 hours |
| 45 minutes | 32× | 24 hours |
| 60 minutes | 24× | 24 hours |

At 24×, a 30-second action timer becomes 1.25 seconds. Each table plays ~720 hands/hour (compressed). With 50 tables that is **~17,280 hands in 60 minutes**, approximating a busy casino's daily volume on a single table area.

### A.3 Setup

```bash
# 1. Start all infrastructure
cd infra/docker && docker compose up -d

# 2. Run migrations
dotnet ef database update --project src/backend/Services/Auth/...
# (repeat for Lobby, Player, Payment)

# 3. Start all backend services
# (use a process manager or run each in separate terminal)
dotnet run --project src/backend/Services/Auth/...
dotnet run --project src/backend/Services/GameEngine/...
dotnet run --project src/backend/Services/Lobby/...
dotnet run --project src/backend/Services/Player/...
dotnet run --project src/backend/Services/Payment/...
dotnet run --project src/backend/Services/Simulation/...
dotnet run --project src/backend/Gateway/...

# 4. Start frontend
cd src/frontend/web && pnpm dev

# 5. Seed tables (create 50 ring tables via admin API)
curl -X POST http://localhost:5000/api/lobby/tables \
  -H "Authorization: Bearer <admin-token>" \
  -d '{"name":"Table 1","tableType":"Ring","smallBlind":50,"bigBlind":100,"minBuyIn":5000,"maxBuyIn":20000,"maxSeats":6}'
# (repeat × 50)

# 6. Start full-day simulation
curl -X POST http://localhost:5006/api/simulation/start \
  -H "Content-Type: application/json" \
  -d '{"tableCount":50,"botsPerTable":5,"speedMultiplier":24,"fullDayMode":true,"fullDayHours":24}'
```

### A.4 Spectator & Human Player Access

**As spectator (web UI):**
1. Open `http://localhost:5173/lobby`
2. Click any table → navigates to `/table/:id`
3. Invoke `JoinAsSpectator(tableId)` via SignalR — receives all events except hole cards
4. Observe: `StreetAdvanced`, `PlayerActed`, `PotUpdated`, `HandComplete` events update the UI in real-time

**As a player alongside bots:**
1. Register an account at `/login`
2. Open lobby, click "Join" on a table with available seats
3. The seat is claimed; bots continue on remaining seats
4. Submit actions via the BettingControls UI

**Leaderboard during simulation:**
1. Navigate to `/leaderboard` — updates every 30s from Redis sorted sets
2. Observe player rankings updating as hands complete

### A.5 Pass Criteria for Full-Day Test

| Metric | Pass Threshold | Measurement |
|---|---|---|
| Simulation completes without crash | Required | No unhandled exceptions in any service log |
| Total hands completed | ≥ 15,000 (50 tables × 720/hr × 0.5 hr) | `GET /api/simulation/metrics` → `handsCompleted` |
| P99 action latency throughout | < 500ms (at 24× speed) | Prometheus histogram or Grafana |
| Chip conservation across all tables | Zero discrepancies | `GameIntegrityVerifier` logs — 0 violations |
| No duplicate cards dealt | Zero violations | `GameIntegrityVerifier` logs — 0 violations |
| Leaderboard populates | ≥ 20 ranked players | `GET /api/leaderboard?metric=HandsPlayed` returns ≥ 20 entries |
| Leaderboard win rates plausible | –10 to +20 BB/100 | No player shows ±500 BB/100 (flags bug) |
| Human player can participate | No connection drops | Join table, play 5 hands, observe correct state |
| Spectator receives all board events | No missed events | Playwright script on spectator connection; assert each `StreetAdvanced` |
| Kafka consumer lag stays low | < 5,000 messages at peak | Kafka UI at `localhost:8090` |
| Memory stable over run | < 10% growth | Grafana dotnet runtime metrics |

### A.6 Automated Assertions (Playwright script: `full-day-sim.spec.ts`)

```typescript
// tests/e2e/full-day-sim.spec.ts
test('Full-day simulation completes with no integrity violations', async ({ page }) => {
  // 1. Start simulation
  await api.post('/api/simulation/start', { tableCount: 50, botsPerTable: 5,
                                             speedMultiplier: 24, fullDayMode: true });
  // 2. Connect as spectator to table 1
  await page.goto('http://localhost:5173/table/TABLE_ID_1');
  await signalR.invoke('JoinAsSpectator', 'TABLE_ID_1');

  // 3. Wait for compressed 24h (60 min wall time) or early-exit hook
  await page.waitForTimeout(60 * 60 * 1000); // 60 min

  // 4. Assert metrics
  const metrics = await api.get('/api/simulation/metrics');
  expect(metrics.handsCompleted).toBeGreaterThan(15_000);
  expect(metrics.avgActionLatencyMs).toBeLessThan(500);

  // 5. Assert integrity (zero violations logged)
  const logs = await getLogs('game-engine');
  expect(logs.filter(l => l.includes('INTEGRITY VIOLATION'))).toHaveLength(0);

  // 6. Assert leaderboard
  const board = await api.get('/api/leaderboard?metric=HandsPlayed&limit=50');
  expect(board.entries.length).toBeGreaterThan(20);
});
```

---

## Appendix B — Game Engine Fault-Proof & Integrity Tests

The game engine manages real money equivalent (chips). These tests verify it contains **no mathematical bugs, no unfair randomness, and no backdoors**. They form the foundation of player trust.

### B.1 Unit: `GameIntegrityVerifier` Tests

Add to `PokerPlatform.GameEngine.Tests`:

| Test ID | Test | What It Proves |
|---|---|---|
| INT-01 | `ChipConservation_HoldsAcross100Hands` | Total chips in = total chips out − rake, every hand |
| INT-02 | `NoDuplicateCards_AcrossFullDeck` | No card appears twice in hole + community cards |
| INT-03 | `PotBalance_MatchesSumOfBets` | Claimed pot == sum of `seat.CurrentBet` |
| INT-04 | `WinningsCannotExceedPot` | No player can receive more than the pot they are eligible for |
| INT-05 | `SidePotWinner_NeverReceivesPotTheyAreNotEligibleFor` | P1 (all-in at 50) cannot win a side pot where P2/P3 contributed extra |
| INT-06 | `AllIn_Player_ReceivesAtMostTheirCoveredContribution` | All-in player eligible only up to their bet × opponents |

### B.2 Statistical: Deck Fairness (Chi-Squared Test)

**Purpose:** Prove the CSPRNG shuffle produces an unbiased card distribution — no card is dealt more often than others.

**Method (xUnit theory test, N=100,000 shuffles):**
```
1. Shuffle deck 100,000 times
2. Record the position of each card across all shuffles
3. Chi-squared test: expected frequency = 100,000 ÷ 52
4. Reject if p-value < 0.001 (1-in-1000 false rejection rate)
```

| Test ID | Test | Expected |
|---|---|---|
| INT-07 | `DeckShuffle_IsStatisticallyUniform_ChiSquared` | p-value ≥ 0.001 — no card position bias |
| INT-08 | `DeckShuffle_ProducesAllPermutations_NeverSameOrder` | No two of 10,000 shuffles are identical (astronomically improbable with CSPRNG) |
| INT-09 | `DeckShuffle_UsesCSPRNG_NotSystemRandom` | Verify `RandomNumberGenerator.GetInt32` is called, not `System.Random` |

### B.3 Determinism & Replay

| Test ID | Test | What It Proves |
|---|---|---|
| INT-10 | `HandEvaluator_IsDeterministic` | Same 7 cards always produces the same `HandEvaluation` |
| INT-11 | `HandEvaluator_IsSymmetric_CardOrderDoesNotMatter` | Shuffling the input card list gives the same result |
| INT-12 | `PotCalculator_IsIdempotent` | Calling Calculate() twice with the same input returns identical pots |
| INT-13 | `NoPlayerId_DependentBehavior` | Replace all player GUIDs with new random ones — game outcome is statistically unchanged |

### B.4 Edge Cases & Boundary Conditions

| Test ID | Scenario | Expected |
|---|---|---|
| INT-14 | 9-way all-in (maximum players) | 1 main + up to 8 side pots; total pot preserved |
| INT-15 | All players all-in simultaneously | Hand resolves at showdown immediately |
| INT-16 | Two players with identical best hand | Pot is split exactly equally; remainder (1 cent) given to earliest position |
| INT-17 | Royal flush beats all other hands | Cannot be beaten; correct winner every time |
| INT-18 | Minimum valid game (2 players, 2 chips each) | Game completes; blinds posted correctly even if all-in |
| INT-19 | Raise exactly at minimum raise amount | Accepted; not rejected |
| INT-20 | Raise one cent below minimum | Rejected with `InvalidAction` |

### B.5 No Backdoors / Special Accounts

| Test ID | Test | What It Proves |
|---|---|---|
| INT-21 | `No_PlayerId_Receives_Special_Treatment` | Insert known GUIDs, run 10,000 hands — no GUID wins statistically more than expected |
| INT-22 | `Game_Engine_Has_No_Admin_Override_For_Cards` | No API endpoint or parameter can force a specific card to be dealt |
| INT-23 | `Hole_Cards_Not_Logged_In_Cleartext` | Scan service logs after 100 hands — no card values in log output |
| INT-24 | `Hand_History_Matches_Actual_Play` | Compare recorded `game_actions` against expected sequence from replay |

---

## Appendix C — Player Ranking Tests

### C.1 Unit Tests (add to `Player.Tests`)

| Test ID | Test | Expected |
|---|---|---|
| RK-01 | `HandCompleted_UpdatesWinRate_Correctly` | Player who wins 2 BB on a $1/$2 table gets +100 BB/100 for 1 hand |
| RK-02 | `WinRate_IsRunningAverage_NotReset` | After 100 hands, WinRateBb100 converges correctly |
| RK-03 | `LeaderboardEntry_Rank1_HasHighestScore` | Top entry has higher score than rank 2 |
| RK-04 | `PlayerRank_ReturnsNegative1_WhenNotRanked` | New player with no hands returns rank = -1 |
| RK-05 | `Leaderboard_AllMetrics_ReturnEntries` | WinRateBb100, TotalProfit, HandsPlayed all return valid results |

### C.2 Integration Tests (add to `IntegrationTests`)

| Test ID | Scenario | Steps | Expected |
|---|---|---|---|
| RI-01 | Leaderboard updates after hand completes | Complete 10 hands; GET /api/leaderboard | Players appear with non-zero scores |
| RI-02 | Ranking order is correct | P1 wins 100 hands; P2 wins 10; GET leaderboard | P1 ranks above P2 on TotalProfit |
| RI-03 | Player's own ranks returned correctly | Register, play 20 hands, GET /api/leaderboard/player/{id} | Correct rank on each metric |
| RI-04 | Redis leaderboard populated from Kafka consumer | Complete hand, verify Redis sorted set via redis-cli | `ZSCORE leaderboard:HandsPlayed {playerId}` ≥ 1 |

### C.3 E2E Tests (Playwright: `leaderboard.spec.ts`)

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-RK-01 | Leaderboard page loads | Navigate to /leaderboard | Table shows players with scores |
| E2E-RK-02 | Tab switching changes metric | Click "Total Profit" | Different ranking order shown |
| E2E-RK-03 | Rank updates during simulation | Start simulation, observe /leaderboard for 2 min | New entries appear; existing entries change score |
| E2E-RK-04 | Gold/silver/bronze medals for top 3 | Verify top 3 entries | 🥇🥈🥉 icons present |

---

## Appendix D — Spectator Mode Tests

### D.1 Integration Tests (add to `SignalR` integration tests)

| Test ID | Scenario | Expected |
|---|---|---|
| SP-01 | `JoinAsSpectator` receives all board events | `StreetAdvanced`, `PlayerActed`, `HandComplete` all received |
| SP-02 | Spectator does NOT receive hole cards | `CardsDealt` event not received by spectator connection |
| SP-03 | Spectator can join without being seated | No seat assignment; `SpectatorJoined` acknowledgement received |
| SP-04 | Multiple spectators on same table | All spectators receive same broadcast events simultaneously |
| SP-05 | Spectator can leave and rejoin | `LeaveTable`, then `JoinAsSpectator` again — events resume |

### D.2 E2E Tests (Playwright: `spectator.spec.ts`)

| Test ID | Flow | Steps | Expected |
|---|---|---|---|
| E2E-SP-01 | Watch a live hand as spectator | Open table URL without joining; start simulation | Community cards appear as streets advance |
| E2E-SP-02 | Spectator sees pot accumulate | Observe pot display during active hand | Pot increases after each bet |
| E2E-SP-03 | Spectator sees hand result | Wait for `HandComplete` | Winner highlighted; pot disappears |
| E2E-SP-04 | Multiple spectators see same events | Two browsers on same table | Both show identical board state |

---

## 11. Updated Recommended Test Execution Order

```mermaid
flowchart LR
    UNIT["1. Unit Tests\n51 → 100+\n~2min"]
    BUILD["2. CI Build Gates\n~2min"]
    INTEGRITY["3. Game Integrity\nB.1–B.5\n~5min"]
    INTEGRATION["4. Integration Tests\nTestcontainers\n~8min"]
    RANKING["5. Ranking Tests\nC.1–C.2\n~3min"]
    E2E["6. E2E + Spectator\nPlaywright\n~15min"]
    FULLDAY["7. Full-Day Simulation\n30–60min\nHuman observation"]
    PERF["8. Load Tests (k6)\n~45min"]
    SEC["9. Security Scan\nOWASP ZAP\n~15min"]
    CHAOS["10. Chaos Tests\nManual / k3d\n~2h"]

    UNIT --> BUILD --> INTEGRITY --> INTEGRATION --> RANKING --> E2E --> FULLDAY --> PERF --> SEC --> CHAOS
```

**Steps 1–6** run on every pull request.  
**Step 7** (Full-Day Simulation) runs before each release candidate — human operator required.  
**Steps 8–9** run nightly and on release candidates.  
**Step 10** runs manually before major releases.

---

## Live Integration & UI Test Suite (2026-11-28)

Runnable against the running dev stack. Run `./start-dev.sh --play` first.

### Smoke test script

```bash
#!/usr/bin/env bash
# Run from /home/jude/poker — requires the platform to be running
set -e
GW="http://localhost:5000"
RED='\033[0;31m'; GREEN='\033[0;32m'; NC='\033[0m'
pass() { echo -e "${GREEN}PASS${NC} $1"; }
fail() { echo -e "${RED}FAIL${NC} $1"; exit 1; }

# A1 — Register
RESP=$(curl -sf -X POST "$GW/api/auth/register" \
  -H "Content-Type: application/json" \
  -d '{"username":"smoketest","email":"smoke_'$RANDOM'@test.com","password":"Smoke1234!","displayName":"SmokeTest"}')
TOKEN=$(echo $RESP | python3 -c "import sys,json; print(json.load(sys.stdin)['accessToken'])")
USER_ID=$(echo $RESP | python3 -c "import sys,json; print(json.load(sys.stdin)['userId'])")
[ -n "$TOKEN" ] && pass "A1 Register" || fail "A1 Register"

# A3 — Token is valid JWT
EXP=$(echo $TOKEN | python3 -c "import sys,base64,json; p=sys.argv[1].split('.')[1]; p+='='*(-len(p)%4); print(json.loads(base64.b64decode(p))['exp'])" $TOKEN)
NOW=$(date +%s)
[ "$EXP" -gt "$NOW" ] && pass "A3 Token not expired" || fail "A3 Token not expired"

# B1 — List tables
COUNT=$(curl -sf "$GW/api/lobby/tables" -H "Authorization: Bearer $TOKEN" | python3 -c "import sys,json; print(len(json.load(sys.stdin)))")
[ "$COUNT" -gt 0 ] && pass "B1 List tables ($COUNT tables)" || fail "B1 List tables"

# B3 — Join table
TABLE_ID=$(curl -sf "$GW/api/lobby/tables" -H "Authorization: Bearer $TOKEN" | python3 -c "
import sys,json; d=json.load(sys.stdin)
t=next((x for x in d if x.get('seatsAvailable',0)>0),None)
print(t['id'] if t else '')")
[ -n "$TABLE_ID" ] && pass "B2 Free seat found on $TABLE_ID" || fail "B2 No free seats"

JOIN=$(curl -sf -o /dev/null -w "%{http_code}" -X POST "$GW/api/lobby/tables/$TABLE_ID/join" \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"buyIn":4000,"displayName":"SmokeTest"}')
[ "$JOIN" = "200" ] && pass "B3 Join table (HTTP $JOIN)" || fail "B3 Join table (HTTP $JOIN)"

# B6 — Seat appears in table data
SEATED=$(curl -sf "$GW/api/lobby/tables/$TABLE_ID" -H "Authorization: Bearer $TOKEN" | python3 -c "
import sys,json; d=json.load(sys.stdin)
ids=[s.get('playerId') for s in d.get('seats',[]) if s.get('playerId')]
print(len(ids))")
[ "$SEATED" -gt 0 ] && pass "B6 Seat persisted ($SEATED occupied)" || fail "B6 Seat not persisted"

# B7 — Leave table
LEAVE=$(curl -sf -o /dev/null -w "%{http_code}" -X POST "$GW/api/lobby/tables/$TABLE_ID/leave" \
  -H "Authorization: Bearer $TOKEN")
[ "$LEAVE" = "200" ] && pass "B7 Leave table (HTTP $LEAVE)" || fail "B7 Leave table (HTTP $LEAVE)"

# E1 — Profile auto-create
PROFILE=$(curl -sf "$GW/api/players/me" -H "Authorization: Bearer $TOKEN")
NAME=$(echo $PROFILE | python3 -c "import sys,json; print(json.load(sys.stdin).get('displayName',''))")
[ "$NAME" = "SmokeTest" ] && pass "E1 Profile auto-created (name=$NAME)" || fail "E1 Profile (got '$NAME')"

# F1 — Leaderboard returns data
LB=$(curl -sf "$GW/api/leaderboard?metric=HandsPlayed&limit=5" | python3 -c "
import sys,json; d=json.load(sys.stdin); print(len(d.get('entries',[])))")
[ "$LB" -gt 0 ] && pass "F1 Leaderboard has $LB entries" || fail "F1 Leaderboard empty"

# H1 — Simulation running
METRICS=$(curl -sf "http://localhost:5006/api/simulation/metrics")
TABLES=$(echo $METRICS | python3 -c "import sys,json; print(json.load(sys.stdin)['activeTables'])")
[ "$TABLES" -gt 0 ] && pass "H1 Simulation running ($TABLES active tables)" || fail "H1 Simulation not running"

# G3 — Relay events reaching game engine (non-zero count)
RELAY=$(grep -c "POST /api/games/internal" /home/jude/poker/.dev-logs/gameengine.log 2>/dev/null || echo 0)
[ "$RELAY" -gt 0 ] && pass "G3 Relay events flowing ($RELAY calls)" || fail "G3 No relay events"

echo ""
echo "All smoke tests passed."
```

Save as `scripts/smoke-test.sh` and run with `bash scripts/smoke-test.sh`.

### Manual UI checklist (browser at http://172.31.166.128:5173)

| # | Scenario | Expected |
|---|----------|----------|
| UI-1 | Register new account | Redirected to lobby; name in top-right |
| UI-2 | Open any table → Watch as Spectator | Table shows bots playing; community cards visible |
| UI-3 | Watch 2 hands | First hand: no winner overlay. After first GameStarted received, winner shown correctly |
| UI-4 | Open table → Take a Seat with valid buy-in | Seat fills with your name; stack shown |
| UI-5 | Click ← Lobby while seated | "Leave Table?" dialog appears over table |
| UI-6 | Click "Stay at Table" | Dialog closes; still seated |
| UI-7 | Click "Yes, Leave Table" | Navigates to lobby; seat cleared |
| UI-8 | Re-open same table | Seat is empty (you left); join dialog appears |
| UI-9 | Reload page while seated | Auto-enters player mode (no join dialog) |
| UI-10 | Leaderboard → all 3 tabs | Win Rate / Total Profit / Hands Played all show bot names |
| UI-11 | Click a leaderboard entry | Profile page shows (no "Player not found") |
| UI-12 | Click your name top-right | Your profile page shows with correct display name |
| UI-13 | Dealer avatar | Top-centre of table shows human avatar (lorelei/notionists) not a sign |
| UI-14 | Bot avatars | Each seat shows a DiceBear avatar (adventurer for even seats, avataaars for odd) |
| UI-15 | SB/BB badges | Correct seats show blue SB and orange BB after each hand |

### Known gaps (not yet testable)

- Human player dealing cards / receiving hole cards (requires game engine integration)
- Action buttons (Fold/Call/Check/Raise) for human players
- Multi-player human vs human at same table
