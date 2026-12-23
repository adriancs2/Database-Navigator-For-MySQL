# Database Navigator for MySQL

A lightweight, fast, cross-platform desktop MySQL administration and query tool (Windows, macOS, and Linux), inspired by the classic **MySQL Administrator** and **MySQL GUI Tools**.

Designed for developers and database administrators who prefer a clean, direct, low-overhead workflow for day-to-day MySQL work.

## Key Features

* **Encrypted Server Connection Manager**
  * Save, organize, test, and switch between multiple MySQL server profiles.
  * Connection credentials are encrypted locally with AES-256-GCM using a per-user master key stored in your operating system's native credential vault (Windows Credential Manager / DPAPI, macOS Keychain, or Linux Secret Service), so they can only be decrypted on the same machine under your user account.
* **Catalogs & Schema Explorer**
  * Searchable Schemata sidebar with automatic scroll-position memory for quick switching across databases.
  * View all tables in a schema with Engine, Row counts, Update time, visual `Data length` and `Index length` usage bars, and schema totals.
  * Inspect Schema Indices, Views, and Stored Procedures.
  * Create new schemas, create tables, truncate, or drop tables directly.
* **Visual Table Editor**
  * Create and modify tables with a classic column grid (`PK`, `Datatype`, `NOT NULL`, `AUTO INC`, `UNSIGNED`, `ZEROFILL`, `BINARY`, `Default Value`, and `Comment`).
  * View table Indices, Foreign Keys, Storage Engine/Collation options, and preview or execute generated `CREATE TABLE` / `ALTER TABLE` SQL.
* **Query Browser**
  * Execute SQL queries (`Ctrl+Enter` or `F9`), run `EXPLAIN`, and browse recent query history.
  * Double-click any table in the schema panel to query it immediately.
  * **Right-click any cell** in the result grid to **Copy Cell Value** or **Copy Row as CSV** (and edit or set to `NULL`).
  * **Double-click any cell** to perform a quick inline edit directly in the result grid (`Enter` to save, `Esc` to cancel).
* **Backup & Restore**
  * Export full schemas or selected tables to `.sql` files with configurable dump options (single transaction, `DROP TABLE`, routines, triggers, structure-only, or data-only).
  * Restore `.sql` dump files into the original schema or a different target schema, with options to create missing databases, ignore errors, and select character sets.
* **Server Administration**
  * View Server Information and runtime status metrics.
  * Browse and filter Startup Variables and Global Health/Status counters.
  * Inspect MySQL User Accounts and Active Threads (`SHOW FULL PROCESSLIST`).
