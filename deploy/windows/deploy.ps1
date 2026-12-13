<#
.SYNOPSIS
  Publishes Jeddah Shop Finder to IIS on Windows Server (UI + API as one site).

.DESCRIPTION
  Run in PowerShell **as Administrator** from the repo root:
    .\deploy\windows\deploy.ps1 -OraclePwd "Your_Oracle_Pwd" -ArcGisKey "AAPT..."
  First run also sets up the database. Later updates (after git pull):
    .\deploy\windows\deploy.ps1 -ArcGisKey "AAPT..." -SkipDb

  Needs: Oracle Database 23ai Free (Windows), .NET 10 SDK + Hosting Bundle, Node.js 20+, IIS.
#>
param(
    [string] $OraclePwd,                       # SYSTEM password chosen when installing Oracle
    [string] $AppDbPwd = "ShopFinder_123",     # password for the app's own DB user
    [Parameter(Mandatory)] [string] $ArcGisKey,
    [string] $SitePath = "C:\inetpub\jeddah-shop-finder",
    [string] $SiteName = "JeddahShopFinder",
    [int]    $Port = 80,
    [switch] $SkipDb
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$db   = "localhost:1521/FREEPDB1"
$conn = "User Id=shopfinder;Password=$AppDbPwd;Data Source=$db"

function Step($t) { Write-Host "`n== $t" -ForegroundColor Cyan }
function Need($cmd) { if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) { throw "'$cmd' not found. Install it first (see deploy\windows\README.md)." } }

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Run PowerShell as Administrator."
}
Need dotnet; Need npm

# ---------------- 1. Database (first time only) ----------------
if (-not $SkipDb) {
    Need sqlplus
    if (-not $OraclePwd) { throw "Pass -OraclePwd (Oracle SYSTEM password) for the first run, or use -SkipDb." }

    Step "Creating app user"
    $tmp = Join-Path $env:TEMP "create-user.sql"
    (Get-Content "$repo\db\create-user.sql" -Raw) -replace 'ShopFinder_123', $AppDbPwd | Set-Content $tmp -Encoding ascii
    & sqlplus -s "system/$OraclePwd@$db" "@$tmp"

    Step "Creating tables"
    & sqlplus -s "shopfinder/$AppDbPwd@$db" "@$repo\db\schema.sql"

    Step "Loading Jeddah data"
    & dotnet run --project "$repo\backend\ShopFinder.Import" -c Release -- "$repo\data\jeddah" $conn
    if ($LASTEXITCODE -ne 0) { throw "Import failed" }

    Step "Pre-computing hexagon stats"
    & sqlplus -s "shopfinder/$AppDbPwd@$db" "@$repo\db\hex-stats.sql"
}

# ---------------- 2. Front end ----------------
Step "Building the front end"
Push-Location "$repo\frontend"
Set-Content ".env.production.local" "VITE_ARCGIS_API_KEY=$ArcGisKey" -Encoding ascii
& npm install --no-audit --no-fund
& npx vite build
if ($LASTEXITCODE -ne 0) { Pop-Location; throw "Front-end build failed" }
Pop-Location

# ---------------- 3. API ----------------
Import-Module WebAdministration
$poolName = $SiteName
if (Test-Path "IIS:\AppPools\$poolName") { Stop-WebAppPool $poolName -ErrorAction SilentlyContinue; Start-Sleep 3 }

Step "Publishing the API to $SitePath"
& dotnet publish "$repo\backend\ShopFinder.Api" -c Release -o $SitePath
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }
New-Item -ItemType Directory -Force "$SitePath\wwwroot" | Out-Null
Copy-Item "$repo\frontend\dist\*" "$SitePath\wwwroot" -Recurse -Force

@{ ConnectionStrings = @{ Oracle = $conn } } | ConvertTo-Json | Set-Content "$SitePath\appsettings.Production.json" -Encoding utf8

# ---------------- 4. IIS ----------------
Step "Configuring IIS"
if (-not (Test-Path "IIS:\AppPools\$poolName")) {
    New-WebAppPool $poolName | Out-Null
}
Set-ItemProperty "IIS:\AppPools\$poolName" managedRuntimeVersion ""          # "No Managed Code" for ASP.NET Core
Set-ItemProperty "IIS:\AppPools\$poolName" processModel.loadUserProfile $true

if ($Port -eq 80 -and (Get-Website "Default Web Site" -ErrorAction SilentlyContinue)) {
    Stop-Website "Default Web Site" -ErrorAction SilentlyContinue           # frees port 80
}
if (-not (Get-Website $SiteName -ErrorAction SilentlyContinue)) {
    New-Website -Name $SiteName -PhysicalPath $SitePath -ApplicationPool $poolName -Port $Port | Out-Null
} else {
    Set-ItemProperty "IIS:\Sites\$SiteName" physicalPath $SitePath
}
Start-WebAppPool $poolName -ErrorAction SilentlyContinue
Start-Website $SiteName

# ---------------- 5. Firewall ----------------
foreach ($p in 80, 443) {
    if (-not (Get-NetFirewallRule -DisplayName "JeddahShopFinder $p" -ErrorAction SilentlyContinue)) {
        New-NetFirewallRule -DisplayName "JeddahShopFinder $p" -Direction Inbound -Protocol TCP -LocalPort $p -Action Allow | Out-Null
    }
}

Step "Checking"
Start-Sleep 3
try { (Invoke-WebRequest "http://localhost:$Port/api/health" -UseBasicParsing).Content } catch { Write-Warning "Health check failed: $_" }
Write-Host "`nDone. Open http://<server-ip>/  — then run win-acme for HTTPS (see README)." -ForegroundColor Green
