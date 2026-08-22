# MS Transfer Server/API

ASP.NET Core API for securely pairing an iPhone sender with MS Receiver and transferring JPG, PNG, and PDF files.

## Development run

```powershell
..\.dotnet\dotnet.exe run --project .\MSTransfer.Server.csproj
```

The API stores metadata in SQLite and file bodies under `App_Data`. Raw receiver, sender, and pairing tokens are returned once and only SHA-256 token digests are stored. The Device ID is never treated as a secret.

Production deployments must terminate valid HTTPS, protect and back up `App_Data`, restrict registration, configure rate limiting, and set `Server:PublicBaseUrl` to the public HTTPS origin.

