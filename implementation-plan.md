# Online Poker Platform — Implementation Plan

## 1. Tech Stack

Derived from the three relevant job specs (Principal C#.NET, Senior C#.NET, Principal Front-End Engineer — C++ role excluded).

| Layer | Technology | Rationale |
|---|---|---|
| **Backend language** | C# / .NET 11 (current) | Mandated by all three C# JDs; .NET 11 is the current release (Nov 2026) |
| **Backend framework** | ASP.NET Core 11 | Web API, SignalR, middleware pipeline |
| **API styles** | REST + GraphQL (Hot Chocolate) | JDs specify both REST APIs and GraphQL integration experience |
| **Real-time transport** | ASP.NET Core SignalR over WebSockets | Native .NET, horizontal scale via Redis backplane |
| **Frontend web** | React 18 + TypeScript + Vite | JD specifies React, TypeScript/JavaScript proficiency |
| **Frontend mobile** | React Native + TypeScript | JD specifies React Native for cross-platform mobile |
| **State management** | Zustand (web) / Redux Toolkit (mobile) | Lightweight for web; RTK suits complex mobile state |
| **Primary database** | PostgreSQL 17 | JDs require strong SQL, data modelling, performance optimisation |
| **Cache / session** | Redis 7 (Cluster mode) | JDs: caching layer; also used as SignalR backplane and pub/sub |
| **Message broker** | Apache Kafka | Event-driven architecture (mandated in JDs), high throughput for game events at scale |
| **API Gateway** | YARP (Yet Another Reverse Proxy) | Native .NET reverse proxy; routing, rate-limiting, auth |
| **Container runtime** | Docker + Kubernetes (K8s) | Cloud deployment, horizontal scaling, production operations |
| **Load balancer** | NGINX Ingress (K8s) + AWS ALB | Layer 7 routing, sticky sessions for WebSocket affinity |
| **Service mesh** | Linkerd (lightweight) | mTLS between services, observability, retries |
| **Auth** | ASP.NET Core Identity + JWT + OAuth2 | Secure software development (JD requirement) |
| **ORM** | Entity Framework Core 11 + Dapper | EF Core for schema management; Dapper for high-performance read queries |
| **Testing** | xUnit + Moq + Testcontainers | JDs: automated testing, unit, integration testing |
| **CI/CD** | GitHub Actions | JDs: CI/CD pipelines, modern development pipelines |
| **Observability** | OpenTelemetry + Grafana + Prometheus + Loki | Production operations, performance monitoring |
| **Object storage** | MinIO (S3-compatible) | Hand history storage for replay; local dev via Docker; S3 in production |
| **Secrets management** | HashiCorp Vault | Secure software development practices |

---

## 2. System Architecture

### 2.1 High-Level Diagram

```mermaid
graph TD
    subgraph Clients
        WEB[React Web Client]
        MOB[React Native Mobile]
    end

    subgraph Edge
        CDN[CDN - Static Assets]
        ALB[AWS ALB / NGINX Ingress]
    end

    subgraph API_Gateway
        GW[YARP API Gateway\nRate Limiting · Auth · Routing]
    end

    subgraph Services
        AUTH[Auth Service]
        LOBBY[Lobby Service]
        GAME[Game Engine Service]
        PLAYER[Player Service]
        PAY[Payment Service - Simulated]
        NOTIF[Notification Service]
        SIM[Simulation Engine]
        TOURNEY[Tournament Service]
    end

    subgraph RealTime
        HUB[SignalR Hub Cluster]
    end

    subgraph Data
        PG[(PostgreSQL\nPrimary + Read Replicas)]
        REDIS[(Redis Cluster\nCache + Pub/Sub + SignalR Backplane)]
        KAFKA[Apache Kafka\nGame Events · Payments · Audit]
    end

    subgraph Infra
        K8S[Kubernetes\nHPA · Health Checks · Pod Autoscaling]
        OBS[OpenTelemetry → Grafana/Prometheus/Loki]
        VAULT[HashiCorp Vault]
    end

    WEB --> CDN
    MOB --> ALB
    CDN --> ALB
    ALB --> GW
    GW --> AUTH
    GW --> LOBBY
    GW --> GAME
    GW --> PLAYER
    GW --> PAY
    GW --> HUB
    GAME --> HUB
    GAME --> KAFKA
    GAME --> REDIS
    GAME --> PG
    LOBBY --> PG
    LOBBY --> REDIS
    PAY --> KAFKA
    PAY --> PG
    PLAYER --> PG
    AUTH --> PG
    NOTIF --> KAFKA
    NOTIF --> HUB
    SIM --> GAME
    SIM --> LOBBY
    KAFKA --> OBS
    Services --> VAULT
```

### 2.2 Microservices Boundaries

| Service | Responsibility | Owned Data |
|---|---|---|
| **Auth Service** | Registration, login, JWT issuance, refresh tokens, MFA | `users`, `sessions`, `roles` |
| **Player Service** | Player profile, stats, preferences, avatar | `players`, `player_stats` |
| **Lobby Service** | Table listings, filters, ring game / tournament lobby | `tables`, `waitlists` |
| **Game Engine** | Poker state machine, hand logic, pot calculation, timer management | `games`, `hands`, `actions` |
| **Payment Service** | Chip balance, deposits, withdrawals, transaction ledger (simulated providers) | `accounts`, `transactions`, `ledger` |
| **Notification Service** | Push notifications, in-app alerts, email (via queue) | `notifications` |
| **Tournament Service** | Tourney registration, blind schedules, payout structures | `tournaments`, `registrations` |
| **Simulation Engine** | Bot players, synthetic load generation, metrics reporting | Stateless; reads/writes through Game Engine API |

---

## 3. Repository Structure

Monorepo managed with `.NET` solution files and `pnpm` workspaces.

```
/poker-platform
├── src/
│   ├── backend/
│   │   ├── PokerPlatform.sln
│   │   ├── Gateway/                        # YARP API Gateway
│   │   ├── Services/
│   │   │   ├── Auth/
│   │   │   │   ├── PokerPlatform.Auth.API/
│   │   │   │   └── PokerPlatform.Auth.Core/
│   │   │   ├── GameEngine/
│   │   │   │   ├── PokerPlatform.GameEngine.API/
│   │   │   │   ├── PokerPlatform.GameEngine.Core/   # poker logic, state machine
│   │   │   │   └── PokerPlatform.GameEngine.Tests/
│   │   │   ├── Lobby/
│   │   │   ├── Player/
│   │   │   ├── Payment/
│   │   │   ├── Notification/
│   │   │   ├── Tournament/
│   │   │   └── Simulation/
│   │   ├── Shared/
│   │   │   ├── PokerPlatform.Domain/        # shared domain models, enums
│   │   │   ├── PokerPlatform.Contracts/     # Kafka event contracts (Avro/JSON)
│   │   │   ├── PokerPlatform.Infrastructure/ # EF Core, Redis, Kafka base classes
│   │   │   └── PokerPlatform.SignalR/        # SignalR hub definitions
│   ├── frontend/
│   │   ├── web/                             # React + Vite
│   │   │   ├── src/
│   │   │   │   ├── components/
│   │   │   │   │   ├── table/               # PokerTable, CardDisplay, ChipStack
│   │   │   │   │   ├── lobby/               # TableList, Filters, QuickSeat
│   │   │   │   │   ├── auth/
│   │   │   │   │   └── cashier/             # Deposit, Withdraw, Balance
│   │   │   │   ├── hooks/
│   │   │   │   ├── stores/                  # Zustand stores
│   │   │   │   ├── api/                     # REST + GraphQL clients
│   │   │   │   └── signalr/                 # SignalR connection manager
│   │   └── mobile/                          # React Native
│   │       ├── src/
│   │       │   ├── screens/
│   │       │   ├── components/
│   │       │   └── store/                   # Redux Toolkit slices
├── infra/
│   ├── docker/
│   │   ├── docker-compose.yml               # local dev full stack
│   │   └── docker-compose.simulation.yml    # simulation mode
│   ├── k8s/
│   │   ├── namespaces/
│   │   ├── deployments/
│   │   ├── services/
│   │   ├── ingress/
│   │   ├── hpa/                             # Horizontal Pod Autoscaler configs
│   │   └── configmaps/
│   ├── kafka/
│   │   └── topics.yaml
│   └── terraform/                           # cloud infrastructure as code
├── docs/
│   └── (job specs + architecture docs)
├── .github/
│   └── workflows/
│       ├── ci.yml
│       ├── cd-staging.yml
│       └── cd-production.yml
└── project.md
```

---

## 4. Database Schema

### 4.1 Core Tables (PostgreSQL)

```sql
-- Auth
CREATE TABLE users (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    username    VARCHAR(50) UNIQUE NOT NULL,
    email       VARCHAR(255) UNIQUE NOT NULL,
    password_hash TEXT NOT NULL,
    created_at  TIMESTAMPTZ DEFAULT NOW(),
    is_active   BOOLEAN DEFAULT TRUE
);

-- Players
CREATE TABLE players (
    id          UUID PRIMARY KEY REFERENCES users(id),
    display_name VARCHAR(50) NOT NULL,
    avatar_url  TEXT,
    country_code CHAR(2),
    total_hands_played INT DEFAULT 0,
    created_at  TIMESTAMPTZ DEFAULT NOW()
);

CREATE TABLE player_stats (
    player_id   UUID PRIMARY KEY REFERENCES players(id),
    vpip        NUMERIC(5,2),   -- voluntarily put money in pot %
    pfr         NUMERIC(5,2),   -- pre-flop raise %
    aggression_factor NUMERIC(5,2),
    win_rate_bb100 NUMERIC(8,4), -- big blinds per 100 hands
    updated_at  TIMESTAMPTZ DEFAULT NOW()
);

-- Accounts / Payments
CREATE TABLE accounts (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    player_id   UUID UNIQUE NOT NULL REFERENCES players(id),
    chip_balance BIGINT NOT NULL DEFAULT 0,  -- stored in cents
    real_balance BIGINT NOT NULL DEFAULT 0,  -- simulated fiat in cents
    updated_at  TIMESTAMPTZ DEFAULT NOW()
);

CREATE TABLE transactions (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    account_id  UUID NOT NULL REFERENCES accounts(id),
    type        VARCHAR(20) NOT NULL,  -- DEPOSIT, WITHDRAWAL, BUY_IN, CASH_OUT, RAKE
    amount      BIGINT NOT NULL,
    status      VARCHAR(20) NOT NULL,  -- PENDING, COMPLETED, FAILED
    provider_ref TEXT,                  -- simulated provider transaction ID
    created_at  TIMESTAMPTZ DEFAULT NOW()
);

-- Lobby / Tables
CREATE TABLE tables (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name        VARCHAR(100) NOT NULL,
    game_type   VARCHAR(20) NOT NULL DEFAULT 'TEXAS_HOLDEM',
    table_type  VARCHAR(20) NOT NULL,  -- RING, TOURNAMENT, SIT_AND_GO
    min_buyin   BIGINT NOT NULL,
    max_buyin   BIGINT NOT NULL,
    small_blind BIGINT NOT NULL,
    big_blind   BIGINT NOT NULL,
    max_seats   SMALLINT NOT NULL DEFAULT 9,
    status      VARCHAR(20) NOT NULL DEFAULT 'WAITING',  -- WAITING, RUNNING, CLOSED
    created_at  TIMESTAMPTZ DEFAULT NOW()
);

CREATE TABLE table_seats (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    table_id    UUID NOT NULL REFERENCES tables(id),
    seat_number SMALLINT NOT NULL,
    player_id   UUID REFERENCES players(id),
    stack       BIGINT DEFAULT 0,
    is_sitting_out BOOLEAN DEFAULT FALSE,
    UNIQUE (table_id, seat_number)
);

-- Game Engine
CREATE TABLE games (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    table_id    UUID NOT NULL REFERENCES tables(id),
    hand_number BIGINT NOT NULL,
    status      VARCHAR(20) NOT NULL,  -- DEALING, PREFLOP, FLOP, TURN, RIVER, SHOWDOWN, COMPLETE
    community_cards JSONB,
    pot         BIGINT NOT NULL DEFAULT 0,
    side_pots   JSONB,
    dealer_seat SMALLINT NOT NULL,
    started_at  TIMESTAMPTZ DEFAULT NOW(),
    ended_at    TIMESTAMPTZ
);

CREATE TABLE game_actions (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    game_id     UUID NOT NULL REFERENCES games(id),
    player_id   UUID NOT NULL REFERENCES players(id),
    action_type VARCHAR(20) NOT NULL,  -- FOLD, CHECK, CALL, RAISE, ALL_IN
    amount      BIGINT DEFAULT 0,
    street      VARCHAR(10) NOT NULL,  -- PREFLOP, FLOP, TURN, RIVER
    sequence    INT NOT NULL,
    acted_at    TIMESTAMPTZ DEFAULT NOW()
);

CREATE TABLE game_results (
    id          UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    game_id     UUID NOT NULL REFERENCES games(id),
    player_id   UUID NOT NULL REFERENCES players(id),
    hole_cards  JSONB NOT NULL,
    hand_rank   VARCHAR(30),     -- ROYAL_FLUSH, STRAIGHT_FLUSH, etc.
    net_amount  BIGINT NOT NULL, -- positive = won, negative = lost
    rake_paid   BIGINT DEFAULT 0,
    is_winner   BOOLEAN NOT NULL
);
```

### 4.2 Indexes

```sql
-- Performance-critical indexes
CREATE INDEX idx_games_table_status ON games(table_id, status);
CREATE INDEX idx_game_actions_game_id ON game_actions(game_id, sequence);
CREATE INDEX idx_transactions_account ON transactions(account_id, created_at DESC);
CREATE INDEX idx_tables_status_type ON tables(status, table_type);
CREATE INDEX idx_table_seats_table ON table_seats(table_id);
CREATE INDEX idx_player_stats_winrate ON player_stats(win_rate_bb100 DESC);
```

### 4.3 Redis Data Structures

| Key Pattern | Type | TTL | Purpose |
|---|---|---|---|
| `session:{userId}` | Hash | 24h | JWT session data |
| `table:{tableId}:state` | Hash | None (evict on close) | Live game state |
| `table:{tableId}:players` | Set | None | Seated player IDs |
| `lobby:tables` | Sorted Set (score=player_count) | 5s | Lobby table list cache |
| `player:{playerId}:balance` | String | 30s | Cached chip balance |
| `rate:{ip}:api` | String (counter) | 60s | API rate limiting |
| `signalr:backplane` | Pub/Sub channels | — | SignalR horizontal scaling |
| `sim:metrics` | Hash | 10s | Simulation dashboard counters |

---

## 5. Game Engine — Core Logic

The Game Engine is the most critical service. It runs a strict state machine per table.

### 5.1 State Machine

```
IDLE → DEALING → PREFLOP → FLOP → TURN → RIVER → SHOWDOWN → COMPLETE → IDLE
                     ↑___________________________________|  (if all fold early)
```

### 5.2 Key Components (C# .NET)

**`Deck` class**
- 52-card deck with cryptographically secure Fisher-Yates shuffle using `System.Security.Cryptography.RandomNumberGenerator`
- Burn card protocol

**`HandEvaluator` class**
- 7-card hand evaluation (2 hole + up to 5 community)
- Lookup-table approach for O(1) hand ranking
- Supports: Royal Flush, Straight Flush, Four of a Kind, Full House, Flush, Straight, Three of a Kind, Two Pair, Pair, High Card
- Kicker resolution

**`PotCalculator` class**
- Main pot construction
- Side pot creation for all-in players
- Rake calculation (configurable %; capped per hand)

**`GameStateMachine` class**
- Accepts player actions (Fold, Check, Call, Raise, All-In)
- Validates action legality (minimum raise rules, timing)
- Advances betting round when all active players have acted
- Manages action timers (default 30s per player; configurable)

**`TableOrchestrator` class**
- Manages multiple `GameStateMachine` instances
- Handles sit-down / stand-up / sit-out between hands
- Posts blinds, manages dealer button rotation

### 5.3 Action Validation Rules

- Minimum raise = max(big blind, previous raise increment)
- Cannot check if facing a bet
- Cannot raise below minimum raise size
- All-in is always legal
- Action must be received within the action timer window

### 5.4 Hand History

Every completed hand is serialised to a `HandHistoryRecord` JSON document and published to Kafka topic `game.hand.completed`, then asynchronously persisted to PostgreSQL and an S3-compatible object store for replays.

---

## 6. Real-Time Communication (SignalR)

### 6.1 Hub Design

**`TableHub`** (path: `/hubs/table`)
- Groups: one SignalR group per `tableId`
- Spectator group: `spectators:{tableId}` (read-only events)
- Server → Client events:

| Event | Payload | Recipients |
|---|---|---|
| `GameStarted` | hand number, dealer seat, blind levels | All at table |
| `CardsDealt` | hole cards (private per player) | Individual player only |
| `ActionRequired` | player ID, valid actions, amounts, timer | All at table |
| `PlayerActed` | player ID, action, amount | All at table |
| `StreetAdvanced` | street name, community cards | All at table |
| `PotUpdated` | pot amounts, side pots | All at table |
| `HandComplete` | winners, amounts, hand ranks (cards revealed) | All at table |
| `PlayerJoined` | seat number, player info, stack | All at table |
| `PlayerLeft` | seat number, player ID | All at table |
| `TableClosed` | reason | All at table |
| `BalanceUpdated` | new balance | Individual player only |

- Client → Server events: `JoinTable`, `LeaveTable`, `PostAction`

**`LobbyHub`** (path: `/hubs/lobby`)
- Server → Client: `TableUpdated` (player count, status changes broadcast every 2s)

### 6.2 Scaling SignalR

- Redis backplane (`Microsoft.AspNetCore.SignalR.StackExchangeRedis`) enables any pod to broadcast to any connected client
- Kubernetes: SignalR pods behind NGINX with sticky sessions (`nginx.ingress.kubernetes.io/affinity: cookie`)
- Each SignalR pod handles ~5,000 concurrent WebSocket connections

---

## 7. API Design

### 7.1 REST Endpoints (via API Gateway)

```
Auth Service
  POST   /api/auth/register
  POST   /api/auth/login
  POST   /api/auth/refresh
  POST   /api/auth/logout

Player Service
  GET    /api/players/me
  PUT    /api/players/me
  GET    /api/players/{id}/stats
  GET    /api/players/{id}/history

Lobby Service
  GET    /api/lobby/tables?type=RING&stakes=low&seats=available
  GET    /api/lobby/tables/{id}
  POST   /api/lobby/tables/{id}/join
  POST   /api/lobby/tables/{id}/leave
  GET    /api/lobby/waitlist/{tableId}

Game Engine
  GET    /api/games/{tableId}/current
  POST   /api/games/{tableId}/action       { actionType, amount }
  GET    /api/games/history/{handId}

Payment Service
  GET    /api/cashier/balance
  POST   /api/cashier/deposit              { amount, provider, paymentToken }
  POST   /api/cashier/withdraw             { amount, destination }
  GET    /api/cashier/transactions?page=&limit=

Tournament Service
  GET    /api/tournaments
  GET    /api/tournaments/{id}
  POST   /api/tournaments/{id}/register
  POST   /api/tournaments/{id}/unregister

Simulation Engine (internal / admin only)
  POST   /api/simulation/start             { tableCount, botsPerTable, speedMultiplier }
  POST   /api/simulation/stop
  GET    /api/simulation/metrics
```

### 7.2 GraphQL Schema (Hot Chocolate)

```graphql
type Query {
  player(id: ID!): Player
  lobbyTables(filter: TableFilter): [Table!]!
  handHistory(playerId: ID!, page: Int, limit: Int): HandHistoryConnection!
  leaderboard(metric: LeaderboardMetric!, limit: Int = 20): [LeaderboardEntry!]!
}

type Subscription {
  lobbyUpdated: LobbySnapshot!
  tableUpdated(tableId: ID!): TableEvent!
}

type Player {
  id: ID!
  displayName: String!
  stats: PlayerStats!
  balance: Balance!
}

type PlayerStats {
  vpip: Float!
  pfr: Float!
  aggressionFactor: Float!
  winRateBb100: Float!
  totalHandsPlayed: Int!
}

type Table {
  id: ID!
  name: String!
  gameType: GameType!
  blinds: Blinds!
  playerCount: Int!
  maxSeats: Int!
  status: TableStatus!
}
```

---

## 8. Payment Layer (Simulated)

### 8.1 Architecture

The payment service exposes a provider abstraction that can be swapped at runtime. All providers are **simulated** — no real financial transactions occur.

```csharp
public interface IPaymentProvider
{
    string ProviderName { get; }
    Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct);
    Task<PaymentResult> RefundAsync(string providerRef, long amount, CancellationToken ct);
    Task<BalanceCheckResult> CheckBalanceAsync(string accountRef, CancellationToken ct);
}
```

### 8.2 Simulated Providers

| Provider | Behaviour |
|---|---|
| `SimulatedCardProvider` | Accepts any card number matching Luhn algorithm; random success/fail (95%/5%) |
| `SimulatedBankProvider` | Bank transfer simulation; 2–5 second artificial delay; random failure (2%) |
| `SimulatedWalletProvider` | Instant settlement; always succeeds for MVP |

### 8.3 Flow

```
Client → POST /api/cashier/deposit
  → Payment Service validates request
  → Calls IPaymentProvider.ChargeAsync()
  → On success: credits account.chip_balance via atomic DB transaction
  → Publishes PaymentCompleted event to Kafka
  → Returns updated balance to client
```

Withdrawals are queued and "processed" asynchronously (simulated T+1 delay).

### 8.4 Responsible Gambling Controls (MVP)

- Daily deposit limit per player (configurable)
- Self-exclusion flag on player record
- Session time limit warnings via SignalR

---

## 9. Caching Strategy

| Data | Cache Location | Strategy | Invalidation |
|---|---|---|---|
| Active game state | Redis Hash (`table:{id}:state`) | Write-through on every action | Deleted when hand completes |
| Lobby table list | Redis Sorted Set | Refresh every 2s via background service | TTL 5s |
| Player chip balance | Redis String | Read-through; write-on-transaction | TTL 30s; invalidated on transaction |
| Player profile | Redis Hash | Cache-aside | TTL 300s; invalidated on update |
| JWT blacklist | Redis Set | Write on logout/revoke | TTL = token expiry |
| Hand history (recent) | Redis List | Write-behind | TTL 1h |
| Leaderboard | Redis Sorted Set | Incremented on hand complete | Recomputed every 5min |

---

## 10. Messaging (Apache Kafka)

### 10.1 Topics

| Topic | Partitions | Key | Consumers |
|---|---|---|---|
| `game.hand.completed` | 50 | `tableId` | Notification, Stats, Audit |
| `game.state.snapshot` | 100 | `tableId` | SignalR Hub (broadcast) |
| `game.action.audit` | 100 | `tableId` | Audit log sink only (written async after Game Engine processes action) |
| `payment.initiated` | 20 | `playerId` | Payment Service |
| `payment.completed` | 20 | `playerId` | Player Service, Notification |
| `player.session.started` | 20 | `playerId` | Analytics, Audit |
| `audit.events` | 10 | `eventType` | Audit log sink (append-only) |
| `simulation.commands` | 5 | `simulationId` | Simulation Engine |

> **Design note**: Player actions are submitted directly via REST (`POST /api/games/{tableId}/action`) to the Game Engine for synchronous processing, keeping action latency within the P99 <150ms target. Kafka is only on the outbound path (Game Engine publishes events after processing). The `game.action.audit` topic receives a copy asynchronously for audit and replay purposes only.

### 10.2 Event Contracts (C# Records)

```csharp
public record HandCompletedEvent(
    Guid HandId,
    Guid TableId,
    long HandNumber,
    DateTimeOffset CompletedAt,
    IReadOnlyList<HandResult> Results,
    IReadOnlyList<Card> CommunityCards
);

public record PlayerActedEvent(
    Guid GameId,
    Guid PlayerId,
    ActionType Action,
    long Amount,
    string Street,
    DateTimeOffset ActedAt
);

public record PaymentCompletedEvent(
    Guid TransactionId,
    Guid PlayerId,
    TransactionType Type,
    long Amount,
    string ProviderRef,
    DateTimeOffset CompletedAt
);
```

---

## 11. Load Balancing & Failover

### 11.1 NGINX Ingress Configuration

```yaml
# Key annotations on the K8s Ingress resource
nginx.ingress.kubernetes.io/affinity: "cookie"
nginx.ingress.kubernetes.io/session-cookie-name: "POKEROUTE"
nginx.ingress.kubernetes.io/session-cookie-expires: "172800"
nginx.ingress.kubernetes.io/proxy-read-timeout: "3600"   # WebSocket keep-alive
nginx.ingress.kubernetes.io/proxy-send-timeout: "3600"
nginx.ingress.kubernetes.io/upstream-hash-by: "$cookie_POKEROUTE"
```

### 11.2 Kubernetes Deployment Strategy

- **API Gateway / REST services**: `RollingUpdate`, maxUnavailable=0, maxSurge=25%
- **Game Engine**: `RollingUpdate` with pre-stop hook to drain active hands gracefully (60s drain window)
- **SignalR Hubs**: Session-affinity sticky routing; rolling update with 90s drain

### 11.3 Horizontal Pod Autoscaler (HPA)

```yaml
# Game Engine HPA
minReplicas: 3
maxReplicas: 50
metrics:
  - type: Resource
    resource:
      name: cpu
      target:
        type: Utilization
        averageUtilization: 60
  - type: External
    external:
      metric:
        name: kafka_consumer_lag
        selector:
          matchLabels:
            topic: game.action.submitted
      target:
        type: AverageValue
        averageValue: 1000   # scale out if lag > 1000 messages
```

### 11.4 Failover Design

- **PostgreSQL**: Primary + 2 read replicas; automatic failover via Patroni; EF Core read/write split
- **Redis**: Redis Cluster (3 primary + 3 replica shards); built-in cluster failover (Redis Cluster does not use Sentinel — Sentinel is for standalone replication setups only)
- **Kafka**: 3 broker cluster; replication factor 3; min.insync.replicas=2
- **Game Engine crash recovery**: On pod restart, active game state is reloaded from Redis; in-flight action timers restart with remaining time
- **Health checks**: Liveness probe (`/health/live`), Readiness probe (`/health/ready`) on all services

### 11.5 Capacity Planning

| Component | Baseline Pods | Max Pods | Connections/Pod |
|---|---|---|---|
| API Gateway | 2 | 10 | 10,000 req/s |
| Auth Service | 2 | 8 | — |
| Game Engine | 3 | 50 | 500 tables/pod |
| SignalR Hub | 3 | 30 | 5,000 WebSockets |
| Lobby Service | 2 | 10 | — |
| Payment Service | 2 | 6 | — |

Target: **50,000 concurrent players** across **5,000 active tables** at peak load.

---

## 12. Frontend Architecture

### 12.1 Web Client (React + TypeScript + Vite)

**Key pages:**
- `/` — Landing / marketing
- `/login`, `/register` — Auth flows
- `/lobby` — Table browser with live counts (via GraphQL subscription)
- `/table/:id` — Game table view (SignalR connected)
- `/cashier` — Deposit / withdraw / history
- `/profile/:id` — Player profile + stats
- `/tournaments` — Tournament lobby
- `/simulation` — (admin) Simulation control panel

**Table view components:**
- `PokerTable` — SVG/Canvas felt, seat positions
- `PlayerSeat` — Avatar, stack, action indicator, timer bar
- `CardDisplay` — Animated card deal, face-up/down states
- `ChipStack` — Visual chip representation by denomination
- `BettingControls` — Fold/Check/Call/Raise slider + confirm
- `PotDisplay` — Main pot + side pots
- `ActionHistory` — Scrolling action log sidebar
- `CommunityCards` — Board cards (flop/turn/river animation)

**SignalR connection lifecycle:**
1. Connect on mount with JWT bearer token
2. Join table group on seat
3. Reconnect with exponential backoff (1s, 2s, 4s, max 30s)
4. Rejoin group on reconnect; request state resync

**State management (Zustand):**
```typescript
interface TableStore {
  gameState: GameState | null;
  myCards: Card[];
  pot: number;
  sidePots: SidePot[];
  seats: Seat[];
  activePlayerId: string | null;
  timeRemaining: number;
  actions: GameAction[];
}
```

### 12.2 Mobile Client (React Native + TypeScript)

- Shares API client library and type contracts with web via shared `packages/api-client`
- Native navigation via React Navigation v6
- Table view adapted for portrait/landscape using `react-native-orientation-locker`
- Push notifications via Expo Notifications (tournament start, seat available, etc.)
- Offline-aware: graceful degradation when connection drops mid-hand

---

## 13. Simulation Engine

The simulation engine enables realistic load testing and stakeholder demonstration without real players.

### 13.1 Architecture

The Simulation Engine is a standalone .NET Worker Service that acts as a **player proxy**: it authenticates as synthetic bot accounts and drives the platform through the same public APIs as real players.

### 13.2 Bot Player AI

Each bot has a configurable profile:

```csharp
public record BotProfile(
    string Name,
    double Vpip,          // 0.0–1.0: how often voluntarily enters pot
    double Pfr,           // 0.0–1.0: how often raises pre-flop
    double AggressionFactor,
    double BluffFrequency,
    int ActionDelayMinMs, // simulates human think time
    int ActionDelayMaxMs
);
```

Predefined profiles:
- `NitBot` — Very tight, rarely plays, folds to pressure
- `TagBot` — Tight-aggressive (closest to optimal play)
- `LagBot` — Loose-aggressive, wide ranges
- `CallingStationBot` — Calls everything, never raises
- `RandomBot` — Fully random actions (stress tester)

**Decision logic:**
1. Evaluate hand strength using `HandEvaluator` with community cards
2. Apply profile tendencies via weighted random selection
3. Add random delay (simulate human think time)
4. Submit action via REST API or directly via internal `IGameEngineService`

### 13.3 Simulation Modes

| Mode | Description |
|---|---|
| **Warmup** | Gradually ramp from 0 to target table count over N minutes |
| **Steady State** | Maintain target concurrent tables indefinitely |
| **Spike** | Sudden jump to 2x target, then drop back (tests autoscaling) |
| **Drain** | Gradually wind down all tables cleanly |
| **Chaos** | Random bot disconnects, reconnects, all-ins (resilience testing) |

### 13.4 Simulation Dashboard

Real-time metrics exposed via `/api/simulation/metrics` and displayed on the admin frontend:

- Active tables count
- Active bot players count
- Hands per minute (across all tables)
- Average hand duration
- Rake per hour
- P95/P99 action latency
- Kafka consumer lag
- WebSocket connection count
- Memory / CPU per service pod

### 13.5 Speed Multiplier

The simulation supports a `speedMultiplier` (1x–100x) by reducing all timers proportionally:
- Action timer: 30s → 30s / multiplier
- Between-hand delay: 5s → 5s / multiplier
- This allows simulating hours of real play in minutes for QA and demo purposes.

---

## 14. Security

| Concern | Mitigation |
|---|---|
| Authentication | JWT (RS256) + short-lived access tokens (15min) + refresh tokens (7d) in HttpOnly cookie |
| Authorisation | Policy-based (`[Authorize(Policy = "PlayerOnly")]`); seat ownership validation server-side |
| Input validation | FluentValidation on all API request DTOs; `ModelState.IsValid` gate at controller |
| SQL injection | EF Core parameterised queries + Dapper with parameterised SQL; no raw string concatenation |
| Rate limiting | YARP rate limiter (100 req/min per IP anonymous; 1000 req/min per authenticated user) |
| WebSocket auth | JWT token passed in connection query string validated on `OnConnectedAsync` |
| Secrets | All connection strings / keys in HashiCorp Vault; zero secrets in code or env vars in containers |
| Transport | TLS 1.3 everywhere; HSTS headers; Linkerd mTLS between pods |
| Anti-cheat | Server-side authoritative game state; cards never sent to client until showdown; server validates all action legality |
| Bot detection | Action timing anomaly detection; entropy scoring on action sequences |
| CORS | Strict allowlist: only frontend origins permitted on API Gateway |
| Audit log | Immutable Kafka `audit.events` topic; all player actions, logins, and financial operations logged |

---

## 15. Observability

### 15.1 Metrics (Prometheus → Grafana)
- `poker_active_tables_total` — gauge
- `poker_hands_completed_total` — counter
- `poker_action_latency_seconds` — histogram (P50/P95/P99)
- `poker_websocket_connections_active` — gauge
- `poker_payment_total` by provider and status — counter
- Standard .NET runtime metrics via `prometheus-net.AspNetCore`

### 15.2 Distributed Tracing (OpenTelemetry → Jaeger)
- `ActivitySource` on all service-to-service calls
- Kafka producer/consumer instrumented with trace context propagation
- SignalR hub method invocations traced

### 15.3 Logging (Serilog → Loki → Grafana)
- Structured JSON logs with `correlationId`, `tableId`, `playerId` on all relevant entries
- Log level: `Information` default; `Warning` on game rule violations; `Error` on unhandled exceptions

---

## 16. CI/CD Pipeline

```yaml
# .github/workflows/ci.yml (outline)
jobs:
  build-and-test:
    - dotnet restore
    - dotnet build --no-restore
    - dotnet test --no-build --collect:"XPlat Code Coverage"
    - Upload coverage to Codecov (gate: 80% minimum)

  frontend-ci:
    - pnpm install
    - pnpm lint
    - pnpm type-check
    - pnpm test

  docker-build:
    - Build and push all service images to GHCR
    - Tag with git SHA

  deploy-staging:
    - Triggered on merge to main
    - helm upgrade --install with staging values
    - Run smoke tests (k6 load test, 100 concurrent users, 60s)

  deploy-production:
    - Manual approval gate
    - Blue-green deploy via Argo Rollouts
    - Automatic rollback on error rate > 1% within 5min of deploy
```

---

## 17. Implementation Phases

### Phase 1 — Foundation (Weeks 1–2)
- [ ] Monorepo scaffold with solution files and workspace config
- [ ] Docker Compose: PostgreSQL 17, Redis 7, Kafka 4.0 (KRaft — no ZooKeeper), MinIO, Vault
- [ ] `PokerPlatform.Domain`: Card, Deck, GameType, ActionType, enums
- [ ] `PokerPlatform.Infrastructure`: EF Core context, migrations, Redis client, Kafka producer/consumer base
- [ ] Auth Service: register, login, JWT issue/refresh, middleware
- [ ] API Gateway: routing config, auth middleware, rate limiting
- [ ] GitHub Actions CI pipeline (build + test gates)

### Phase 2 — Game Engine Core (Weeks 3–4)
- [ ] `Deck` with cryptographically secure shuffle
- [ ] `HandEvaluator` with lookup table (all hand ranks + kicker resolution)
- [ ] `PotCalculator` with side pot logic
- [ ] `GameStateMachine`: full Texas Hold'em flow (all streets, action validation, timer)
- [ ] Unit tests: ≥90% coverage on all game engine classes
- [ ] Game Engine API: REST endpoints for action submission + state query
- [ ] Kafka producers for game events

### Phase 3 — Lobby & Table Management (Week 5)
- [ ] Table Service: CRUD, seat management, player join/leave
- [ ] Lobby Service: table listing, filtering, waitlist
- [ ] Player Service: profile, balance endpoints
- [ ] Lobby GraphQL schema + subscription (live table counts)

### Phase 4 — Real-Time Layer (Week 6)
- [ ] SignalR Hub: `TableHub` with all defined server→client events
- [ ] Redis backplane configuration
- [ ] Client connection lifecycle (connect, join group, resync on reconnect)
- [ ] `LobbyHub` for live lobby updates
- [ ] Integration tests: simulated multi-player hand via SignalR test client

### Phase 5 — Web Frontend (Weeks 7–8)
- [ ] Project scaffold (Vite + React 18 + TypeScript + Zustand)
- [ ] Auth pages (login, register)
- [ ] Lobby page with live table list
- [ ] Table page: `PokerTable` component, seat layout, card display
- [ ] Betting controls: fold/check/call/raise with slider
- [ ] SignalR connection manager and Zustand integration
- [ ] Cashier page (deposit/withdraw with simulated provider UI)
- [ ] Player profile + hand history

### Phase 6 — Payment Layer (Week 9)
- [ ] `IPaymentProvider` abstraction + 3 simulated providers
- [ ] Deposit/withdraw flows with atomic DB transactions
- [ ] Transaction ledger API + Kafka event publishing
- [ ] Responsible gambling controls (daily limits, self-exclusion)
- [ ] Cashier UI integration

### Phase 7 — Simulation Engine (Week 10)
- [ ] Bot player framework with 5 profiles
- [ ] `SimulationOrchestrator`: table spawning, bot seating, hand progression
- [ ] Speed multiplier (timer scaling)
- [ ] Simulation modes: warmup, steady state, spike, drain
- [ ] Simulation metrics endpoint + admin dashboard page

### Phase 8 — Mobile Frontend (Weeks 11–12)
- [ ] React Native project scaffold (Expo managed workflow)
- [ ] Shared `api-client` package extracted from web
- [ ] Auth, Lobby, Table, Cashier screens
- [ ] Portrait/landscape table layout
- [ ] Push notification setup

### Phase 9 — Performance, Scale & Hardening (Weeks 13–14)
- [ ] Kubernetes manifests for all services
- [ ] HPA configuration (CPU + Kafka lag metrics)
- [ ] NGINX Ingress with sticky session config
- [ ] PostgreSQL read replicas + EF Core read/write split
- [ ] Redis Cluster setup
- [ ] k6 load test: 50,000 concurrent connections, 5,000 tables
- [ ] Performance tuning: Dapper for hot read paths, response caching, GC tuning

### Phase 10 — Observability & Production Readiness (Week 15)
- [ ] OpenTelemetry instrumentation across all services
- [ ] Grafana dashboards: platform health, game metrics, simulation dashboard
- [ ] Loki log aggregation + alerting rules
- [ ] Chaos engineering: pod kill tests, Kafka broker failure, Redis failover
- [ ] Security audit: OWASP Top 10 review, penetration test on auth flows
- [ ] CD pipeline: staging auto-deploy, production manual gate with blue-green

---

## 18. Non-Functional Requirements Summary

| Requirement | Target |
|---|---|
| Concurrent players | 50,000+ |
| Concurrent tables | 5,000+ |
| Action latency (P99) | < 150ms (server processing) |
| WebSocket reconnect time | < 3s |
| API availability | 99.9% (< 8.7h downtime/year) |
| Hand state recovery on crash | < 5s |
| Database failover RTO | < 30s |
| Horizontal scale-out trigger | CPU > 60% or Kafka lag > 1,000 |
| Minimum test coverage (Game Engine) | 90% |
| Minimum test coverage (other services) | 80% |
| Log retention | 30 days hot, 1 year cold |
