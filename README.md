# AATS — Accounting, Audit, Tax & Secretarial Desktop Application

**Official Release v1 (v4.8)**

AATS is an enterprise desktop management solution built with **Avalonia UI (.NET 10)** for the Windows desktop client, **ASP.NET Core (.NET 10) Web API** for backend services, **Supabase PostgreSQL** for cloud data persistence, and **Cloudflare R2** (with local disk fallback) for source document storage.

---

## 📖 About the Application

AATS streamlines day-to-day operations for accounting, audit, tax, and corporate secretarial practices in a single unified workspace:

- **Client Management** — Centralized client profiles, officer details, and activity tracking.
- **Audit & Accounts** — Manage Audit & Assurance, Internal Audit, Internal Control, Forensic Audit, Management Accounts, Tax Accounts, and other audit engagements.
- **Tax Filing** — Track CIT, IIT, VAT, WHT, SSCL, and additional tax filings with document attachments and status workflows.
- **Secretarial & Advisory** — Handle Company Registrations, BOI, EPF/ETF & Staff records, Form 15, Business Plans, HR Consulting, Import/Export, Trade Licenses, Trademarks, and related engagements.
- **Role-Based Access Control (RBAC)** — Tailored navigation, permissions, and color-themed workspaces per role (`Admin`, `Audit`, `Tax`, `Secretarial`, and `All`).
- **Document Storage & Email OTP** — Upload, view, download, and delete supporting documents via Cloudflare R2 or local fallback, plus SMTP email OTP verification and password recovery.
- **Reporting & Notifications** — Built-in dashboards, outstanding balance tracking, activity logs, and real-time notifications.

---

## 🏗️ Project Structure

- `AATS Backend/` — .NET 10 solution containing `AATS.API`, `AATS.Application`, `AATS.Domain`, `AATS.Infrastructure`, `AATS.AppHost`, and `AATS.Tests`.
- `AATS Frontend/AATS.Desktop/` — Avalonia UI (.NET 10 Windows) desktop application (`Views`, `ViewModels`, `Models`, `Services`).

---

## 🚀 Quick Start Guide

### Prerequisites
1. **.NET 10 SDK** (see `global.json`, download from [dotnet.microsoft.com](https://dotnet.microsoft.com/download/dotnet/10.0))
2. **Git**
3. **Supabase PostgreSQL** (or another PostgreSQL instance)

---

## 🛠️ Step 1: Database Setup (Supabase)

If setting up or updating a database on Supabase, execute the following SQL migration script in your **Supabase SQL Editor**:

```sql
-- Add Soft Delete & Status Columns
ALTER TABLE branches ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE users ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL, ADD COLUMN IF NOT EXISTS status VARCHAR(50) DEFAULT 'Active';
ALTER TABLE clients ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE audit_records ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE tax_records ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE company_officers ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE staff_members ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE source_documents ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE nexora_requests ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;
ALTER TABLE app_notifications ADD COLUMN IF NOT EXISTS is_deleted BOOLEAN NOT NULL DEFAULT FALSE, ADD COLUMN IF NOT EXISTS deleted_at TIMESTAMPTZ NULL;

-- Soft Delete Indexes
CREATE INDEX IF NOT EXISTS idx_branches_is_deleted ON branches(is_deleted);
CREATE INDEX IF NOT EXISTS idx_users_is_deleted ON users(is_deleted);
CREATE INDEX IF NOT EXISTS idx_clients_is_deleted ON clients(is_deleted);
CREATE INDEX IF NOT EXISTS idx_audit_records_is_deleted ON audit_records(is_deleted);
CREATE INDEX IF NOT EXISTS idx_tax_records_is_deleted ON tax_records(is_deleted);
```

---

## ⚙️ Step 2: Environment Configuration

Copy `AATS Backend/.env.example` to `AATS Backend/.env` (or `AATS Backend/AATS.API/.env`) and configure your credentials:
- `ConnectionStrings__DefaultConnection` — Supabase PostgreSQL connection string
- `Jwt__Key`, `Jwt__Issuer`, `Jwt__Audience` — JWT authentication settings
- `Smtp__*` — SMTP server settings for OTP email delivery
- `CloudflareR2__*` — Cloudflare R2 credentials for cloud document uploads (falls back to local disk storage if unconfigured)

---

## 🖥️ Step 3: Running the Application

### 1. Launch Backend API
Open a terminal in the root project directory:
```bash
cd "AATS Backend\AATS.API"
dotnet run
```
The API server will launch locally at `http://localhost:5152` (with Swagger available in Development mode).

### 2. Launch Desktop Application
Open a second terminal window:
```bash
cd "AATS Frontend\AATS.Desktop"
dotnet run
```
The Avalonia desktop application window will open automatically and connect to `http://localhost:5152`.

---

## 🔐 Default Roles

| Role | Username | Access Scope |
| :--- | :--- | :--- |
| **Admin** | `admin` | Full access to all pages & administrative actions |
| **Audit** | `audit_user` | Client, Dashboard, Audit & Assurance section |
| **Tax** | `tax_user` | Client, Dashboard, Tax Filing section |
| **Secretarial** | `sec_user` | Client, Dashboard, Secretarial & Advisory section |

---

## 🔐 Default Test Login Credentials

| Role | Username | Password |
| :--- | :--- | :--- |
| **Admin** | `admin` | `Admin@123` |
| **Audit** | `audit` | `audit123` |
| **Tax** | `tax` | `tax123` |
| **Secretarial** | `secretarial` | `secretarial23` |
| **All** | `all` | `alll23` |
