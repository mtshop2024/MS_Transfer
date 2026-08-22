$ErrorActionPreference = 'Stop'

$projectRoot = $PSScriptRoot
$dotnetPath = Join-Path $projectRoot '.dotnet\dotnet.exe'
$serverDll = Join-Path $projectRoot 'Server\bin\Debug\net10.0\MSTransfer.Server.dll'

if (-not (Test-Path -LiteralPath $dotnetPath)) {
    throw "Local .NET SDK was not found at $dotnetPath"
}

if (-not (Test-Path -LiteralPath $serverDll)) {
    throw "The server has not been built. Run: .\.dotnet\dotnet.exe build .\Server\MSTransfer.Server.csproj"
}

$env:DOTNET_CLI_HOME = Join-Path $projectRoot '.cli-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:ASPNETCORE_ENVIRONMENT = 'Development'

Write-Host 'MS Transfer Server is starting...' -ForegroundColor Cyan
Write-Host 'Local URL: http://127.0.0.1:5098'
Write-Host 'Health:    http://127.0.0.1:5098/health'
Write-Host 'Press Ctrl+C to stop the server.' -ForegroundColor Yellow

Push-Location (Join-Path $projectRoot 'Server')
try {
    & $dotnetPath $serverDll --urls 'http://127.0.0.1:5098'
}
finally {
    Pop-Location
}
