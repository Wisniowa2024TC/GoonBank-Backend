<div align="center">

<img src="assets/astolfoblihbackround.png" width="420" alt="Astolfo Mascot of GoonBank" />

# ✨ GoonBank Backend — *Anime Fintech Arc* ✨

**Peak gooning-tier banking API built with `.NET 10`, `ASP.NET Core`, `Entity Framework Core + SQLite`, `JWT Bearer`, `BLIH` instant payments, and `Docker + Caddy`.**

*"Why touch grass when your goon squad can run atomic transfers, 2-minute BLIH codes, and automated integration tests?"*

<p align="center">
  <img src="assets/astolfobackround.png" width="190" alt="Astolfo Cheer Squad" />
  <img src="assets/astolforejestr.png" width="160" alt="Astolfo Registration" />
  <img src="assets/astolfoincorner.png" width="190" alt="Comfy Chibi Astolfo" />
  <img src="assets/astolfochibiblih.png" width="140" alt="Chibi BLIH Sticker" />
</p>

</div>

---

## ⚙️ Tech Stack & Architecture

| Layer | Technology / Details |
| :--- | :--- |
| **Runtime & Framework** | `.NET 10` (`net10.0`), `ASP.NET Core` Web API (`Microsoft.NET.Sdk.Web`) |
| **Database & ORM** | `Entity Framework Core 10.0.12` + `Microsoft.EntityFrameworkCore.Sqlite` (`JewBankDbContext`) |
| **Authentication** | `Microsoft.AspNetCore.Authentication.JwtBearer 10.0.14` (HMAC-SHA256 JWT tokens, default 120-minute TTL) |
| **API Docs** | `Microsoft.AspNetCore.OpenApi 10.0.12` (mapped in `Development` via `app.MapOpenApi()`) |
| **Reverse Proxy** | `caddy:2-alpine` terminating HTTPS (`:443`, `tls internal`) and HTTP (`${GOONBANK_HTTP_PORT:-8090}` -> `:8080`), stripping `/goonbank` prefix |
| **Testing** | `xUnit 2.9.3` + `Microsoft.AspNetCore.Mvc.Testing 10.0.14` (`CustomWebApplicationFactory` with isolated per-fixture SQLite DBs) |

### Request & Data Flow

```text
Client (Android / Postman / HTTP)
   │
   ├── HTTPS :443  (https://<GOONBANK_HOST>/goonbank/api/...)
   └── HTTP  :8090 (http://<GOONBANK_HOST>:<GOONBANK_HTTP_PORT>/goonbank/api/...)
          │
          ▼
   [Caddy Reverse Proxy] ── strips /goonbank ──▶ [goonbank-api:8000 (Kestrel)]
                                                        │
                                        ┌───────────────┼───────────────┐
                                        ▼               ▼               ▼
                                 JWT Bearer Auth   EF Core Txns    AuditService
                                                        │
                                                        ▼
                                            SQLite (/app/data/jewbank.db)
```

---

## 📁 Repository Structure

```text
GoonBank/
├── GoonBank/                      # Main ASP.NET Core Web API project
│   ├── Controllers/               # Auth, Account, Transaction, Blih, BlihProfile, Audit, Testing
│   ├── DTOs/                      # Request/response contracts & IValidatableObject validation
│   ├── Data/JewBankDbContext.cs   # EF Core DbContext, DbSets, and indexes
│   ├── Enums/                     # AccountStatus, AccountType, TransactionType, Blih* statuses, Audit*
│   ├── Extensions/                # ClaimsPrincipalExtensions (GetAccountId, GetAccountNo)
│   ├── Models/                    # Account, MoneyTransaction, AuditLog, BlihProfile, BlihCode, BlihPayment
│   ├── Services/                  # TokenService (JWT), AuditService
│   ├── Program.cs                 # DI, CORS ("AllowAll"), ForwardedHeaders, JWT, EnsureCreated()
│   ├── appsettings.json           # Default JwtSettings (Issuer, Audience, ExpiryMinutes)
│   └── GoonBank.http              # Interactive HTTP test file
├── GoonBank.Tests/                # xUnit integration tests (Account, Auth, Transaction, Blih)
├── assets/                        # Astolfo anime mascot assets for README
├── Dockerfile                     # Multi-stage sdk:10.0 build -> aspnet:10.0 runtime on port 8000
├── docker-compose.yml             # goonbank-api + caddy services & volumes
├── Caddyfile                      # TLS internal + HTTP :8080 routing for /goonbank/api/*
├── .env.example                   # GOONBANK_HOST & GOONBANK_HTTP_PORT template
├── FRONTEND_API_DOCUMENTATION.md  # Detailed API guide for frontend clients
├── POSTMAN_REQUESTS.md            # Postman usage notes
└── GoonBank.postman_collection.json
```

---

## 🔌 API Endpoints

All endpoints are prefixed with `/api/...` directly on Kestrel (or `/goonbank/api/...` behind Caddy). Unless marked **Public**, requests require `Authorization: Bearer <token>`.

### 🔐 Auth (`/api/Auth`)
| Method | Route | Auth | Description |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/Auth/login` | Public | Authenticates by email + password (SHA-256) and returns JWT + account metadata |
| `GET` | `/api/Auth/me` | Bearer | Returns the authenticated user's profile/claims |
| `POST` | `/api/Auth/logout` | Bearer | Logs out current session and writes an audit event |

### 💳 Accounts (`/api/Account`)
| Method | Route | Auth | Description |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/Account` | Public | Creates an account with a unique 26-digit `AccountNo`, currency, and `AccountType` (`Checking`, `Savings`) |
| `GET` | `/api/Account/{id}` | Bearer | Fetches account details (owner-restricted) |
| `GET` | `/api/Account/{id}/transactions` | Bearer | Paginated transaction history (`page`, `pageSize` capped at `200`) matching `SourceAccountId` or `TargetAccountNo` |
| `PATCH` | `/api/Account/{id}/status` | Bearer | Updates account status (`Active`, `Frozen`, `Closed`); closing requires zero balance |

### 💸 Transactions (`/api/Transaction`)
| Method | Route | Auth | Description |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/Transaction` | Bearer | Creates a `Pending` `Transfer`, `Deposit`, or `Withdrawal` (transfers validate `TargetAccountNo`, same-currency, and non-self target) |
| `GET` | `/api/Transaction/{id}` | Bearer | Retrieves a transaction (accessible to source or target account holder) |
| `PATCH` | `/api/Transaction/{id}` | Bearer | Updates a `Pending` transaction (status tampering to `Completed` is blocked) |
| `POST` | `/api/Transaction/{id}/cancel` | Bearer | Cancels a `Pending` transaction |
| `PUT` | `/api/Transaction/{id}/execute` | Bearer | Atomically executes a `Pending` transaction inside a DB transaction (enforces active status, currency match, and sufficient balance) |

### 📱 BLIH Instant Payments (`/api/BlihProfile` & `/api/Blih`)
| Method | Route | Auth | Description |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/BlihProfile` | Bearer | Registers a BLIH profile with a unique `PhoneHash` |
| `GET` | `/api/BlihProfile/{accountId}` | Bearer | Fetches BLIH profile status (`Active`, `Disabled`) |
| `POST` | `/api/Blih/code` | Bearer | Generates a 6-digit BLIH code (stored as SHA-256 hash, expires previous active codes, valid for **2 minutes**) |
| `POST` | `/api/Blih/payment/initiate` | Public | Merchant initiates a payment using a valid 6-digit `BlihCode`, `MerchantId`, and `Amount` |
| `GET` | `/api/Blih/payment/pending/{accountId}` | Bearer | Fetches pending BLIH payment awaiting customer confirmation |
| `POST` | `/api/Blih/payment/{paymentId}/confirm` | Bearer | Atomically debits payer, credits merchant (matched by `AccountId` or `AccountNo`), records a `Blih` `MoneyTransaction`, and approves payment |
| `POST` | `/api/Blih/payment/{paymentId}/reject` | Bearer | Rejects a pending BLIH payment (`Failed`) |
| `GET` | `/api/Blih/payment/{paymentId}/status` | Bearer | Checks current payment status (`Pending`, `Approved`, `Failed`) |

### 📜 Audit & 🧪 Testing
| Method | Route | Auth | Description |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/Audit` | Bearer | Returns audit logs for the authenticated customer |
| `GET` | `/api/Audit/all` | Bearer | Returns audit logs across entities |
| `POST` | `/api/Testing/reset` | Public | **Development only** (`403` in Production) — clears all database tables |
| `DELETE` | `/api/Testing/accounts/{id}` | Public | **Development only** (`403` in Production) — deletes an account and its BLIH, transaction, and audit records |

<div align="right">
  <img src="assets/astolfoincorner.png" width="130" alt="Comfy Astolfo in the corner" />
</div>

---

## 🗄️ Database, Auth & Security Notes

- **Database Schema (`JewBankDbContext`)**:
  - Tables: `Accounts`, `Transactions`, `AuditLogs`, `BlihCodes`, `BlihPayments`, `BlihProfiles`.
  - Unique indexes on `Account.AccountNo`, `Account.Email`, and `BlihProfile.AccountId`; non-unique indexes on `MoneyTransaction.SourceAccountId` and `MoneyTransaction.TargetAccountNo`.
  - Schema is initialized automatically on startup with `Database.EnsureCreated()`. If you change the entity schema on an existing SQLite file, delete/recreate the `.db` file (e.g., `./data/jewbank.db`) because EF Migrations are not used.
- **JWT Claims**: Issued tokens include `NameIdentifier`, `Email`, `GivenName`, `Surname`, `Role`, `account_id`, `account_no`, and `currency`.
- **Passwords & BLIH Codes**: Passwords are stored as lowercase hex SHA-256 hashes (accepting either raw passwords or pre-hashed 64-char hex strings); 6-digit BLIH codes are hashed before storage.
- **Forwarded Headers**: `ForwardedHeadersOptions` processes `X-Forwarded-For` and `X-Forwarded-Proto` from Caddy (`KnownIPNetworks` and `KnownProxies` cleared for container networking).

---

## 🐳 Docker + Caddy Deployment

The Compose stack runs two containers:
1. **`goonbank-backend` (`goonbank-api`)**: Built from [Dockerfile](Dockerfile) (`mcr.microsoft.com/dotnet/sdk:10.0` -> `mcr.microsoft.com/dotnet/aspnet:10.0`), listening on port `8000` internally, persisting SQLite in `./data:/app/data`.
2. **`goonbank-proxy` (`caddy`)**: Runs `caddy:2-alpine`, exposing `443:443` and `${GOONBANK_HTTP_PORT:-8090}:8080`.

### Environment Variables

Copy [.env.example](.env.example) to `.env` and set the host/IP clients use (important so Caddy generates a TLS SAN for your IP and sets `default_sni` for IP-based clients without SNI) plus the HTTP port if overriding `8090`:

```bash
cp .env.example .env
# Edit .env, e.g.:
# GOONBANK_HOST=192.168.0.10
# GOONBANK_HTTP_PORT=8090
```

Key `goonbank-api` environment variables configured in [docker-compose.yml](docker-compose.yml):
- `ASPNETCORE_ENVIRONMENT=Production`
- `ASPNETCORE_HTTP_PORTS=8000`
- `ConnectionStrings__DefaultConnection=Data Source=/app/data/jewbank.db`
- `JwtSettings__Secret` (override in production)

### Run & Trust Caddy Root CA

```bash
# Build and start in detached mode
docker compose up -d --build

# View logs
docker compose logs -f

# Export Caddy's internal root CA certificate if mobile/HTTPS clients need to trust it
docker compose exec caddy cat /data/caddy/pki/authorities/local/root.crt > caddy-root.crt
```

---

## 🛠️ Local Development & Integration Tests

Requires the **.NET 10 SDK**:

```bash
# Run API locally (uses Data Source=jewbank.db by default)
dotnet run --project GoonBank/GoonBank.csproj

# Build in Release configuration
dotnet build GoonBank/GoonBank.csproj -c Release

# Run the xUnit integration test suite (20 tests across Auth, Account, Transaction, Blih)
dotnet test GoonBank.sln
```

### 📚 Additional Documentation
- [FRONTEND_API_DOCUMENTATION.md](FRONTEND_API_DOCUMENTATION.md) — Full request/response payloads for the Android client
- [POSTMAN_REQUESTS.md](POSTMAN_REQUESTS.md) & [GoonBank.postman_collection.json](GoonBank.postman_collection.json) — Postman setup & collection
- [GoonBank/GoonBank.http](GoonBank/GoonBank.http) — Interactive `.http` requests

<div align="center">
  <img src="assets/astolfochibiblih.png" width="100" alt="BLIH Approved" />
  <p><em>Stay comfy. Keep gooning. May all your transactions return <code>200 OK</code>. ✨</em></p>
</div>
