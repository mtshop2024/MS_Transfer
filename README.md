# MS Transfer

This repository contains **MS Receiver for Windows** and the **MS Transfer Server/API**. The iOS application is intentionally reserved for the next phase.

## Requirements

- Windows 10 or later
- .NET 10 SDK
- Visual Studio 2026+ with the **.NET desktop development** workload, or the .NET CLI

## Run

```powershell
dotnet restore .\MS-Transfer.sln
dotnet run --project .\MSReceiver\MSReceiver.csproj
```

In a Debug build, use **Simulate Incoming File** to copy a JPG, JPEG, PNG, or PDF into `Documents\MS Receiver` and test the receive workflow.

Settings are stored under `%LOCALAPPDATA%\MS Transfer\MSReceiver`. Device IDs are randomly generated once and persisted. Future authentication tokens have a DPAPI-backed storage abstraction and must never use the Device ID as a secret.

## Run the development server

```powershell
.\Start-Local-Server.ps1
```

The local ASP.NET server uses SQLite and disk storage under `Server\App_Data`. The free internet-hosted implementation is under `Server\Cloudflare` and uses Workers, D1, and R2. See its README for setup and deployment.
