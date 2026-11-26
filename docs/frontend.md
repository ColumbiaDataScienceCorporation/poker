# Frontend Components

---

## 1. Web Client (`src/frontend/web`)

**Stack:** React 19 · TypeScript · Vite · Zustand · TanStack Query · Axios · `@microsoft/signalr`

### 1.1 Application Structure

```
src/
├── api/
│   └── client.ts          Axios instance + auth interceptors + all API functions
├── stores/
│   ├── authStore.ts        Zustand: JWT tokens, user identity, login/logout
│   └── tableStore.ts       Zustand: live game state, hole cards, pot, action prompt
├── signalr/
│   └── useTableHub.ts      SignalR hook: connect, join group, event dispatch, reconnect
├── components/
│   ├── table/
│   │   ├── PokerTable.tsx   Green felt, community cards, pot display
│   │   ├── BettingControls.tsx  Fold/Check/Call/Raise/AllIn buttons
│   │   └── CardDisplay.tsx  Individual card (rank + suit symbol, red/black)
│   ├── lobby/              (TableList, Filters — via LobbyPage)
│   ├── auth/               (via LoginPage)
│   └── cashier/            (via CashierController)
├── pages/
│   ├── LoginPage.tsx        Email + password form, error display
│   ├── LobbyPage.tsx        Table grid with live 2s polling
│   └── TablePage.tsx        Route wrapper → PokerTable
└── App.tsx                  BrowserRouter + ProtectedRoute + QueryClientProvider
```

### 1.2 State Management

```mermaid
flowchart TD
    subgraph Stores["Zustand Stores"]
        AUTH["authStore\nisLoggedIn\nuserId\naccessToken\nrefreshToken"]
        TABLE["tableStore\ntableId · status · handNumber\nmyCards · communityCards\npot · sidePots\nactionRequired · lastAction"]
    end

    subgraph Sources["Event Sources"]
        REST["REST API\n(TanStack Query)"]
        WS["SignalR WebSocket"]
        INPUT["User Input\n(form submit, button click)"]
    end

    REST -- refetchInterval 2s --> TABLE
    WS -- CardsDealt → updateFromEvent --> TABLE
    WS -- ActionRequired → updateFromEvent --> TABLE
    WS -- StreetAdvanced → updateFromEvent --> TABLE
    WS -- HandComplete → updateFromEvent --> TABLE
    INPUT -- login() --> AUTH
    INPUT -- postAction → REST --> TABLE
```

### 1.3 SignalR Connection Lifecycle

```mermaid
sequenceDiagram
    participant Page as TablePage
    participant Hook as useTableHub
    participant SR as SignalR Hub
    participant Store as tableStore

    Page->>Hook: mount (tableId provided)
    Hook->>SR: HubConnectionBuilder.withUrl(?access_token=JWT)
    Hook->>SR: .withAutomaticReconnect([1s,2s,4s,8s,16s,30s])
    SR-->>Hook: connected
    Hook->>SR: invoke JoinTable(tableId)
    SR-->>Store: on CardsDealt → updateFromEvent
    SR-->>Store: on ActionRequired → updateFromEvent
    SR-->>Store: on StreetAdvanced → updateFromEvent
    SR-->>Store: on HandComplete → updateFromEvent
    Note over Hook,SR: If connection drops...
    SR-->>Hook: onreconnected
    Hook->>SR: invoke JoinTable(tableId) again
    Page->>Hook: unmount
    Hook->>SR: connection.stop()
```

### 1.4 HTTP Client & Auth Interceptors

```mermaid
flowchart TD
    REQ["Any API call"]
    INTER_REQ["Request interceptor\nAttach Bearer token from localStorage"]
    API["Backend API"]
    RESP["Response"]
    INTER_RESP{"Status 401?"}
    REFRESH["POST /api/auth/refresh\nwith stored refreshToken"]
    RETRY["Retry original request\nwith new access token"]
    LOGOUT["localStorage.clear()\nredirect to /login"]

    REQ --> INTER_REQ --> API --> RESP --> INTER_RESP
    INTER_RESP -- no --> RESP
    INTER_RESP -- yes --> REFRESH
    REFRESH -- success --> RETRY --> API
    REFRESH -- failed --> LOGOUT
```

### 1.5 Routing & Auth Guard

```mermaid
flowchart LR
    BROWSER["Browser request"]
    ROUTER["BrowserRouter"]
    GUARD["ProtectedRoute\nreads isLoggedIn\nfrom authStore"]
    LOGIN["/login"]
    LOBBY["/lobby\n(live table list)"]
    TABLE["/table/:id\n(game view)"]

    BROWSER --> ROUTER
    ROUTER -- /login --> LOGIN
    ROUTER -- /lobby --> GUARD
    ROUTER -- /table/:id --> GUARD
    GUARD -- isLoggedIn=false --> LOGIN
    GUARD -- isLoggedIn=true --> LOBBY & TABLE
```

### 1.6 Table View Components

```mermaid
flowchart TD
    subgraph PokerTable
        FELT["Green felt (SVG/div)"]
        COMMUNITY["CommunityCards\n0–5 cards face-up"]
        POT["PotDisplay\nmain + side pots"]
        STATUS["Status badge\n(PreFlop / Flop…)"]
    end
    subgraph Controls
        CARDS["My hole cards\nface-up CardDisplay × 2"]
        BETTING["BettingControls\n(only shown when actionRequired\nmatches current userId)"]
    end

    FELT --> COMMUNITY & POT & STATUS
    PokerTable --> Controls
    BETTING --> FOLD["Fold button"]
    BETTING --> CHECK["Check button\n(hidden if facing bet)"]
    BETTING --> CALL["Call $X button"]
    BETTING --> RAISE["Raise button\n(minRaise amount)"]
    BETTING --> ALLIN["All In $X button"]
```

---

## 2. Mobile Client (`src/frontend/mobile`)

**Stack:** React Native · Expo SDK 53 · Redux Toolkit · Axios · `@microsoft/signalr`

### 2.1 Application Structure

```
mobile/
├── api/
│   └── client.ts          Axios + token storage, JWT interceptor, all endpoints
├── stores/
│   ├── store.ts            configureStore (auth + table + lobby)
│   ├── authSlice.ts        login async thunk, tokenRefreshed, logout
│   ├── tableSlice.ts       all SignalR event reducers
│   └── lobbySlice.ts       fetchTables async thunk
├── hooks/
│   └── useTableHub.ts      SignalR hook → dispatches Redux actions
└── app/
    ├── LoginScreen.tsx     TextInput + login dispatch
    ├── LobbyScreen.tsx     FlatList + 2s polling + navigation
    └── TableScreen.tsx     Felt view + hole cards + BettingControls
```

### 2.2 Redux State Shape

```mermaid
classDiagram
    class AuthState {
        +string? userId
        +string? displayName
        +string? accessToken
        +string? refreshToken
        +bool loading
        +string? error
    }
    class TableState {
        +string? tableId
        +GameStatus status
        +int handNumber
        +Card[] myCards
        +Card[] communityCards
        +long pot
        +ActionRequired? actionRequired
    }
    class LobbyState {
        +any[] tables
        +bool loading
        +string? error
    }
    class RootState {
        +AuthState auth
        +TableState table
        +LobbyState lobby
    }
    RootState --> AuthState
    RootState --> TableState
    RootState --> LobbyState
```

### 2.3 SignalR → Redux Dispatch

```mermaid
sequenceDiagram
    participant SR as SignalR Hub
    participant Hook as useTableHub
    participant Redux as Redux Store
    participant Screen as TableScreen

    SR-->>Hook: CardsDealt {cards}
    Hook->>Redux: dispatch(cardsDealt({cards}))
    Redux-->>Screen: re-render hole cards

    SR-->>Hook: ActionRequired {playerId, validActions, ...}
    Hook->>Redux: dispatch(actionRequired(payload))
    Redux-->>Screen: show BettingControls

    SR-->>Hook: StreetAdvanced {street, communityCards}
    Hook->>Redux: dispatch(streetAdvanced(payload))
    Redux-->>Screen: update board cards

    SR-->>Hook: HandComplete
    Hook->>Redux: dispatch(handComplete())
    Redux-->>Screen: show results overlay
```

### 2.4 Screen Navigation Flow

```mermaid
flowchart LR
    LOGIN["LoginScreen"]
    LOBBY["LobbyScreen\nauto-refresh every 2s"]
    TABLE["TableScreen\nSignalR connected"]

    LOGIN -- dispatch(login) success → navigation.replace --> LOBBY
    LOBBY -- tap table card → navigation.navigate --> TABLE
    TABLE -- leave table → navigation.goBack --> LOBBY
```

### 2.5 Responsive Layout

The `TableScreen` adapts to portrait and landscape via `react-native-orientation-locker`:
- **Portrait** — felt stacked above controls; compact card sizes
- **Landscape** — felt takes full width; controls anchored to bottom strip

---

## 3. Shared API Contract

Both web and mobile clients share the same REST API surface via the YARP Gateway. The contract is implicitly typed — the frontend `api/client.ts` files mirror the backend controller signatures.

### Key Endpoints

| Verb | Path | Auth | Purpose |
|---|---|---|---|
| `POST` | `/api/auth/login` | No | Issue JWT + refresh token |
| `POST` | `/api/auth/register` | No | Create account |
| `POST` | `/api/auth/refresh` | No | Rotate tokens |
| `GET` | `/api/lobby/tables` | No | List open tables |
| `POST` | `/api/lobby/tables/{id}/join` | Yes | Take a seat |
| `POST` | `/api/games/{tableId}/action` | Yes | Submit game action |
| `GET` | `/api/cashier/balance` | Yes | Current chip balance |
| `POST` | `/api/cashier/deposit` | Yes | Deposit chips |
| `GET` | `/api/players/me` | Yes | Own profile |
| `POST` | `/api/simulation/start` | Admin | Start bot simulation |
| `GET` | `/api/simulation/metrics` | Admin | Live simulation stats |

### WebSocket (SignalR)

Both clients connect to `/hubs/table` with the JWT passed as `?access_token=` query param (required because browsers cannot send custom headers on WebSocket upgrade requests).

---

## 4. End-to-End: Playing a Hand

```mermaid
sequenceDiagram
    participant UI as Web / Mobile
    participant GW as Gateway
    participant LE as Lobby Service
    participant GE as Game Engine
    participant SR as SignalR Hub
    participant P2 as Other Players

    UI->>GW: POST /api/lobby/tables/{id}/join {buyIn}
    GW->>LE: forward
    LE-->>UI: 200 { seatNumber }

    UI->>SR: connect /hubs/table?access_token=JWT
    UI->>SR: invoke JoinTable(tableId)

    Note over GE: StartHand() called (timer or admin trigger)
    GE->>SR: HoleCardsDealt → private to each player
    SR-->>UI: CardsDealt { cards: [A♠, K♥] }
    SR-->>P2: CardsDealt { cards: [hidden] }

    GE->>SR: ActionRequired { playerId=P2, validActions, timer }
    SR-->>P2: ActionRequired (their turn)
    P2->>GW: POST /api/games/{tableId}/action { Raise, 200 }
    GW->>GE: forward
    GE->>SR: PlayerActed { P2, Raise, 200 }
    SR-->>UI & P2: PlayerActed (broadcast)

    GE->>SR: ActionRequired { playerId=UI_player, ... }
    SR-->>UI: ActionRequired (your turn)
    UI->>GW: POST /api/games/{tableId}/action { Call, 200 }
    GW->>GE: forward

    Note over GE: All streets complete → Showdown
    GE->>SR: HandComplete { winners, amounts, hand ranks }
    SR-->>UI & P2: HandComplete
```
