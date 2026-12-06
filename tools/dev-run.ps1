# Runs the portal on http://localhost:5240 against LocalDB (Development settings).
# On the very first start (no users in the database yet) it creates a local test admin "test-admin".
# Its password is generated once and kept in tools\TestLogins.local.txt (git-ignored, this laptop only).
# Run:  powershell -ExecutionPolicy Bypass -File tools\dev-run.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$loginFile = Join-Path $PSScriptRoot 'TestLogins.local.txt'

if (-not (Test-Path $loginFile)) {
    $chars = 'abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789'.ToCharArray()
    $bytes = New-Object byte[] 14
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $pw = -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
    Set-Content -Path $loginFile -Encoding utf8 -Value @(
        '# Local test login for the LocalDB copy only. Never use on a server.',
        'UserName=test-admin',
        "Password=$pw")
}

$values = @{}
Get-Content $loginFile | Where-Object { $_ -match '^(\w+)=(.*)$' } | ForEach-Object { $values[$Matches[1]] = $Matches[2] }

$env:Seed__AdminUserName = $values['UserName']
$env:Seed__AdminDisplayName = 'Test Admin'
$env:Seed__AdminPassword = $values['Password']

dotnet run --project (Join-Path $root 'src\Certificates.Web\Certificates.Web.csproj') --launch-profile http --no-launch-browser
