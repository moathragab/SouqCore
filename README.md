# SouqCore — Enterprise Multi-Vendor Marketplace Platform

**SouqCore** is a full-stack, bilingual (`EN LTR` / `AR RTL`), multi-vendor e-commerce platform engineered with **.NET 10 Clean Architecture**, **PostgreSQL 17**, **Redis 7**, **Angular 22 (Neo-Swiss Editorial Web)**, and **Flutter (Customer Mobile Shopper App)**.

It is built around real-world distributed marketplace invariants: atomic multi-vendor order splitting, dual-layer stock concurrency control (`Redis` distributed locks + PostgreSQL `xmin` optimistic concurrency), 15-minute inventory reservation holds with background expiry workers, an immutable append-only double-entry financial ledger, cryptographic webhook settlement (**Paymob Egypt Intention v1 `HMAC-SHA512`** + **Stripe `HMAC-SHA256`**), idempotent checkout & webhook processing, a runtime **System Control Plane**, and real-time SignalR push updates.

---

## 1. System Architecture

```mermaid
flowchart TB
    subgraph Clients["Omnichannel Clients (EN LTR / AR RTL · Western Numerals)"]
        Web["Angular 22 Web SPA<br/>Storefront · Vendor Studio · Admin · Control Plane"]
        Mobile["Flutter Shopper App (Android & Web)<br/>Customer-Exclusive · Native Google OAuth · In-App Paymob Sheet"]
    end

    subgraph Server["SouqCore.Server (.NET 10 ASP.NET Core)"]
        API["REST API v1 (/api/v1/*)<br/>Rate Limiting · ProblemDetails · Security Headers · OpenAPI"]
        Hub["SignalR Hub (/hubs/souqcore)<br/>Live Order, Stock & Notification Push"]
        Health["Health Probes<br/>/health/live · /health/ready · /api/health"]
    end

    subgraph Core["Clean Architecture Core"]
        App["SouqCore.Application<br/>Custom CQRS Dispatcher + FluentValidation Pipeline"]
        Domain["SouqCore.Domain<br/>Aggregates · Value Objects · Order State Machines · Append-Only Ledger"]
    end

    subgraph Infra["SouqCore.Infrastructure"]
        PG[("PostgreSQL 17<br/>21 Tables · xmin Concurrency · Check Constraints")]
        RD[("Redis 7<br/>Distributed Stock Locks & Cache")]
        HF["Hangfire Workers<br/>ReservationExpiryJob · OutboxProcessorJob"]
        Pay["Payment & Media Gateways<br/>Paymob Intention v1 · Stripe · Cloudinary"]
    end

    Web <--> API
    Web <--> Hub
    Mobile <--> API
    Mobile <--> Hub
    API --> App
    Hub --> App
    App --> Domain
    Infra --> App
    Infra --> Domain
    Infra --> PG
    Infra --> RD
    Infra --> HF
    Infra --> Pay
```

---

## 2. Core Engineering & Financial Guarantees

| Pillar | Implementation |
| :--- | :--- |
| **Strict Clean Architecture & DDD** | `SouqCore.Domain` has zero external package dependencies. `Money`, `Slug`, and `SkuCode` value objects enforce invariants at construction; `MasterOrder` and `VendorOrder` enforce deterministic finite-state transitions. |
| **Atomic Multi-Vendor Order Splitting** | A single shopper bag containing items from multiple studios splits atomically into one `MasterOrder` and $N$ independent `VendorOrders`, each with its own fulfillment lifecycle (`Reserved -> Paid -> Processing -> Shipped -> Delivered / Cancelled / Refunded`) and tracking code. |
| **Zero-Oversell Stock Concurrency** | Checkout acquires per-product Redis distributed locks in deterministic ID order (preventing deadlocks), reserves stock under PostgreSQL `xmin` row-version optimistic concurrency and `>= 0` SQL `CHECK` constraints, and attaches a 15-minute `InventoryReservation` TTL reaped every minute by Hangfire. |
| **Immutable Double-Entry Financial Ledger** | `ledger_entries` is strictly append-only (`SALE_CREDIT`, `PLATFORM_FEE`, `REFUND_REVERSAL`, `PLATFORM_FEE_REVERSAL`). For coupon-discounted multi-vendor orders, customer gateway refunds pro-rate `MasterOrder.TotalAmount` deterministically to the exact cent so partial refunds never exceed collected funds. |
| **Dual Cryptographic Payment Gateways** | **Paymob Egypt (Intention v1 Unified Checkout)** with `HMAC-SHA512` webhook & callback verification, void/error/currency validation, dynamic Control-Plane `USD -> EGP` conversion, and automatic late-payment refund protection when holds expire before settlement; plus **Stripe PaymentIntents** (`HMAC-SHA256` with 5-minute replay protection) and a toggleable **Card Sandbox**. |
| **Idempotency & Transactional Outbox** | Checkout enforces `Idempotency-Key` with SHA-256 request payload hashing (`idempotency_records`). Webhooks deduplicate via unique `(Provider, EventId)` indexes (`webhook_events`). Domain events persist atomically into `outbox_messages` inside the same PostgreSQL transaction and process with retry/dead-letter tracking. |
| **Live System Control Plane** | Runtime switches in `platform_settings` govern `MaintenanceModeEnabled`, `RegistrationOpen`, `ReviewsEnabled`, `PromoCodesEnabled`, `PaymobCheckoutEnabled`, `CardSandboxEnabled`, `UsdToEgpRate`, `DefaultCommissionRate`, and bilingual announcements across Web and Mobile without redeploying. |

---

## 3. Repository Structure

```text
SouqCore/
├── SouqCore.Domain/          # Pure DDD Entities, Aggregates, Value Objects, Domain Events & Exceptions
├── SouqCore.Application/     # CQRS Commands/Queries, FluentValidation Validators & Ports/Interfaces
├── SouqCore.Infrastructure/  # EF Core 10 (PostgreSQL), Dapper Health, Redis Locks, Paymob/Stripe, Hangfire, Seed
├── SouqCore.Server/          # ASP.NET Core v1 Controllers, SignalR Hub, Rate Limiting, Security Middleware
├── SouqCore.Tests/           # xUnit Unit, Concurrency, Financial Ledger, Control-Plane & Full API E2E Tests
├── souqcore.client/          # Angular 22 Web SPA (Storefront, Checkout, Orders, Account, Vendor, Admin, Control Plane)
├── souqcore_mobile/          # Flutter Customer Mobile App (Android & Mobile Web, Native Google Auth, In-App Paymob)
├── docs/
│   ├── ARCHITECTURE.md       # Clean Architecture & CQRS lifecycle guide
│   └── ERD.md                # Complete 21-table PostgreSQL ERD & data invariants
├── docker-compose.yml        # Local PostgreSQL 17 (port 5434) & Redis 7 (port 6381)
├── Dockerfile                # Multi-stage non-root Alpine production container (Angular + .NET 10)
└── start-dev.ps1             # One-command local launcher (Docker + ADB USB port forwarding + API)
```

---

## 4. Quick Start (Local Development)

### Prerequisites
- **.NET 10 SDK**
- **Docker Desktop** (PostgreSQL 17 & Redis 7)
- **Node.js 22+** (Angular 22 Web Client)
- **Flutter SDK 3.41+** (Mobile Shopper App)

### 1. Start Infrastructure & Backend API
```powershell
docker compose up -d
cd SouqCore.Server
dotnet run --launch-profile http
```
*(Or run `.\start-dev.ps1` from the repository root to start Docker containers, configure Android `adb reverse` USB forwarding automatically, print Wi-Fi LAN endpoints, and launch the API on `http://localhost:5265`).*

### 2. Start Angular Web Platform (`http://localhost:4200`)
```powershell
cd souqcore.client
npm install
npx ng serve --port 4200
```

### 3. Start Flutter Mobile Shopper App
```powershell
cd souqcore_mobile
flutter pub get
# Run on connected Android device or emulator:
flutter run
```

### 4. Developer Observability & API Tooling (Development Only)
When running locally in `Development`:
- **Interactive API Docs (Scalar UI):** `http://localhost:5265/scalar/v1` (OpenAPI JSON: `http://localhost:5265/openapi/v1.json`) — locked to loopback or authenticated Admins.
- **Hangfire Background Jobs Dashboard:** `http://localhost:5265/hangfire` — locked to loopback or authenticated Admins (`DevLocalhostHangfireAuthorizationFilter`).
- **Seq Structured Logs UI:** `http://localhost:5342` (via `docker compose up -d`).

All three developer portals are disabled outside `Development` (`Production` exposes only `/health/live` and `/health/ready`).

---

## 5. Verification & Automated Test Suites

### Backend (.NET 10 Domain, Financial, Concurrency & API Integration Suite)
```powershell
dotnet test SouqCore.slnx -p:SkipSpaClient=true
```

### Web Frontend (Angular 22 Unit Tests & Production Bundle)
```powershell
cd souqcore.client
npx ng test --watch=false
npx ng build --configuration production
```

### Mobile App (Flutter Static Analysis, Widget/Parity Tests, Web & Android Builds)
```powershell
cd souqcore_mobile
flutter analyze
flutter test --reporter expanded
flutter build web --release --tree-shake-icons
flutter build apk --debug
```

---

## 6. Production Deployment Hardening

- **`appsettings.Production.json`** keeps portfolio demo seeding & 1-click showcase accounts enabled by default (`Seed:EnableDemoData = true`) so evaluators can test Customer, Admin, and Vendor portals seamlessly on Web and Mobile; set `Seed__EnableDemoData=false` via environment variables for a commercial non-demo launch.
- **Startup Secret Guard**: Production startup blocks weak or placeholder `Jwt:SigningKey` values (`< 32` characters).
- **Proxy & Cookie Security**: `X-Forwarded-For` headers are trusted only when `ReverseProxy:TrustForwardedHeaders=true` (`ForwardLimit = 1`), and refresh token cookies support `Auth:RequireSecureCookies` and `Auth:CookieSameSite`.
- **Container Probes**: Use `/health/live` for container liveness and `/health/ready` for PostgreSQL + Redis readiness checks.
