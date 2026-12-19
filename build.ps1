# Builds Akuma: UI → core tests → one self-contained Akuma.exe in .\publish
# Needs: .NET 8 SDK, Node.js 20+ (npm). Run from any folder: powershell -File build.ps1
# -Personal: the owner's own build — their VPN tools are locked in the protection list (see ProtectedNames.Locked), output .\publish-personal
param([switch]$Personal)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Invoke-Step([string]$Name, [scriptblock]$Body) {
    Write-Host "==> $Name" -ForegroundColor Red
    & $Body
    if ($LASTEXITCODE) { throw "$Name failed (exit $LASTEXITCODE)" }
}

# PresentMon (Intel, MIT) is embedded for game recording: only the official release, checked by hash and signature
$presentMon = 'src/Akuma.Host/tools/PresentMon.exe'
$presentMonUrl = 'https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe'
$presentMonSha = '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A'
Invoke-Step 'PresentMon' {
    if (-not (Test-Path $presentMon) -or (Get-FileHash $presentMon -Algorithm SHA256).Hash -ne $presentMonSha) {
        New-Item -ItemType Directory -Force (Split-Path $presentMon) | Out-Null
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $ProgressPreference = 'SilentlyContinue' # the progress bar makes downloads in PowerShell 5.1 crawl
        Invoke-WebRequest $presentMonUrl -OutFile $presentMon -UseBasicParsing
    }
    if ((Get-FileHash $presentMon -Algorithm SHA256).Hash -ne $presentMonSha) {
        Remove-Item $presentMon
        throw 'PresentMon: SHA-256 не совпал с официальным релизом'
    }
    $sig = Get-AuthenticodeSignature $presentMon
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Intel Corporation') {
        Remove-Item $presentMon
        throw "PresentMon: подпись не Intel ($($sig.Status))"
    }
}

Push-Location ui
try {
    Invoke-Step 'npm ci' { npm ci --no-audit --no-fund }
    Invoke-Step 'UI build' { npm run build }
}
finally { Pop-Location }

$out = if ($Personal) { 'publish-personal' } else { 'publish' }
Invoke-Step 'Core tests' { dotnet test tests/Akuma.Core.Tests -c Release --nologo }

# No single-file compression on purpose: compressed assemblies are unpacked into private memory
# (tray: 76 MB instead of 42 MB, over the 60 MB budget). The exe is bigger, a zip of it is not.
Invoke-Step 'Publish' {
    dotnet publish src/Akuma.Host -c Release -r win-x64 --self-contained true --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:EnableCompressionInSingleFile=false `
        -p:DebugType=none -p:IncludeSourceRevisionInInformationalVersion=false `
        -p:PersonalGuards=$(if ($Personal) { 'true' } else { 'false' }) -o $out
}

$exe = Get-Item "$out/Akuma.exe"
Write-Host ("Готово: {0} ({1:N1} МБ)" -f $exe.FullName, ($exe.Length / 1MB)) -ForegroundColor Green
