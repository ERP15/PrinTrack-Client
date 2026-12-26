# PrintTrack — Integrated Sales and Inventory Management System

PrintTrack is a web-based Sales, Inventory, Credit Collections, and Analytics Management System built for **PrintWeaver Printing Services**. It integrates Point-of-Sale (POS) transactions for retail products and printing services (Printing, Photocopy, and Lamination) with real-time stock tracking, customer credit collection management, role-based access control, immutable audit logging, encrypted database backups, and 30-day sales forecasting.

---

## Main Features by User Role

### Admin (`Admin`)
- **Dashboard:** View total inventory value, realized sales, low-stock alerts, and upcoming/overdue credit collections.
- **Inventory Management (`/Inventory`):** Add, edit, and manage retail products, printing papers (Bond Paper, Copy Paper variants), and lamination items, with stock movement tracking and reorder levels.
- **Analytics & Forecasting (`/Analytics`):** View historical sales trends, generate 30-day sales forecasts via the Python AutoARIMA API (with 80% confidence intervals), and export Analytics PDF reports.
- **Sales & Inventory Reports (`/Admin/SalesReports`, `/Admin/InventoryReports`):** Filter and export reports to PDF, Excel, and CSV.
- **Credit Collections (`/CreditCollections`):** Track customer credit balances, record partial/full credit payments, apply credit adjustments, and monitor due/overdue accounts.
- **Sale Cancellation Review:** Approve or reject Staff sale cancellation requests (creates a `SaleReversal` record without deleting original sales).
- **User Management (`/Admin/User_Management`):** Create, edit, activate/deactivate (with immediate session revocation), and delete user accounts.
- **Audit Logs (`/Admin/AuditLogs`):** View and export tamper-evident system and authentication logs (PDF, Excel, CSV).
- **Database Backup API (`/api/Backup`):** Trigger encrypted manual backups (`AES-256-GCM`), check backup status, and run isolated restore verification.

### Owner (`Owner`)
- Has access to **Dashboard**, **Analytics & Forecasting**, **Sales & Inventory Reports**, **Credit Collections**, **User Management**, **Audit Logs**, and **Database Backup API** (`[Authorize(Roles = "Admin,Owner")]`).
- **Note (`TO CONFIRM`):** `InventoryController` currently uses `[Authorize(Roles = "Admin")]`, so `Owner` accounts cannot access `/Inventory/*` directly unless this role restriction is intentional.

### Staff (`Staff`)
- **Sales / POS Module (`/Staff/Sales`):** Process transactions for **Retail Products**, **Printing**, **Photocopy**, and **Lamination** with automatic real-time stock/paper deduction, server-side price validation, and Cash, GCash, or Credit payment support.
- **Service Price Editor:** Update Printing, Photocopy, and Lamination service prices from the Sales Module modals.
- **Staff Sales Report (`/Staff/StaffSalesReport`):** View and export PDF sales reports scoped strictly to their own processed transactions.
- **Transaction History (`/Staff/TransactionHistory`):** View details of their own transactions and submit **Sale Cancellation Requests** (with reason) for Admin approval.

---

## Tech Stack (Verified Versions)

### Front End
- **ASP.NET Core MVC Razor Views** (`.NET 8.0`)
- **Bootstrap** `5.1.0` (`wwwroot/lib/bootstrap`)
- **jQuery** `3.6.0` (`wwwroot/lib/jquery`)
- **Chart.js** `4.4.0` (loaded via CDN in `_Layout.cshtml`)
- **Font Awesome** `6.5.1` (loaded via CDN in `_Layout.cshtml`)
- **Custom JavaScript:** `wwwroot/js/module/sales.js`, `creditCollections.js`, `inventory-form.js`, `pdf-export.js`, `session-timeout.js`, `site.js`

### Back End (Web Application)
- **ASP.NET Core** `net8.0` (C#)
- **Entity Framework Core** `8.0.23` (`Microsoft.EntityFrameworkCore`, `Tools`, `SqlServer`)
- **Pomelo.EntityFrameworkCore.MySql** `8.0.0` (targeting MySQL `8.0.21+`)
- **BCrypt.Net-Next** `4.1.0` (password hashing)
- **Otp.NET** `1.4.1` (TOTP MFA support)
- **ClosedXML** `0.105.1` (Excel `.xlsx` report export)
- **Rotativa.AspNetCore** `1.4.0` + bundled `wkhtmltopdf.exe` (PDF report export)

### Back End (Python Forecasting & Backup API — `PythonAPI/`)
- **Python** `3.12` or `3.13`
- **Flask** `2.3.3` & **flask-cors** `4.0.0`
- **StatsForecast** `1.7.8` (`AutoARIMA` time-series forecasting)
- **pandas** `3.0.2` & **numpy** `2.4.4`
- **PyJWT** `2.8.0` (HS256 JWT authentication)
- **python-dotenv** `1.0.1`

### Database & Cloud Services
- **MySQL** `8.0+` (local MySQL Server or Azure Database for MySQL)
- **Azure Blob Storage** (optional/production off-site storage for AES-256-GCM encrypted backups)
- **SMTP Server** (e.g., Gmail SMTP on port `587` for MFA OTP and password reset emails)

---

## System Requirements

- **OS:** Windows 10/11 (required for bundled `wwwroot/Rotativa/wkhtmltopdf.exe`; Linux/macOS requires a compatible `wkhtmltopdf` binary — `TO CONFIRM` Linux PDF setup)
- **.NET SDK:** `.NET 8.0 SDK`
- **Python:** `Python 3.12` or `3.13` with `pip` and `venv`
- **Database:** `MySQL Server 8.0+` (plus `mysqldump` and `mysql` CLI tools in `PATH` if using database backup/restore verification)
- **Browser:** Modern Chromium/Firefox/Edge browser with HTTPS support

---

## Folder Structure

```text
PrintTrack/
├── Controllers/           # ASP.NET Core MVC & API controllers (Admin, Staff, Sales, Inventory, Login, Analytics, CreditCollections, Backup)
├── Data/                  # ApplicationDBContext.cs (EF Core DbContext, relationships, ServicePrice seeding)
├── Database/              # Initial SQL dump (printtrack.sql)
├── Migrations/            # EF Core database migrations (including audit log immutability triggers)
├── Models/                # Entity models and view models
├── Properties/            # launchSettings.json (HTTPS/HTTP local profiles)
├── PythonAPI/             # Internal Flask API (app.py, db_backup.py, requirements.txt, .env)
├── Services/              # MFA, Email, AuditLogHelper, SessionActivityService, PythonApiClient, Backup crypto & scheduling
├── Views/                 # Razor views grouped by Admin/, Staff/, Login/, and Shared/
├── wwwroot/               # Static assets (css/, js/, Images/, lib/, Rotativa/)
├── Backups/               # Local encrypted backup files (.sql.enc) and backup logs
├── docs/                  # Project documentation and security guides
├── Program.cs             # App startup, DI, middleware, rate limiter, cookie auth, PythonAPI launcher
├── PrintTrack.csproj      # .NET 8 project file and NuGet dependencies
└── appsettings.json.example
```

---

## Step-by-Step Installation & Database Setup

### 1. Clone the Repository
```bash
git clone <YOUR_REPOSITORY_URL>
cd PrintTrack
```

### 2. Configure ASP.NET Core Settings
1. Copy `appsettings.json.example` to `appsettings.json` (or use .NET User Secrets via `dotnet user-secrets`).
2. Fill in your local MySQL connection string (`ConnectionStrings:DefaultConnection`), `EmailSettings`, `ForecastApi`, and `BackupSettings` (see **Environment Variables Needed** below).

### 3. Set Up the MySQL Database
1. Ensure MySQL Server 8.0+ is running and create an empty database (for example, `printtrack`).
2. **Option A (EF Core Migrations — automatic on startup):**
   - `Program.cs` automatically runs `await dbContext.Database.MigrateAsync();` when the app starts, creating tables, seeding `ServicePrices`, and installing audit log immutability triggers.
   - Or run manually:
     ```bash
     dotnet ef database update
     ```
3. **Option B (SQL Dump):**
   - Import `Database/printtrack.sql` into your MySQL database, then run `dotnet ef database update` so newer migrations (MFA, `IsActive`, `IdempotencyKey`, `SaleCancellationRequests`, and audit log triggers) are applied.
   - *(If using Azure Database for MySQL with binary logging enabled, set server parameter `log_bin_trust_function_creators = ON` so MySQL triggers can be created.)*

### 4. Set Up the Python API Environment
```powershell
cd PythonAPI
python -m venv venv
.\venv\Scripts\Activate.ps1
pip install -r requirements.txt
```
Create a `PythonAPI/.env` file with the required Python environment variables listed below.

### 5. Restore .NET Packages
```powershell
cd ..
dotnet restore
```

---

## Environment Variables & Configuration Keys Needed

> **Security Note:** Never commit real passwords, API keys, or encryption keys to Git. Set these in `appsettings.json` (ignored by Git), .NET User Secrets, `PythonAPI/.env`, or your hosting environment.

### ASP.NET Core Web App (`appsettings.json` / User Secrets / OS Env Vars)
| Key / Environment Variable | Purpose |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Development` or `Production` (enables HSTS and custom error pages in Production) |
| `ConnectionStrings:DefaultConnection` | MySQL connection string (`Server`, `Port`, `Database`, `User`, `Password`) |
| `EmailSettings:From` | Sender email address for MFA OTP and password reset emails |
| `EmailSettings:SmtpServer` | SMTP host (e.g., `smtp.gmail.com`) |
| `EmailSettings:Port` | SMTP port (e.g., `587`) |
| `EmailSettings:Username` | SMTP login username |
| `EmailSettings:Password` | SMTP app password |
| `ForecastApi:BaseUrl` | URL of the Python Flask API (default: `http://127.0.0.1:5000/`) |
| `ForecastApi:ApiKey` | Shared API key matching `PYTHON_API_KEY` in `PythonAPI/.env` |
| `PYTHON_PATH` | *(Optional)* Explicit path to `python.exe` if not using `PythonAPI/venv` |
| `BACKUP_ENCRYPTION_KEY` *(or `BackupSettings:EncryptionKey`)* | Base64-encoded 32-byte (256-bit) AES-GCM encryption key for `.sql.enc` backups |
| `AZURE_STORAGE_CONNECTION_STRING` *(or `BackupSettings:AzureStorageConnectionString`)* | Azure Blob Storage connection string for off-site backups |
| `AZURE_STORAGE_CONTAINER` *(or `BackupSettings:AzureStorageContainer`)* | Target Azure Blob container name |
| `BACKUP_INTERVAL_DAYS` *(or `BackupSettings:IntervalDays`)* | Scheduled backup interval in days (default: `15`) |
| `BACKUP_RETENTION_DAYS` *(or `BackupSettings:RetentionDays`)* | Backup retention period in days (default: `90`) |
| `BACKUP_MIN_RETAINED_BACKUPS` *(or `BackupSettings:MinRetainedBackups`)* | Minimum backups to keep regardless of age (default: `3`) |
| `BACKUP_RUN_RESTORE_TEST_AFTER_SCHEDULED` *(or `BackupSettings:RunRestoreVerificationAfterScheduledBackup`)* | `true` / `false` to run restore verification after scheduled backups |
| `BACKUP_RESTORE_TEST_DB` *(or `BackupSettings:RestoreTestDatabase`)* | Isolated MySQL test database name used for restore verification |
| `BACKUP_ALERT_EMAIL` *(or `BackupSettings:AlertEmail`)* | Email address for backup failure alerts |

### Python Flask API (`PythonAPI/.env`)
| Environment Variable | Purpose |
| --- | --- |
| `JWT_SECRET_KEY` | Secret key used to sign/verify HS256 JWT tokens |
| `PYTHON_API_KEY` | Shared secret key accepted by `POST /auth/token` (must match `ForecastApi:ApiKey`) |
| `FLASK_ENV` | `development` or `production` |
| `API_HOST` | Host interface to bind (default: `127.0.0.1`) |
| `API_PORT` | Port to listen on (default: `5000`) |
| `ConnectionStrings__DefaultConnection` | *(Optional)* MySQL connection string if running `PythonAPI/db_backup.py` standalone |
| `BACKUP_RESTORE_TEST_DB` | *(Optional)* Test database name for `db_backup.py` restore verification |
| `BACKUP_RETENTION_DAYS` | *(Optional)* Retention days for `db_backup.py` (default: `90`) |
| `BACKUP_MIN_RETAINED_BACKUPS` | *(Optional)* Minimum retained backups for `db_backup.py` (default: `3`) |

---

## How to Run the Front End and Back End

The front end (Razor Views + static JS/CSS) is served directly by the ASP.NET Core MVC web application, and **`Program.cs` automatically starts `PythonAPI/app.py`** in the background when the web app starts.

### Recommended Way (HTTPS Profile — Required for Secure Cookies)
```powershell
dotnet run --launch-profile https
```
- **Web App (Front End + Back End):** `https://localhost:7248` *(HTTP `http://localhost:5075` redirects to HTTPS)*
- **Python Forecasting API (auto-started):** `http://127.0.0.1:5000` (health check: `GET http://127.0.0.1:5000/health`)

### Running the Python API Manually (Optional / Troubleshooting)
If you want to start or test `PythonAPI` separately:
```powershell
cd PythonAPI
.\venv\Scripts\python.exe app.py
```

---

## Common Errors & How to Fix Them

| Common Error | Cause | How to Fix |
| --- | --- | --- |
| **Login loops back to `/Login/Login` after entering valid credentials** | Running on plain HTTP (`http://localhost:5075`) instead of HTTPS. `PrintTrack.Auth` sets `CookieSecurePolicy.Always`. | Run with `dotnet run --launch-profile https` and open `https://localhost:7248`. |
| **`Too many failed login attempts. Try again later.`** | 5 failed logins for the same username + IP triggered the 15-minute `IMemoryCache` lockout. | Wait 15 minutes or restart the local app to clear in-memory lockout counters. |
| **`HTTP 429 Too Many Requests`** | Exceeded the global per-IP rate limit of 60 requests/minute. | Wait up to 1 minute for the fixed rate-limit window to reset. |
| **`ForecastApi:ApiKey is missing` or `401 Unauthorized` on Analytics** | `ForecastApi:ApiKey` in ASP.NET Core config does not match `PYTHON_API_KEY` in `PythonAPI/.env`, or Python API is not running. | Ensure both keys match identically and verify `http://127.0.0.1:5000/health` returns `200 OK`. |
| **`At least 14 days of historical sales data are required for forecasting.`** | AutoARIMA requires at least 14 distinct days of sales records. | Ensure the `Sales` table contains at least 14 days of valid (non-voided) sales data. |
| **Cannot connect to Azure MySQL (`Unable to connect ...:3306`)** | Current public IP is not whitelisted in Azure MySQL Firewall, server is stopped, or port `3306` is blocked. | Add your current IP in Azure Portal → MySQL → Networking, confirm server status is Running, and use SSL (`Require`). |
| **`Error 1419` when applying audit log triggers on Azure MySQL** | Binary logging is enabled and `log_bin_trust_function_creators` is `OFF`. | In Azure Portal → MySQL → Server parameters, set `log_bin_trust_function_creators = ON` and save. |
| **PDF export fails (`wkhtmltopdf` error)** | Missing `wwwroot/Rotativa/wkhtmltopdf.exe` or running on a non-Windows OS with the Windows binary. | Verify `wwwroot/Rotativa/wkhtmltopdf.exe` exists on Windows (or install a Linux-compatible `wkhtmltopdf` binary on Linux). |
| **`Email configuration is not properly set up`** | Missing `EmailSettings` values when triggering MFA OTP or Forgot Password. | Configure `EmailSettings:From`, `SmtpServer`, `Port`, `Username`, and `Password` in `appsettings.json` or User Secrets. |

---

## Items Marked `TO CONFIRM`

1. **Owner access to Inventory:** `InventoryController.cs` currently restricts access to `[Authorize(Roles = "Admin")]` (excluding `Owner`), while `AdminController`, `AnalyticsController`, `CreditCollectionsController`, and `BackupController` allow `Admin,Owner`. Confirm whether `Owner` is intentionally excluded from `/Inventory/*`.
2. **Linux PDF Export (`Rotativa`):** `wwwroot/Rotativa/wkhtmltopdf.exe` is a Windows executable; confirm how PDF generation is configured if deploying on Azure Linux App Service.
3. **Production Deployment Branch & Hosting URL:** Confirm the official production Azure URL and deployment workflow settings (the `.github/workflows` file is not present in the local `fixed-multiple-items` branch).
