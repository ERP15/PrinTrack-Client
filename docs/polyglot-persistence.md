# Polyglot Persistence Design for PrintTrack

## Scope and evidence labels

This document separates **CURRENT** repository evidence from **PROPOSAL** design choices. "Not verified" means the repository does not establish a deployed or operational fact; it is not an assumption that the control exists.

The project targets .NET 8 and references EF Core 8 with Pomelo's MySQL provider in `PrintTrack.csproj`. `Program.cs` configures MySQL server version 8.0.21. `PythonAPI/requirements.txt` pins Flask and forecasting packages, but does not state the Python interpreter version; Python 3.12 is therefore **not verified** by the repository. The schema dump in `Database/printtrack.sql` should not be treated as proof of the live schema because the dump and current EF models/migrations differ in places.

## Task 1 — Analyze and distribute data

| Data type | Where stored today (CURRENT) | Structure (CURRENT) | Needs ACID transactions? | Recommended storage (PROPOSAL) | Reason |
|---|---|---|---|---|---|
| Sales and receipt line items | MySQL tables represented by `Models/Sales.cs` and `Models/SalesDetails.cs`; `ApplicationDBContext` exposes `Sales` and `SalesDetails`. The `SalesController.SaveSale` action writes sale, details, stock deductions, and a basic audit row. | Relational; service detail is a JSON string in a bounded text column/property. | **Yes.** Sale header, lines, stock deduction, and audit event must commit or roll back together. The current action does use a database transaction. | Keep in primary MySQL/InnoDB. | Foreign-key relationships, reporting, and atomic checkout are central business data; a second database adds avoidable consistency risk. |
| Customer credit (utang) | Credit fields are columns on `Sales` (`ClientName`, `DueDate`, `PaymentStatus`). `AdminController.UpdateCreditCollectionStatus` changes status. No separate payment/adjustment ledger model or DbSet was found. | Relational, but payment events and balances are not modeled separately. | **Yes.** A payment, remaining balance, and audit event must be recorded atomically. | Keep sale and proposed `CreditPayments` / adjustment events in MySQL. | Amounts must reconcile to their originating sale. A separate document store is not appropriate for financial balances. |
| Inventory and stock | `Models/Inventory.cs`; MySQL `inventory` table; `ApplicationDBContext.Inventory`. Quantity is stored as a current value. The current sales action deducts it. | Relational; current quantity and product attributes. No active stock-movement DbSet was found. `Database/printtrack.sql` contains an `inventoryusage` table, but its use by current EF code is not verified. | **Yes** for a sale/adjustment and its stock change; each stock movement also needs a durable record. | Keep inventory and a proposed append-only `StockMovements` ledger in MySQL. | Product, category, sale, and movement relationships and atomic quantity changes are important. |
| User accounts and credentials | `Models/User.cs`; MySQL Users table. Passwords are checked and updated using BCrypt in `Controllers/LoginController.cs`. | Relational. Password reset token and expiration are fields on the user. | **Yes** for account changes, reset-token consumption, and permission-affecting updates. | Keep in primary MySQL; store only password hashes and hashed one-time tokens. | Authentication identity and role data need stable relationships and constraints. |
| Audit/activity records | `Models/AuditLog.cs` maps to the MySQL `activitylogs` table. `ApplicationDBContext` exposes `AuditLogs`. The current row contains log ID, optional user ID, action text, and timestamp. | Relational, but action details are currently unstructured free text. | **Yes** with the business operation when proving that an operation was logged is required; the sale action currently writes its audit row in the same transaction. | Keep structured audit events in MySQL; restrict update/delete privileges and preserve history independently of user deletion. | Financial traceability requires a durable relation to the affected record, actor, and before/after state. |
| MFA settings and verification attempts | `Models/MFASettings.cs` and `Models/MFAVerificationAttempt.cs`; MySQL `MFASettings` and `MFAVerificationAttempts`, registered in `ApplicationDBContext`. Email verification codes are persisted by `MFAServices`. | Relational; settings include secret/code fields and serialized backup codes. | **Yes** for consuming a one-time code or backup code so it cannot be reused. | Keep in MySQL, with encrypted/hashed sensitive fields as appropriate and short retention for expired attempts. | Ties each challenge to an account and supports single-use verification. |
| Login session activity | `SessionActivityService` uses `IMemoryCache`; `Program.cs` registers the service as a singleton and checks a session ID claim. | In-memory key-value; process-local and ephemeral. | No database ACID requirement for one process, but session revocation and expiry must be reliable. | Keep process-local for the stated single on-premises app instance; use a shared distributed cache only if multiple app instances are introduced. | A separate Redis service is not justified for a small single-instance shop. In-memory sessions are lost on restart and do not coordinate across instances. |
| Forecast input and results | `AnalyticsController.GetForecastDataAsync` aggregates daily totals from MySQL sales and sends date (`ds`) and total (`y`) values to `PythonApiClient`. `PythonAPI/app.py` processes this list and returns forecast rows as JSON. No forecast-result persistence was found. | Relational source data; transient JSON request/response. | No, if forecasts are generated on demand and not used as financial records. | Keep historical sales in MySQL and pass only the aggregate time series. Store forecast snapshots in MySQL only if the business needs reproducible, auditable historical forecasts. | Forecast output is derived data, not a system of record. Current request avoids customer names and item-level fields. |
| Generated reports and exports | Admin and Inventory controllers create PDF/Excel/CSV responses (for example `Controllers/AdminController.cs` and `Controllers/InventoryController.cs`). No persistent report archive was found. | Generated in memory and returned as downloadable files; persistent retention is not verified. | No, unless a report is formally retained as a business record. | Generate on demand and download; use encrypted file/object storage only if a retention requirement is approved. | Adding a document database for report files would add cost without a demonstrated need. |
| Database backups | `PythonAPI/db_backup.py` invokes `mysqldump` and writes `.sql` files under a local `Backups/data` folder relative to the project. It cleans old `.sql` files after a successful backup. | File-based SQL dumps. | The dump should be a consistent database snapshot; restore is not a normal ACID transaction. | Keep a local operational copy plus an encrypted, access-controlled off-device copy with tested retention and restore. | A second database is unnecessary; a separate backup failure domain is justified. |

### Guide questions

**1. What data is most important?**  
Sales and sale details, credit obligations and payment history, inventory quantities and movement history, user credentials/roles, and audit events are the most important. Losing or altering any of them can affect money, stock, access, or the ability to investigate actions. The current code stores credit status but does not show a separate payment ledger.

**2. Which data require structured relationships and transactions?**  
Sales, line items, inventory, credit payments, users, and audit events belong in relational storage. A checkout must atomically save the sale and its details, deduct stock, and record its audit event. The existing `SaveSale` action begins a MySQL transaction and commits after those operations (`Controllers/SalesController.cs`). This does not by itself provide idempotency, and the current per-line stock checks need protection against duplicate item lines and concurrent sales.

**3. Which data could benefit from document-based storage?**  
No current data type justifies a separate document database. Service specifications are already represented as JSON text in `SalesDetails.ServiceDetails`, but they are attached to a sale and do not justify operating a second database. If service attributes become varied and independently queried, first evaluate a MySQL JSON column with validation and indexes. Use a document database only after measurable query or schema needs justify its operational cost.

**4. Is separate storage needed for uploaded/generated files or activity logs?**  
No upload endpoint or persistent user-upload storage was found in the inspected controllers. PDF/Excel/CSV exports are generated as response files; durable report storage is not verified and should be added only if retention is required. Activity/audit records should remain structured in MySQL, with append-only controls. Backups are different: they should have an encrypted off-device copy, not merely a local dump.

**5. Can existing MySQL handle everything efficiently?**  
For this small, on-premises shop, MySQL is sufficient for operational transactions, inventory, users, audit records, and any future payment/stock-movement ledgers. The forecasting service currently receives a small daily aggregate and returns JSON; it does not need its own database. A second operational database would create cross-database consistency and backup complexity without a demonstrated need. The justified secondary storage is encrypted backup storage (and, only if required by policy, a retained report archive). MySQL alone is not a substitute for an off-device backup.

## Task 2 — Secure multi-database architecture

### Proposed architecture

The diagram deliberately proposes **one operational database** and a separate **backup storage target**, not a second operational database.

```mermaid
flowchart LR
    U["Owner / Cashier<br/>browser on shop workstation"]
    TB1(("TB1<br/>Browser ↔ app"))
    APP["ASP.NET Core MVC backend<br/>cookie auth, role checks,<br/>business rules, EF Core"]
    TB2(("TB2<br/>App ↔ data stores"))
    DB[("Primary MySQL 8<br/>users, sales, credit, inventory,<br/>audit, MFA")]
    BK["Backup worker<br/>mysqldump + encryption"]
    STORE[("Secondary file/object storage<br/>encrypted backups, off-device")]
    TB3(("TB3<br/>App ↔ forecast API"))
    PY["Python Flask forecasting API<br/>private bind + service JWT"]
    SMTP["Email / SMTP provider<br/>MFA and recovery email"]

    U -->|"HTTPS; secure session cookie; user actions"| TB1
    TB1 -->|"authorized MVC/API requests"| APP
    APP -->|"EF Core / Pomelo; parameterized SQL; app DB account"| TB2
    TB2 -->|"sales, stock, accounts, audit, MFA"| DB
    APP -->|"daily aggregate dates + totals; service JWT; loopback or TLS"| TB3
    TB3 -->|"forecast request"| PY
    PY -->|"forecast rows; no customer identity"| TB3
    TB3 -->|"forecast response"| APP
    APP -->|"MFA / password-reset email over SMTP TLS"| SMTP
    BK -->|"scheduled read-only mysqldump request"| DB
    BK -->|"encrypt before transfer; write-only backup credential"| STORE
```

### Database responsibilities and source of truth

**PROPOSAL:** Primary MySQL is the source of truth for users, roles, inventory, sales, sale details, credit obligations/payments, stock movements, MFA records, and structured audit events. The forecast service is a stateless compute service: it receives only the data required for its model and returns derived predictions. It should not own a competing copy of sales or inventory.

**PROPOSAL:** The secondary storage target is an encrypted backup destination, ideally off the shop computer and in a separate failure domain. It is not a live database replica and must not accept normal application writes. If historical forecasts must be audited, store a versioned forecast snapshot in MySQL with generation time and model version; otherwise keep results ephemeral as today.

### Connections and trust boundaries

- **TB1 — browser to app:** **CURRENT:** `Program.cs` configures cookie authentication with HttpOnly, Secure, and SameSite Strict flags, HTTPS redirection, and production HSTS. A production certificate, reverse-proxy configuration, and live redirect/header behavior are **not verified**. **PROPOSAL:** Require HTTPS end-to-end or terminate TLS at a controlled reverse proxy; trust forwarded headers only from known proxy IPs; do not expose MySQL to workstations.
- **TB2 — app to data stores:** **CURRENT:** EF Core uses Pomelo `UseMySql` with the configured `DefaultConnection`; `appsettings.json` has a local MySQL connection configuration. Whether the deployed MySQL connection uses TLS is **not verified**. **PROPOSAL:** Keep MySQL bound to loopback or a private server interface, allow port 3306 only from the app/backup host, use TLS if traffic leaves the host, and use separate database credentials by workload.
- **TB3 — app to forecasting API:** **CURRENT:** `PythonApiClient` obtains a token using an API key and sends a bearer JWT to `/forecast`; `app.py` defaults its bind host to loopback but permits an environment override. Forecast JWTs have a 24-hour expiry. The Flask app enables unrestricted CORS and has fallback secret values. The separate .NET `DatabaseBackupService` posts to the Python backup route without a token, while the Python backup route itself has no JWT decorator. **PROPOSAL:** Bind only to loopback/private service network; require strong configured secrets and short-lived scoped tokens; restrict CORS; validate a strict request schema; authenticate the backup route or remove it from the web-facing API and invoke a local scheduled backup process.
- **Workstations and database network placement:** **CURRENT:** `appsettings.json` configures MySQL at a local address; actual MySQL bind/firewall rules and workstation network access are **not verified**. **PROPOSAL:** The database should listen only on localhost if app and DB share one machine, or on a private interface if separated. Windows Firewall should allow 3306 only from the app and backup hosts. No workstation should have a direct database route or database credentials.

### Authentication and authorization

**CURRENT:** ASP.NET uses cookie authentication. `LoginController` verifies BCrypt password hashes and invokes email MFA when `User.IsMFARequired` is true. Controllers use role attributes such as Admin and Staff. The user model defines roles as a string; an explicit Owner role is not established by the inspected code. Some Staff sale detail/history queries are not scoped to the logged-in Staff member, so role-level authorization alone does not provide per-sale ownership authorization.

**CURRENT:** Forecast calls from `PythonApiClient` use an API-key exchange for a bearer JWT; `/forecast` checks the JWT. **CURRENT GAP:** `/backup-database` does not enforce that decorator, and the actual `DatabaseBackupService` caller does not attach a JWT. Therefore do not describe every service route as authenticated.

**PROPOSAL:** Keep human access through ASP.NET only. Enforce role and resource-level authorization in every handler (including sale ownership). Require Owner/Admin approval only for explicitly designated high-risk changes. Use a dedicated machine identity for forecast calls with short-lived scoped JWTs and rotate keys. The Python service should not be reachable from user workstations.

### Proposed accounts and least-privilege grants

The following are **PROPOSALS**, not accounts or grants verified in the database:

| Proposed account | Intended grants |
|---|---|
| `printtrack_app` | Runtime `SELECT`, `INSERT`, and `UPDATE` only on required application tables. No `GRANT OPTION`, global privileges, or schema DDL. Avoid deletes from sales, audit, payment, and stock-ledger tables; implement corrections as new records. |
| `printtrack_report` | Optional read-only access to approved reporting views/columns. Do not create this account unless reporting workload isolation is useful; the current shop does not require a separate reporting database. |
| `printtrack_backup` | Only the schema/data read privileges needed by the selected `mysqldump` flags, verified in a restore test; no application writes or schema changes. Store its credential in a protected OS secret store, not command-line-visible configuration. |
| `printtrack_migrator` | Temporary deployment-only schema migration privileges. Disable or remove from runtime configuration after migrations. |
| Backup destination identity | Write-only to the dedicated backup prefix/container, with encryption and retention/immutability policies; no read access to unrelated files. |

The current configuration includes connection-string, forecast API-key, and SMTP credential fields in `appsettings.json`/`secrets.json`. `.gitignore` lists those files and `PythonAPI/.env` as ignored, but this does not prove that they were never committed. The workspace has no usable Git repository metadata here, so commit history is **not verified**. Do not include any credential values in this document or source control. Rotate credentials that have appeared in repository/workspace content, then place development secrets in .NET User Secrets or local environment variables and production secrets in a managed OS secret store. Use separate database, SMTP, and API secrets; no root account for application runtime.

## Task 3 — Database security, failure, and recovery

| Challenge | Risk in this system | Prevention | Detection | Recovery / response |
|---|---|---|---|---|
| **1. Database becomes unavailable** | The MVC app depends on MySQL for checkout, inventory, accounts, and reports. Forecast requests also depend on Flask. `Program.cs` configures the MySQL provider; the code has error handling in selected paths, but a database health check and a complete outage procedure were not found. The Flask `/health` endpoint reports API process status, not database readiness. | **PROPOSAL:** Configure explicit startup/readiness checks and timeouts. Use bounded retry with exponential backoff only for transient operations that are safe to retry. Do not retry checkout blindly; combine retry with idempotency keys. Keep forecast optional so its outage does not block ordinary checkout. | Alert on MySQL readiness failures, connection-pool errors, failed checkout counts, disk capacity, and backup age. Add a readiness probe that actually performs a low-cost DB query. | Stop accepting writes safely and show a clear unavailable response; do not claim a sale succeeded when commit status is unknown. Restore MySQL service, reconcile uncertain transactions, and verify stock/sales consistency before reopening. |
| **2. Unauthorized database access** | A local MySQL connection is configured, but network binding and firewall rules are not verified. The current config contains a database credential, and the configuration names the root account; actual MySQL grants are not verified. Forecast secret fallbacks exist in `PythonAPI/app.py`. | **PROPOSAL:** Private/loopback DB bind, firewall allow-list, TLS for remote DB links, rotated secrets, separate least-privilege accounts, no root at runtime, no DB credentials on workstations, and protected secrets outside source control. Enforce append-only audit access in DB privileges. | Review MySQL connection/audit logs and failed logins; alert on unexpected source IPs, privileged grants, and secret access. Periodically verify effective grants and scan deployment configuration for committed secrets. | Revoke/rotate compromised credentials, isolate the affected host, preserve logs and forensic snapshots, restore from a clean backup if integrity is uncertain, and investigate affected transactions. |
| **3. Duplicate records or transactions** | `SalesController.SaveSale` wraps sale, details, inventory deductions, and audit write in a database transaction. However, no idempotency key or unique request constraint was found. A replayed accepted request can create another sale. Stock checks are per line, so duplicate item lines can oversell. | **PROPOSAL:** Require a client-generated operation key unique per cashier/session and enforce a unique database constraint; return the original sale for a retry of the same key. Aggregate duplicate item IDs and use conditional/atomic stock deductions in the same transaction. Add uniqueness constraints for normalized usernames/emails where policy requires. | Alert on duplicate operation keys, suspicious same-user/time/amount transactions, negative stock, and reconciliation mismatches. | Reject or reverse duplicate transactions with linked, audited correction entries; reconcile stock from movement records. Never silently delete a completed sale. |
| **4. Inconsistent information between databases** | **CURRENT:** There is no second live database identified. Forecast inputs are derived from MySQL and sent to Flask; results return as JSON and are not persisted. This avoids current dual-write consistency problems. Backups are a separate file copy, not a second source of truth. | **PROPOSAL:** Keep MySQL authoritative. Keep forecast calls stateless and derived; if forecast snapshots are persisted, save them with model version and generation time. Transfer backups asynchronously, verify checksums, and never write business transactions to a second store. | Compare backup checksums/manifests and backup timestamps. If forecast snapshots are retained, reconcile aggregates against source MySQL data. | Rebuild forecast outputs from MySQL rather than treating stale forecast files as authoritative. Re-copy or regenerate failed backups from the primary database. |
| **5. Data loss or corrupted records** | `SalesController.SaveSale` uses a transaction, but there is no complete stock ledger or payment ledger in the inspected models. `PythonAPI/db_backup.py` creates local plain `.sql` dumps using `mysqldump`, then removes files older than 30 days after a successful run. A daily schedule, encryption, off-device copy, and tested restore procedure were not found. | **PROPOSAL:** Schedule daily encrypted backups with a separate backup account; copy to off-device storage with retention/object lock; maintain audit and stock/payment event history; validate dump completion and checksum. Run restore drills to a disposable server at a defined interval. | Alert on backup job failure, stale backup age, unexpected file size, checksum mismatch, MySQL corruption indicators, and failed restore drills. | Isolate corrupted primary, restore the latest known-good backup to a clean instance, replay verified business events if available, reconcile sales/credit/stock against paper receipts, and record recovery actions in an append-only audit trail. |

## Gaps between current system and proposed design

The following are **PROPOSED implementation changes**, ordered by priority. They are not changes made by this document.

1. **Rotate and protect exposed credentials.** Replace any database, SMTP, and forecast keys present in configuration/workspace content. Confirm whether any were committed; remove secrets from version history if applicable. Use OS-managed secrets in production and separate credentials by service.
2. **Close sale authorization and integrity gaps.** Scope Staff transaction history, detail, reports, and exports to the authenticated processor. Recalculate all prices and totals server-side, including services. Add idempotency keys and unique constraints; aggregate repeated item lines and perform atomic stock updates.
3. **Model financial and stock events.** Add amount-based credit payment and adjustment records, required authorization/reason fields, a stock-movement ledger, and linked void/reversal records. Commit each business action and corresponding audit event atomically.
4. **Strengthen audit durability.** Replace free-text-only entries with structured event fields (actor snapshot/ID, time, action, entity, old/new values, reason, correlation/request ID). Prevent user deletion from cascading into audit history. Deny application-account updates/deletes on audit records; verify DB grants.
5. **Lock down database and API network paths.** Verify MySQL binding/firewall and TLS; provision least-privilege application, migration, and backup accounts. Make the Flask API loopback/private-only, fail startup when secrets are absent/default, restrict CORS, validate request size/schema, and authenticate or remove the backup endpoint.
6. **Create and test backup recovery.** Add a daily schedule, encrypted off-device copies, checksums/retention, failure alerts, and a documented restore drill. Replace root credentials in the backup process with a dedicated limited account. Avoid passing passwords on process command lines.
7. **Add operational checks.** Add database readiness checks, safe transient retry policies, structured health/backup status alerts, reconciliation reports, and a documented recovery procedure.
8. **Improve schema and retention controls.** Verify the live schema against EF migrations; review legacy `Database/printtrack.sql` differences, cascading deletes, and indexes. Define retention for MFA attempts and any future report/forecast archive. Add no new database unless measured needs justify it.

## Assumptions and items to confirm

- The target operating environment is a small shop with one Owner and five Cashiers. **CURRENT code evidence** shows Admin and Staff role names; confirm whether these map to Owner and Cashier or require role changes.
- The project targets .NET 8; the Python interpreter's actual version is **not verified**. Confirm the deployed Python version rather than inferring it from installed virtual environments.
- The MySQL server version is configured as 8.0.21 in `Program.cs`; confirm the actual deployed version and that the live schema matches migrations.
- Confirm whether the app and database run on the same physical machine. The configuration's local database endpoint does not prove deployment topology or firewall behavior.
- Confirm actual TLS settings for browser-to-app, app-to-MySQL, and app-to-Flask connections; application middleware alone does not prove deployment encryption.
- Confirm whether generated reports must be retained, and for how long. No persistent report archive was found in the inspected controllers.
- Confirm backup schedule, off-device destination, encryption key custody, retention requirements, and recovery time/point objectives. These operational settings were not verified in the repository.
- Confirm whether the live MySQL runtime account is actually root and inspect its grants. Configuration names a root account, but live server privileges cannot be verified from source.
- Confirm whether any ignored configuration file or credential was ever committed. `.gitignore` exclusions are present, but repository history is not available in this environment.
- Confirm credit-payment permissions: Staff may need to record customer payments while only an Owner/Admin can approve write-offs or balance adjustments.
