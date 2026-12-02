# Backend Components

---

## 1. Domain (`PokerPlatform.Domain`)

Shared value objects and enumerations with no external dependencies. Everything else references this project.

### Cards

```
Card (readonly record struct)
├── Rank : byte  (Two=2 … Ace=14)
├── Suit : byte  (Clubs=0, Diamonds=1, Hearts=2, Spades=3)
├── Index → int  (Suit*13 + Rank-2)
└── FromIndex(int) → Card
```

### Key Enumerations

| Enum | Values |
|---|---|
| `GameStatus` | `Waiting → Dealing → PreFlop → Flop → Turn → River → Showdown → Complete` |
| `ActionType` | `Fold, Check, Call, Raise, AllIn` |
| `HandRank` | `HighCard(1) … RoyalFlush(10)` |
| `TableType` | `Ring, Tournament, SitAndGo` |
| `TransactionType` | `Deposit, Withdrawal, BuyIn, CashOut, Rake` |
| `SimulationMode` | `Warmup, SteadyState, Spike, Drain, Chaos` |

---

## 2. Game Engine Core (`PokerPlatform.GameEngine.Core`)

The authoritative poker logic. **Stateful in-process** — `TableOrchestrator` (in the API layer) holds a live `GameStateMachine` per table in a `ConcurrentDictionary`. Each machine owns the deck, hole cards, community cards, street state, and all player stacks entirely in memory. Because state lives in-process, the Game Engine API cannot be horizontally scaled without sticky routing or an external state store; a single instance is sufficient for the current deployment.

### 2.1 Deck

```mermaid
sequenceDiagram
    participant Caller
    participant Deck
    participant CSPRNG as RandomNumberGenerator
    Caller->>Deck: new Deck()
    Deck->>CSPRNG: GetInt32() × 51 (Fisher-Yates)
    Note over Deck: 52-card array shuffled in-place
    Caller->>Deck: Deal() → Card
    Deck-->>Caller: _cards[_position++]
    Caller->>Deck: Burn()
    Note over Deck: Discards one card (poker protocol)
```

Shuffling uses `System.Security.Cryptography.RandomNumberGenerator.GetInt32()` — cryptographically secure, never `System.Random`.

### 2.2 Hand Evaluator

Evaluates the best 5-card hand from 2–7 cards using combination enumeration (C(7,5) = 21 max combos).

```mermaid
flowchart TD
    INPUT["IReadOnlyList&lt;Card&gt; (2–7 cards)"]
    COMBOS["GetCombinations(cards, 5)\nAll C(n,5) subsets"]
    EVAL["EvaluateFive(Card[5])\nSort by rank desc"]
    FLUSH{"isFlush?"}
    STRAIGHT{"isStraight?"}
    GROUPS["Group by Rank\norder by count desc"]
    RANK["Assign HandRank\n+ tiebreakers[]"]
    BEST["Return best HandEvaluation\n(IComparable)"]

    INPUT --> COMBOS --> EVAL
    EVAL --> FLUSH
    EVAL --> STRAIGHT
    EVAL --> GROUPS
    FLUSH & STRAIGHT & GROUPS --> RANK --> BEST
```

**Hand rank priority** (highest wins):

```
RoyalFlush > StraightFlush > FourOfAKind > FullHouse >
Flush > Straight > ThreeOfAKind > TwoPair > OnePair > HighCard
```

Ties are broken by the `Tiebreakers[]` array (rank values in significance order). The wheel straight (A-2-3-4-5) is handled explicitly with high rank = 5.

### 2.3 Pot Calculator

Builds main pot and side pots from seat states using a cap-and-subtract algorithm.

```mermaid
flowchart LR
    SEATS["SeatState[]\nCurrentBet per player"]
    SORT["Sort ascending\nby CurrentBet"]
    LOOP{"remaining\n> 0?"}
    CAP["cap = min bet remaining"]
    POT["pot = sum(min(bet, cap))\neligible = all contributors"]
    PUSH["pots.Add(PotResult)"]
    DEDUCT["Deduct cap from each\nRemove exhausted players"]
    OUT["IReadOnlyList&lt;PotResult&gt;"]

    SEATS --> SORT --> LOOP
    LOOP -- yes --> CAP --> POT --> PUSH --> DEDUCT --> LOOP
    LOOP -- no --> OUT
```

**Example** — P1 all-in at 50, P2 and P3 at 100:
- Pot 1 (main): 50×3 = 150, eligible: P1+P2+P3
- Pot 2 (side): 50×2 = 100, eligible: P2+P3 only

### 2.4 Game State Machine

The core Texas Hold'em engine. One instance per active table, managed by `TableOrchestrator`.

```mermaid
stateDiagram-v2
    [*] --> Waiting
    Waiting --> PreFlop : StartHand(dealerSeat)
    PreFlop --> Flop : all bets settled
    Flop --> Turn : all bets settled
    Turn --> River : all bets settled
    River --> Showdown : all bets settled
    PreFlop --> Showdown : all but one player folds
    Flop --> Showdown : all but one player folds
    Turn --> Showdown : all but one player folds
    River --> Showdown : all but one player folds
    Showdown --> Complete : winners determined
    Complete --> Waiting : next hand
```

**Action flow per street:**

```mermaid
sequenceDiagram
    participant P as Player
    participant SM as GameStateMachine
    participant EV as Event Bus

    SM->>EV: ActionRequired(playerId, validActions, timer)
    P->>SM: ApplyAction(playerId, Raise, 200)
    SM->>SM: Validate (min raise, timer, seat ownership)
    SM->>SM: Update seat.Stack, seat.CurrentBet, _currentBet
    SM->>EV: PlayerActed(playerId, Raise, 200)
    SM->>SM: IsRoundComplete()?
    alt round complete
        SM->>SM: AdvanceStreet()
        SM->>EV: StreetAdvanced(Flop, [card, card, card])
    else more action
        SM->>EV: ActionRequired(nextPlayerId, ...)
    end
```

**Action validation rules:**
- Minimum raise = `max(bigBlind, lastRaiseIncrement)`
- Cannot `Check` if facing a bet
- `AllIn` is always legal regardless of amount
- Action rejected if deadline has passed → auto-fold

---

## 3. Auth Service (`PokerPlatform.Auth.API`)

```mermaid
sequenceDiagram
    participant C as Client
    participant AC as AuthController
    participant UM as UserManager
    participant TS as TokenService
    participant DB as PostgreSQL

    C->>AC: POST /api/auth/login {email, password}
    AC->>UM: FindByEmailAsync(email)
    UM-->>AC: ApplicationUser
    AC->>UM: CheckPasswordAsync(user, password)
    UM-->>AC: true
    AC->>TS: GenerateTokensAsync(user)
    TS->>TS: Build JWT (sub, email, display_name, roles)\nHS256, 15 min expiry
    TS->>DB: INSERT RefreshToken (userId, token, expiresAt=+7d)
    TS-->>AC: (accessToken, refreshToken)
    AC-->>C: 200 { accessToken, refreshToken, userId, displayName }
```

**Refresh token flow:**

```mermaid
sequenceDiagram
    participant C as Client
    participant AC as AuthController
    participant TS as TokenService
    participant DB as PostgreSQL

    C->>AC: POST /api/auth/refresh {refreshToken}
    AC->>TS: ValidateRefreshTokenAsync(token)
    TS->>DB: SELECT WHERE token=? AND isRevoked=false AND expiresAt > NOW()
    DB-->>TS: RefreshToken record
    TS->>DB: UPDATE SET isRevoked=true
    TS-->>AC: ApplicationUser
    AC->>TS: GenerateTokensAsync(user)
    TS-->>AC: (newAccessToken, newRefreshToken)
    AC-->>C: 200 { ... }
```

**Security properties:**
- Refresh tokens are single-use and revoked on consumption
- Access tokens expire in 15 minutes
- Passwords hashed with `PasswordHasher<T>` (PBKDF2 + salt)
- All endpoints validate `ModelState` via `[Required]` / `[EmailAddress]` data annotations

---

## 4. Game Engine API (`PokerPlatform.GameEngine.API`)

Hosts the `TableOrchestrator` (singleton), `TableHub`, and `LobbyHub`.

### 4.1 Table Orchestrator

```mermaid
flowchart TD
    REQ["POST /api/games/{tableId}/action"]
    ORCH["TableOrchestrator\nConcurrentDictionary&lt;Guid, GameStateMachine&gt;"]
    GSM["GameStateMachine.ApplyAction()"]
    EVENT["GameEvent published\nvia OnEvent callback"]
    HUB["IHubContext&lt;TableHub&gt;\nBroadcast to SignalR group"]

    REQ --> ORCH --> GSM --> EVENT --> HUB
```

### 4.2 SignalR Hubs

**`TableHub`** — authenticated, one group per table:

```mermaid
flowchart LR
    subgraph Server
        HUB["TableHub"]
        ORCHTABLE["TableOrchestrator\nevent callback"]
    end

    subgraph ClientGroup["SignalR Group: table:{id}"]
        P1["Player 1\nWebSocket"]
        P2["Player 2\nWebSocket"]
        SP["Spectator\nWebSocket"]
    end

    ORCHTABLE -- CardsDealt → individual --> P1 & P2
    ORCHTABLE -- ActionRequired → group --> P1 & P2 & SP
    ORCHTABLE -- PlayerActed → group --> P1 & P2 & SP
    ORCHTABLE -- StreetAdvanced → group --> P1 & P2 & SP
    ORCHTABLE -- HandComplete → group --> P1 & P2 & SP
    P1 -- JoinTable / PostAction --> HUB
```

**Hole cards are sent only to the owning player** via `hub.Clients.User(playerId)`, never broadcast to the group.

**Redis backplane** (`Microsoft.AspNetCore.SignalR.StackExchangeRedis`) enables any pod in the cluster to broadcast to any connected client regardless of which pod the WebSocket is on.

---

## 5. Lobby Service (`PokerPlatform.Lobby.API`)

```mermaid
erDiagram
    TableEntity {
        Guid Id PK
        string Name
        TableType TableType
        TableStatus Status
        long SmallBlind
        long BigBlind
        long MinBuyIn
        long MaxBuyIn
        int MaxSeats
    }
    TableSeatEntity {
        Guid Id PK
        Guid TableId FK
        int SeatNumber
        Guid PlayerId "nullable"
        long Stack
        bool IsSittingOut
    }
    WaitlistEntry {
        Guid Id PK
        Guid TableId FK
        Guid PlayerId
        DateTime JoinedAt
    }
    TableEntity ||--o{ TableSeatEntity : "has seats"
    TableEntity ||--o{ WaitlistEntry : "has waitlist"
```

**Join table flow:**

```mermaid
sequenceDiagram
    participant C as Client
    participant LC as LobbyController
    participant DB as PostgreSQL

    C->>LC: POST /api/lobby/tables/{id}/join {buyIn, displayName, seatNumber?}
    LC->>DB: SELECT table + seats WHERE id=?
    LC->>LC: Check player not already seated
    LC->>LC: Find free seat (requested or any)
    alt no free seat
        LC-->>C: 409 Conflict
    else seat available
        LC->>DB: UPDATE seat SET playerId, stack, displayName
        LC-->>C: 200 { seatNumber }
    end
```

---

## 6. Payment Service (`PokerPlatform.Payment.API`)

### Provider Abstraction

```mermaid
classDiagram
    class IPaymentProvider {
        +string ProviderName
        +ChargeAsync(request) PaymentResult
        +RefundAsync(providerRef, amount) PaymentResult
        +CheckBalanceAsync(accountRef) BalanceCheckResult
    }
    class SimulatedCardProvider {
        +ProviderName = "SimulatedCard"
        -PassesLuhn(cardNumber) bool
        +ChargeAsync() 95% success, Luhn check
    }
    class SimulatedBankProvider {
        +ProviderName = "SimulatedBank"
        +ChargeAsync() 98% success, 2–5s delay
    }
    class SimulatedWalletProvider {
        +ProviderName = "SimulatedWallet"
        +ChargeAsync() always success, 50ms
    }
    IPaymentProvider <|.. SimulatedCardProvider
    IPaymentProvider <|.. SimulatedBankProvider
    IPaymentProvider <|.. SimulatedWalletProvider
```

### Deposit Flow

```mermaid
flowchart TD
    REQ["POST /api/cashier/deposit\n{amount, provider, paymentToken}"]
    AUTH{"Player\nself-excluded?"}
    LIMIT{"Daily limit\nexceeded?"}
    PROVIDER["IPaymentProvider.ChargeAsync()"]
    SUCCESS{"Success?"}
    DB["UPDATE account.chipBalance += amount\nINSERT Transaction(COMPLETED)"]
    KAFKA["Publish PaymentCompleted\nto Kafka"]
    RESP["200 { balance, providerRef }"]
    ERR["400 / 403"]

    REQ --> AUTH
    AUTH -- yes --> ERR
    AUTH -- no --> LIMIT
    LIMIT -- yes --> ERR
    LIMIT -- no --> PROVIDER
    PROVIDER --> SUCCESS
    SUCCESS -- no --> ERR
    SUCCESS -- yes --> DB --> KAFKA --> RESP
```

**Daily deposit limit:** $1,000/player/day, resets at midnight UTC. The `DailyResetAt` field on `AccountEntity` tracks the reset boundary without requiring a cron job.

---

## 7. Player Service (`PokerPlatform.Player.API`)

**Port:** `5004` · **Database:** `poker_player` (PostgreSQL) · **External:** Redis (leaderboard)

Manages player profiles, lifetime stats, and leaderboards. It is the only service that never touches game state directly — it derives everything from Kafka events published by the Game Engine.

### Data Model

```mermaid
erDiagram
    PlayerEntity {
        Guid   Id          PK
        string Username    UK
        string DisplayName
        string AvatarUrl   "nullable"
        string CountryCode "nullable (ISO 3166-1 alpha-2)"
        DateTime CreatedAt
    }
    PlayerStatsEntity {
        Guid    PlayerId    PK FK
        decimal Vpip        "voluntarily put $ in pre-flop %"
        decimal Pfr         "pre-flop raise %"
        decimal AggressionFactor
        decimal WinRateBb100 "running weighted average"
        int     TotalHandsPlayed
        DateTime UpdatedAt
    }
    PlayerEntity ||--|| PlayerStatsEntity : "has stats"
```

### REST Endpoints

| Method | Path | Auth | Description |
|---|---|---|---|
| `GET` | `/api/players/me` | JWT | Own profile + stats. Auto-creates record on first call using JWT claims. |
| `PUT` | `/api/players/me` | JWT | Update `DisplayName`, `AvatarUrl`, or `CountryCode`. |
| `GET` | `/api/players/{id}` | Public | Public profile + stats for any player. |
| `GET` | `/api/players/{id}/stats` | Public | Lifetime stats only. |
| `POST` | `/api/players/internal/upsert` | Internal | Called by Auth service on registration to sync the new account into the player DB. |
| `GET` | `/api/leaderboard` | Public | Top-N players by metric. Query params: `metric` (`WinRateBb100`\|`TotalProfit`\|`HandsPlayed`\|`Vpip`), `limit` (1–100, default 20). Resolves display names from PostgreSQL. |
| `GET` | `/api/leaderboard/player/{id}` | Public | All leaderboard ranks + scores for one player. |

### Stats Pipeline

```mermaid
sequenceDiagram
    participant GE as Game Engine
    participant Kafka as Kafka (game.hand.completed)
    participant HC as HandCompletedConsumer
    participant DB as PostgreSQL (poker_player)
    participant Redis as Redis (sorted sets)

    GE->>Kafka: Publish HandCompleted{results, bigBlind}
    HC->>Kafka: Consume (group: player-stats-updater)
    loop per HandResult
        HC->>DB: UPSERT PlayerStatsEntity (VPIP, PFR, WinRateBb100)
        HC->>Redis: ZINCRBY HandsPlayed +1
        HC->>Redis: ZINCRBY TotalProfit +netAmount
        HC->>Redis: ZADD WinRateBb100 (rolling weighted avg)
    end
```

The consumer uses `EnableAutoCommit = false` and commits only after every result is persisted, so a crash never loses a hand.

### Leaderboard Storage (Redis)

Each metric is a Redis sorted-set keyed `"{MetricName}"` (e.g. `"WinRateBb100"`). Members are player GUIDs; scores are doubles. `ZRANGEBYSCORE` / `ZRANK` give O(log N) rank lookups.

```
WinRateBb100   → { "player-guid": 42.3, ... }   higher = better
TotalProfit    → { "player-guid": 150000, ... }  cents
HandsPlayed    → { "player-guid": 847, ... }     count
Vpip           → { "player-guid": 28.5, ... }    percent
```

### Auto-create on First Visit

`GET /api/players/me` creates the `PlayerEntity` on demand using the `display_name` claim from the JWT. This means no explicit registration step is needed after Auth signup — the player record materialises the first time the profile page is viewed.

---

## 8. Simulation Engine (`PokerPlatform.Simulation.Worker`)

### Bot Architecture

```mermaid
classDiagram
    class BotProfileConfig {
        +string Name
        +double Vpip
        +double Pfr
        +double AggressionFactor
        +double BluffFrequency
        +int ActionDelayMinMs
        +int ActionDelayMaxMs
    }
    class BotPlayer {
        +Guid PlayerId
        +BotProfileConfig Profile
        +DecideActionAsync(validActions, callAmount, minRaise, maxRaise, handStrength) ActionType
    }
    class SimulationOrchestrator {
        -ConcurrentDictionary tables
        -long _handsCompleted
        +StartAsync(SimulationConfig)
        +Stop()
        +GetMetrics() SimulationMetrics
        -SpawnTable(config)
        -ProcessBotActionAsync(tableId, payload, speed)
    }
    BotProfileConfig --> BotPlayer
    BotPlayer --> SimulationOrchestrator
```

**Bot profiles:**

| Profile | VPIP | PFR | Aggression | Style |
|---|---|---|---|---|
| `Nit` | 12% | 8% | 1.2 | Very tight-passive |
| `Tag` | 22% | 18% | 2.5 | Tight-aggressive (optimal) |
| `Lag` | 42% | 32% | 3.0 | Loose-aggressive |
| `CallingStation` | 65% | 5% | 0.5 | Loose-passive |
| `Random` | 50% | 50% | 1.0 | Stress testing |

### Decision Logic

```mermaid
flowchart TD
    PAYLOAD["ActionRequiredPayload\n(validActions, callAmount, minRaise, maxRaise)"]
    DELAY["Await random delay\n(ActionDelayMinMs … ActionDelayMaxMs)"]
    NOBET{"Facing a bet?"}
    CHECK{"rand < Pfr\nor BluffFrequency?"}
    FOLD{"rand < foldThreshold\n= 1 - Vpip - handStrength×0.4"}
    AGGRESS{"handStrength > 0.8\nand rand < Aggression/10?"}
    ACT["Return (ActionType, amount)"]

    PAYLOAD --> DELAY --> NOBET
    NOBET -- no bet --> CHECK
    CHECK -- yes --> ACT
    CHECK -- no --> ACT
    NOBET -- facing bet --> FOLD
    FOLD -- yes --> ACT
    FOLD -- no --> AGGRESS
    AGGRESS -- yes --> ACT
    AGGRESS -- no --> ACT
```

### Simulation Modes

```mermaid
gantt
    title Simulation Lifecycle Example (Warmup → Steady → Spike → Drain)
    dateFormat X
    axisFormat %s

    section Tables Active
    Warmup (ramp 0→10)   :0, 5
    Steady State (10)    :5, 15
    Spike (jump to 20)   :15, 20
    Return to 10         :20, 25
    Drain (10→0)         :25, 30
```

**Speed multiplier:** All timers are divided by `speedMultiplier`. At 10×, 60 seconds of real poker plays in 6 seconds, enabling rapid load testing and demo scenarios.

---

## 9. Infrastructure Shared Library (`PokerPlatform.Infrastructure`)

### Kafka Helpers

```mermaid
classDiagram
    class KafkaProducer~TValue~ {
        -IProducer producer
        +PublishAsync(topic, key, value)
    }
    class KafkaConsumerWorker~TValue~ {
        +ExecuteAsync(CancellationToken)
        #HandleAsync(key, value, ct)*
    }
    <<abstract>> KafkaConsumerWorker
    KafkaConsumerWorker --|> BackgroundService
```

Consumer uses `EnableAutoCommit=false` and manually commits after successful `HandleAsync` — no message is lost if processing fails.

### Redis Cache

Wrapper over `StackExchange.Redis.IDatabase` with typed JSON serialization:

| Method | Redis op | Use case |
|---|---|---|
| `SetAsync<T>(key, value, expiry?)` | `SET EX` | Cache any serializable value |
| `GetAsync<T>(key)` | `GET` | Cache-aside read |
| `DeleteAsync(key)` | `DEL` | Cache invalidation |
| `IncrementAsync(key, by)` | `INCRBY` | Leaderboard scores, rate counters |
| `HashSetAsync(key, field, value)` | `HSET` | Per-field game state updates |
| `HashGetAsync(key, field)` | `HGET` | Read single game state field |

### Observability

```mermaid
flowchart LR
    SVC["Any Service\n(AddPokerObservability)"]
    TRACE["OpenTelemetry Tracing\nASP.NET Core + HttpClient"]
    METRICS["Metrics\nASP.NET Core + Runtime"]
    OTLP["OTLP Exporter\n→ Jaeger :4317"]
    PROM["/metrics endpoint\n→ Prometheus :9090"]
    GRAFANA["Grafana\nDashboards"]

    SVC --> TRACE --> OTLP
    SVC --> METRICS --> PROM --> GRAFANA
    OTLP --> GRAFANA
```

---

## 10. Kafka Topics & Event Flow

```mermaid
flowchart TD
    GAME["Game Engine"]
    PAY["Payment Service"]
    NOTIF["Notification Worker"]
    AUDIT["Audit Sink"]
    STATS["Player Stats"]

    GAME -- game.hand.completed --> NOTIF & STATS & AUDIT
    GAME -- game.state.snapshot --> NOTIF
    GAME -- game.action.audit --> AUDIT
    PAY -- payment.completed --> NOTIF & STATS
    PAY -- payment.initiated --> PAY
```

| Topic | Partitions | Key | Purpose |
|---|---|---|---|
| `game.hand.completed` | 50 | `tableId` | Triggers stats update, notifications, audit |
| `game.state.snapshot` | 100 | `tableId` | Real-time state broadcast via SignalR |
| `game.action.audit` | 100 | `tableId` | Immutable audit trail (async, after processing) |
| `payment.initiated` | 20 | `playerId` | Initiates async payment processing |
| `payment.completed` | 20 | `playerId` | Triggers balance notifications |

> **Note:** Player actions are submitted via direct REST `POST /api/games/{tableId}/action` → Game Engine (synchronous), **not** through Kafka, to meet the P99 < 150ms action latency target. Kafka is used only for outbound events after processing.

---

## 11. Database Schema Summary

```mermaid
erDiagram
    users {
        uuid id PK
        varchar username
        varchar email
        text password_hash
    }
    accounts {
        uuid id PK
        uuid player_id FK
        bigint chip_balance
        bigint real_balance
        bigint daily_deposited
    }
    transactions {
        uuid id PK
        uuid account_id FK
        varchar type
        bigint amount
        varchar status
        text provider_ref
    }
    tables {
        uuid id PK
        varchar name
        varchar table_type
        bigint small_blind
        bigint big_blind
    }
    table_seats {
        uuid id PK
        uuid table_id FK
        int seat_number
        uuid player_id "nullable"
        bigint stack
    }
    games {
        uuid id PK
        uuid table_id FK
        bigint hand_number
        varchar status
        jsonb community_cards
        bigint pot
    }
    game_actions {
        uuid id PK
        uuid game_id FK
        uuid player_id FK
        varchar action_type
        bigint amount
        varchar street
    }

    users ||--o{ accounts : "has"
    accounts ||--o{ transactions : "has"
    tables ||--o{ table_seats : "has"
    tables ||--o{ games : "plays"
    games ||--o{ game_actions : "records"
```

All monetary values are stored as **cents (integer)** — `$10.50` → `1050` — to avoid floating-point rounding errors.

---

## 12. Runtime Architecture (as-built)

### Process Map

```
Browser clients
      │  WebSocket (SignalR)
      │  REST (Axios)
      ▼
┌─────────────────────────────────┐
│  API Gateway (:5000)            │  YARP reverse proxy; routes by path prefix
│  /api/auth/*   → Auth    :5001  │
│  /api/games/*  → GameEng :5002  │
│  /hubs/*       → GameEng :5002  │  WebSocket upgrade
│  /api/lobby/*  → Lobby   :5003  │
│  /api/players/* → Player :5004  │
│  /api/cashier/* → Payment:5005  │
│  /api/simulation/* → Sim :5006  │
│  /api/leaderboard/* → Player    │
└─────────────────────────────────┘

┌──────────────────────────────────────────────────────────────────┐
│  Simulation Worker (:5006)                                        │
│                                                                   │
│  SimulationOrchestrator                                           │
│  ├── Table 1: GameStateMachine (in-memory) + N BotPlayer tasks   │
│  ├── Table 2: GameStateMachine (in-memory) + N BotPlayer tasks   │
│  └── ...                                                          │
│                                                                   │
│  Per event (OnEvent):                                             │
│    └── RelayEventAsync → HTTP POST → Game Engine /internal/event  │
│                                                                   │
│  Per human ActionRequired:                                        │
│    └── ProcessBotActionAsync waits 30s, then auto-folds           │
│                                                                   │
│  Per HoleCardsDealt:                                              │
│    └── Sends private CardsDealt via /internal/{tableId}/event/{pid}│
└──────────────────────┬───────────────────────────────────────────┘
                       │  HTTP relay (every game event)
                       ▼
┌──────────────────────────────────────────────────────────────────┐
│  Game Engine API (:5002)                                          │
│                                                                   │
│  TableStateCache  — caches last GameStarted, StreetAdvanced,     │
│                     ActionRequired per table for new joiners      │
│                                                                   │
│  SignalR hub (/hubs/table)                                        │
│  ├── JoinTable(tableId)        → joins table:{id} group          │
│  ├── JoinAsSpectator(tableId)  → joins table:{id} group + sends  │
│  │                                snapshot from cache            │
│  └── broadcasts: GameStarted, PlayerActed, StreetAdvanced,       │
│       HandComplete, ActionRequired, CardsDealt (private)         │
│                                                                   │
│  POST /api/games/{id}/action   → ApplyAction on local machine    │
│  (if table not found locally)  → forwards to Simulation Worker   │
└──────────────────────────────────────────────────────────────────┘
```

### Single-Process Limitations

- All game state is **in-memory** in the Simulation Worker; restarting loses all running hands
- **No horizontal scaling**: one Simulation Worker serves all tables; one Game Engine serves all SignalR connections
- Bot decisions run as async `Task`s sharing the .NET thread pool; CPU contention at high table counts
- The HTTP relay between Simulation → Game Engine adds ~1–5ms per event

### Production Scale Path

| Concern | Current (MVP) | Production approach |
|---------|---------------|---------------------|
| Game state persistence | In-memory | Redis HASH per table |
| Multi-instance game engine | Not supported | Redis SignalR backplane (re-enable `AddStackExchangeRedis`) |
| Table sharding | Single process | Kafka topic per table; per-table consumer |
| Bot simulation | Same process as relay | Separate microservice; communicate via Kafka |
| Hand replay / audit | None | Write `HandCompletePayload` to MinIO as JSON |

---

## 13. Play Mode vs Simulation Mode

The platform supports two runtime modes, controlled by the startup script flag:

### Play Mode (`./start-dev.sh --play`)

```
Simulation: started with PlayMode=true, TableCount=0
→ SimulationOrchestrator._isPlayMode = true
→ SetupTablesAsync is skipped — no global bots
→ Regular lobby tables are bot-free (humans only)
→ Practice tables: created via POST /api/lobby/practice/create
    - LobbyController creates table with TableType=Practice
    - Calls POST /api/simulation/tables/{id}/start-practice?botCount=N
    - SimulationOrchestrator.StartPracticeTableAsync spawns N bots
      for that specific table only
```

### Simulation Mode (`./start-dev.sh`)

```
Simulation: started with PlayMode=false, TableCount=10, BotsPerTable=4, Speed=10×
→ LobbyBridge.SetupTablesAsync joins 4 bots into each Ring table
→ RunTableLoopAsync runs for all 10 tables concurrently
→ GetHumanSeatsAsync is called before each hand to sync human players
→ Practice tables are skipped (filtered by tableType=Practice)
```

### Mode Detection

Frontend reads `GET /api/simulation/metrics` → `isPlayMode` field.
- Lobby shows blue "Simulation Mode" banner when `isPlayMode=false`
- Admin dashboard disables global sim controls when `isPlayMode=true`

---

## 14. Human Player Integration

When a human joins a simulation-managed table:

1. `POST /api/lobby/tables/{id}/join` → seat recorded in Lobby DB
2. `LobbyController.NotifyPlayerJoinedAsync` → relays `PlayerJoined` event to Game Engine
3. Before the NEXT hand: `SimulationOrchestrator.GetHumanSeatsAsync` queries Lobby
4. `machine.JoinSeat(new SeatState { PlayerId = human.Id, ... })` adds human to `GameStateMachine._seats`
5. When `ActionRequired` fires for the human: `ProcessBotActionAsync` returns early (not in bots list)
6. Human's browser receives `ActionRequired` via SignalR → `BettingControls` shows Fold/Check/Call/Raise
7. Human submits action → `POST /api/games/{id}/action` → Game Engine → forwarded to Simulation
8. `SimulationOrchestrator.ApplyHumanAction` → `machine.ApplyAction(humanId, action, amount)`

**When human leaves mid-hand:** `machine.LeaveSeat(id)` sets `IsSittingOut=true`. Action loop skips them. Next hand: they're fully removed from `_seats`.

**Token expiry:** Access tokens last 8 hours. SignalR uses `accessTokenFactory` with auto-refresh so connections survive token rotation without reconnecting.

---

## 15. Observability Stack

| Tool | URL | Auth | Purpose |
|------|-----|------|---------|
| Grafana | `:3001` | Anonymous (Viewer) | Dashboards: Service Health, Simulation |
| Prometheus | `:9090` | None | Metrics scraping via blackbox exporter |
| Blackbox Exporter | `:9115` | None | Probes `/health/live` on each service |
| Jaeger | `:16686` | None | Distributed tracing (no traces yet — OTLP not wired) |
| Kafka UI | `:8090` | None | Kafka topic/consumer-group inspection |
| MinIO | `:9001` | `poker_admin` / `poker_minio_pass` | S3-compatible object store (not yet used by platform) |
| Vault | `:8200` | Token: `dev-root-token` | Secrets management (not yet used by platform) |

### Why Prometheus shows HTTP 200 but no .NET metrics

The `.NET` services expose health checks (`/health/live`) but **not** a Prometheus `/metrics` endpoint. The platform uses the **blackbox exporter** pattern — Prometheus probes each service's health endpoint and records `probe_success{instance=...}` (1=UP, 0=DOWN) and `probe_duration_seconds`. Adding real .NET metrics requires the `OpenTelemetry.Exporter.Prometheus.AspNetCore` NuGet package and `app.UseOpenTelemetryPrometheusScrapingEndpoint()` in each service's `Program.cs`.
