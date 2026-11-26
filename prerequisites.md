# Prerequisites — WSL Development Environment

## 1. Current Environment Audit

| Tool | Required | Installed | Status |
|---|---|---|---|
| OS | Ubuntu 24.04 LTS | Ubuntu 24.04.2 LTS | ✅ |
| CPU cores | 4+ | 8 | ✅ |
| RAM | 8 GB+ | 15 GB | ✅ |
| Free disk | 20 GB+ | 840 GB free | ✅ |
| Git | 2.x | 2.43.0 | ✅ |
| Docker Engine | 24+ | 28.4.0 | ✅ |
| Docker Compose | v2 | 2.39.4 | ✅ |
| Node.js | 20 LTS+ | 25.2.0 | ✅ |
| pnpm | 8+ | 10.12.4 | ✅ |
| kubectl | 1.28+ | 1.34.1 | ✅ |
| Helm | 3+ | 4.3.2 | ✅ |
| Java (Kafka tooling) | 17+ | OpenJDK 21 | ✅ |
| OpenSSL | 3.x | 3.6.0 | ✅ |
| psql client | any | 17.5 | ✅ |
| **.NET 10 SDK** | **10.x** | 10.0.404 (`~/.dotnet`) | ✅ |
| **dotnet-ef** | 10+ | 11.0.0 (`~/.dotnet/tools`) | ✅ |
| **redis-cli** | any | 7.0.15 | ✅ |
| **k3d** | 5+ | v5.9.0 (`~/.local/bin`) | ✅ |
| **k9s** | any | v0.51.0 (`~/.local/bin`) | ✅ |
| **Vault CLI** | 1.x | v2.2.2 (`~/.local/bin`) | ✅ |

> **kubectl note**: currently configured against an unreachable EKS cluster. For local development, k3d (see below) will provide a local cluster without touching that config.

> **PATH note**: `~/.dotnet`, `~/.dotnet/tools`, and `~/.local/bin` have been added to `~/.bashrc`. Run `source ~/.bashrc` or open a new terminal to pick up all tools.

---

## 2. Local Infrastructure Strategy

For this WSL machine the stack is split into two tiers:

| Phase | Infrastructure approach | When |
|---|---|---|
| Phases 1–8 (development) | **Docker Compose** — all backing services run as containers | Now through feature complete |
| Phase 9–10 (K8s testing) | **k3d** — K3s cluster inside Docker, no VM required | Scaling / production hardening |

This avoids running a heavyweight VM inside WSL while still allowing full Kubernetes manifests to be validated locally.

---

## 3. Missing Prerequisites — Installation

### 3.1 .NET 10 SDK

```bash
# Add Microsoft package repository for Ubuntu 24.04
wget https://packages.microsoft.com/config/ubuntu/24.04/packages-microsoft-prod.deb \
  -O packages-microsoft-prod.deb
sudo dpkg -i packages-microsoft-prod.deb
rm packages-microsoft-prod.deb

# Install .NET 10 SDK
sudo apt-get update
sudo apt-get install -y dotnet-sdk-10.0

# Verify
dotnet --version          # expect: 10.x.x
dotnet --list-sdks
```

### 3.2 redis-cli (Redis client tools)

```bash
sudo apt-get install -y redis-tools

# Verify
redis-cli --version       # expect: redis-cli 7.x.x
```

### 3.3 k3d (K3s in Docker — local Kubernetes)

```bash
curl -s https://raw.githubusercontent.com/k3d-io/k3d/main/install.sh | bash

# Verify
k3d version

# Create a local cluster for the poker platform (3 agents to simulate node spread)
k3d cluster create poker-dev \
  --agents 3 \
  --port "80:80@loadbalancer" \
  --port "443:443@loadbalancer" \
  --k3s-arg "--disable=traefik@server:0"   # we use NGINX ingress instead

# Merge kubeconfig so kubectl points at the local cluster
k3d kubeconfig merge poker-dev --kubeconfig-switch-context

# Verify
kubectl get nodes
```

### 3.4 k9s (Kubernetes terminal UI)

```bash
# Download latest release
K9S_VERSION=$(curl -s https://api.github.com/repos/derailed/k9s/releases/latest \
  | grep tag_name | cut -d '"' -f 4)
curl -sL "https://github.com/derailed/k9s/releases/download/${K9S_VERSION}/k9s_Linux_amd64.tar.gz" \
  | sudo tar -xz -C /usr/local/bin k9s

# Verify
k9s version
```

### 3.5 HashiCorp Vault CLI

> For MVP local development, Vault runs as a Docker container in dev mode (no persistent storage). The CLI is only needed for seeding secrets.

```bash
# Add HashiCorp apt repo
wget -O - https://apt.releases.hashicorp.com/gpg | sudo gpg --dearmor \
  -o /usr/share/keyrings/hashicorp-archive-keyring.gpg
echo "deb [signed-by=/usr/share/keyrings/hashicorp-archive-keyring.gpg] \
  https://apt.releases.hashicorp.com $(lsb_release -cs) main" \
  | sudo tee /etc/apt/sources.list.d/hashicorp.list
sudo apt-get update && sudo apt-get install -y vault

# Verify
vault version
```

---

## 4. WSL-Specific Configuration

### 4.1 Increase WSL Memory Limit (if needed)

By default WSL2 caps at 50% of host RAM. With 15 GB already available this should be fine, but confirm in `C:\Users\<you>\.wslconfig` on the Windows host:

```ini
[wsl2]
memory=12GB
processors=8
swap=4GB
```

Restart WSL after changes: `wsl --shutdown` from PowerShell.

### 4.2 Docker Desktop vs Docker Engine

Docker Engine 28.4.0 is installed directly in WSL (not via Docker Desktop). This is preferred — no Docker Desktop licence concerns and lower overhead. Confirm the daemon starts on login:

```bash
# Check daemon is running
docker info --format '{{.ServerVersion}}'

# If not running, start it
sudo service docker start

# Enable auto-start on WSL session
echo 'sudo service docker start > /dev/null 2>&1' >> ~/.bashrc
```

### 4.3 Port Forwarding

WSL2 ports are accessible from Windows at `localhost:<port>`. No additional configuration is needed for browser access to the web frontend or API during development.

### 4.4 File System Performance

Keep the entire project inside the WSL filesystem (`/home/jude/poker`), not on a Windows mount (`/mnt/c/...`). WSL2 I/O on Windows mounts is significantly slower and will degrade Docker volume performance for PostgreSQL and Kafka.

---

## 5. Docker Compose Infrastructure Services

The following services will be provisioned via Docker Compose for local development. No manual installation of PostgreSQL, Redis, or Kafka is needed beyond Docker.

| Service | Image | Port |
|---|---|---|
| PostgreSQL 17 | `postgres:17-alpine` | 5432 |
| Redis 7 (single node for dev) | `redis:7-alpine` | 6379 |
| Apache Kafka 4.0 (KRaft mode, no ZooKeeper) | `apache/kafka:4.0` | 9092 |
| Kafka UI | `provectuslabs/kafka-ui` | 8090 |
| MinIO (S3-compatible, hand history storage) | `minio/minio` | 9000, 9001 |
| HashiCorp Vault (dev mode) | `hashicorp/vault:latest` | 8200 |
| Jaeger (tracing UI) | `jaegertracing/all-in-one` | 16686 |
| Grafana + Prometheus | `grafana/grafana`, `prom/prometheus` | 3000, 9090 |

All services will be defined in `infra/docker/docker-compose.yml` in Phase 1.

---

## 6. .NET Global Tools

Install these after .NET 10 SDK is set up:

```bash
# EF Core CLI (database migrations)
dotnet tool install --global dotnet-ef

# Aspire dashboard (optional — local dev observability)
dotnet tool install --global Microsoft.Extensions.Aspire.Cli

# Verify
dotnet ef --version
```

---

## 7. VS Code Extensions (Recommended)

If developing in VS Code connected to WSL:

```
ms-dotnettools.csharp              C# Dev Kit
ms-dotnettools.csdevkit            C# Dev Kit (IntelliSense)
ms-vscode.vscode-typescript-next   TypeScript nightly
dbaeumer.vscode-eslint             ESLint
esbenp.prettier-vscode             Prettier
ms-azuretools.vscode-docker        Docker
ms-kubernetes-tools.vscode-kubernetes-tools  Kubernetes
humao.rest-client                  REST Client (for .http files)
eamodio.gitlens                    GitLens
```

---

## 8. Verification Checklist

Run this after all installations to confirm readiness:

```bash
dotnet --version          # 10.x.x
docker info --format '{{.ServerVersion}}'  # 28.4.0
docker compose version    # v2.39.x
node --version            # v25.x.x
pnpm --version            # 10.x.x
kubectl version --client  # v1.34.x
helm version              # v4.x.x
k3d version               # v5.x.x
redis-cli --version       # 7.x.x
vault version             # 1.x.x
dotnet ef --version       # 10.x.x
git --version             # 2.43.x
```

---

## 9. Installation Order

1. **.NET 10 SDK** — required before any backend work
2. **redis-cli** — quick, needed for debugging cache state
3. **dotnet-ef global tool** — needed for Phase 1 migrations
4. **k3d** — only needed for Phase 9; can be deferred
5. **k9s** — convenience tool, fully optional
6. **Vault CLI** — needed alongside Vault Docker container in Phase 1

Minimum to start Phase 1: **.NET 10 SDK + dotnet-ef**.
