# Run as Administrator. Installs the agent as a Windows Service.
# Usage: .\install.ps1 -InstallDir "C:\Program Files\AssetDiscoveryAgent"

param(
    [string]$InstallDir = "C:\Program Files\AssetDiscoveryAgent"
)

$ServiceName = "AssetDiscoveryAgent"
$ExePath = Join-Path $InstallDir "AssetDiscoveryAgent.exe"

if (-not (Test-Path $ExePath)) {
    Write-Error "Publish the app first: dotnet publish -c Release -r win-x64 -o `"$InstallDir`""
    exit 1
}

# Remove existing service if present
if (Get-Service $ServiceName -ErrorAction SilentlyContinue) {
    Stop-Service $ServiceName -Force -ErrorAction SilentlyContinue
    sc.exe delete $ServiceName | Out-Null
    Start-Sleep -Seconds 2
}

# Create the service running as LocalSystem (needed for WMI + HKLM registry access)
sc.exe create $ServiceName binPath= "`"$ExePath`"" start= auto obj= LocalSystem DisplayName= "Asset Discovery Agent" | Out-Null
sc.exe description $ServiceName "Collects hardware/software inventory and health metrics for the AssetManagement system." | Out-Null
sc.exe failure $ServiceName reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null

Start-Service $ServiceName
Write-Host "Service '$ServiceName' installed and started." -ForegroundColor Green
Write-Host "Edit $InstallDir\appsettings.json to set ApiBaseUrl and ApiKey, then: Restart-Service $ServiceName"
