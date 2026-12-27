# Database Navigator for MySQL

A lightweight, fast desktop MySQL administration and query tool for Windows, inspired by the classic **MySQL Administrator** and **MySQL GUI Tools**.

Designed for developers and database administrators who prefer a clean, direct, low-overhead workflow for day-to-day MySQL work.

## Key Features

* Encrypted Server Connection Manager
* Catalogs & Schema Explorer
* Visual Table Editor
* Query Browser
* Backup & Restore - by using `mysqldump.exe` (default), or the built-in [MySqlBackup.NET.RawBytes](https://github.com/MySqlBackupNET/MySqlBackup.NET.RawBytes).
* Server Administration
* MySQL users management

## Architecture

Windows .NET 10 WinForms + Self-enclosed WebApp. Build by using the following components:

* .NET 10 WinForms
* WebView2
* cshttp - View [cshttp Web Architecture](https://adriancs.com/c-web-architecture-reference-for-cshttp) and [Desktop cshttp Architecture](https://adriancs.com/desktop-app-architecture-guide-winforms-webview2-cshttp).

## Third-Party

[Font Awesome Free 7.3.1](https://fontawesome.com) is bundled in `wwwroot/assets/fontawesome` (icons CC BY 4.0, fonts SIL OFL 1.1, code MIT; see its `LICENSE.txt`).
