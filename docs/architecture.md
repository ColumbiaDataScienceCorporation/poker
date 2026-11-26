# Architecture Overview

This document describes the major components of the Poker Platform backend and frontend, their responsibilities, and how they interact.

---

## System Architecture

```mermaid
graph TD
    subgraph Clients["Client Layer"]
        WEB["React Web\n(Vite + TypeScript)"]
        MOB["React Native\n(Expo)"]
    end

    subgraph Edge["Edge"]
        GW["API Gateway\n(YARP)\n:5000"]
    end

    subgraph Backend["Backend Services (.NET 11)"]
        AUTH["Auth Service\n:5001"]
        GAME["Game Engine\n:5002"]
        LOBBY["Lobby Service\n:5003"]
        PLAYER["Player Service\n:5004"]
        PAY["Payment Service\n:5005"]
        SIM["Simulation Worker\n:5006"]
        NOTIF["Notification Worker"]
    end

    subgraph RealTime["Real-Time"]
        HUB["SignalR Hubs\n(TableHub · LobbyHub)"]
    end

    subgraph Data["Data Layer"]
        PG[("PostgreSQL 17\n4 databases")]
        REDIS[("Redis 7\nCache + SignalR backplane")]
        KAFKA["Apache Kafka 4\n(KRaft mode)"]
        MINIO[("MinIO\nHand history")]
    end

    WEB & MOB --> GW
    GW --> AUTH & GAME & LOBBY & PLAYER & PAY
    GW --> HUB
    GAME --> HUB
    GAME --> KAFKA
    GAME --> REDIS
    GAME --> PG
    GAME -- "hand history (async)" --> MINIO
    LOBBY --> PG & REDIS
    AUTH --> PG
    PLAYER --> PG
    PAY --> PG & KAFKA
    NOTIF --> KAFKA & HUB
    SIM --> GAME & LOBBY
    KAFKA --> NOTIF
    NOTIF -- "read for replay" --> MINIO
    GW -- "GET /api/games/history/{handId}" --> MINIO
```

---

## Service Port Map (Local Dev)

| Service | Port | Protocol |
|---|---|---|
| API Gateway (YARP) | 5000 | HTTP |
| Auth Service | 5001 | HTTP |
| Game Engine | 5002 | HTTP + WebSocket |
| Lobby Service | 5003 | HTTP |
| Player Service | 5004 | HTTP |
| Payment Service | 5005 | HTTP |
| Simulation Worker | 5006 | HTTP |
| PostgreSQL | 5432 | TCP |
| Redis | 6379 | TCP |
| Kafka | 9092 | TCP |
| MinIO API | 9000 | HTTP |
| MinIO Console | 9001 | HTTP |
| Kafka UI | 8090 | HTTP |
| Vault | 8200 | HTTP |
| Jaeger UI | 16686 | HTTP |
| Grafana | 3000 | HTTP |
| Prometheus | 9090 | HTTP |
