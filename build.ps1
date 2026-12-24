# Builds Akuma: launcher → UI → core tests → .\publish\Akuma.exe (launcher) and .\publish\app\Akuma.exe (the self-contained program)
# Needs: .NET 8 SDK, Node.js 20+ (npm), C++ build tools of Visual Studio 2022 or later. Run from any folder: powershell -File build.ps1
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

# Akuma.exe itself: a small native program that clears the environment and starts app\Akuma.exe (see src/Akuma.Launcher/launcher.c)
$launcher = 'src/Akuma.Launcher/bin/Akuma.exe'
Invoke-Step 'Launcher' {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    $vs = if (Test-Path $vswhere) { & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath }
    if (-not $vs) {
        if (-not (Test-Path $launcher)) { throw "Нужны средства сборки C++ (Visual Studio Build Tools) или готовый $launcher — это маленький Akuma.exe из корня архива релиза, не из папки app" }
        Write-Host "Средств сборки C++ нет — беру готовый $launcher" -ForegroundColor Yellow
        $global:LASTEXITCODE = 0
        return
    }
    $version = ([xml](Get-Content src/Akuma.Host/Akuma.Host.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
    New-Item -ItemType Directory -Force (Split-Path $launcher) | Out-Null
    # /MT: no runtime DLL; DEPENDENTLOADFLAG 0x800: every DLL only from System32, before the first line runs
    @"
@echo off
call "$vs\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0.." || exit /b 1
rc /nologo /DVERSION_NUMBERS=$($version.Replace('.', ',')),0 "/DVERSION_TEXT=\"$version\"" /fo bin\launcher.res launcher.rc || exit /b 1
cl /nologo /utf-8 /W4 /WX /O2 /MT /GS /guard:cf launcher.c /Fobin\launcher.obj /Febin\Akuma.exe bin\launcher.res ^
  /link /SUBSYSTEM:WINDOWS /MANIFEST:NO /GUARD:CF /CETCOMPAT /DEPENDENTLOADFLAG:0x800 kernel32.lib user32.lib || exit /b 1
"@ | Set-Content src/Akuma.Launcher/bin/build.cmd -Encoding ascii
    cmd /d /c src\Akuma.Launcher\bin\build.cmd
}

Push-Location ui
try {
    Invoke-Step 'npm ci' { npm ci --no-audit --no-fund }
    Invoke-Step 'UI build' { npm run build }
}
finally { Pop-Location }

$out = if ($Personal) { 'publish-personal' } else { 'publish' }
Remove-Item "$out/Akuma.exe", "$out/app" -Recurse -Force -ErrorAction SilentlyContinue # nothing of an earlier build may be packed
Invoke-Step 'Core tests' { dotnet test tests/Akuma.Core.Tests -c Release --nologo }

# No single-file compression on purpose: compressed assemblies are unpacked into private memory
# (tray: 76 MB instead of 42 MB, over the 60 MB budget). The exe is bigger, a zip of it is not.
Invoke-Step 'Publish' {
    dotnet publish src/Akuma.Host -c Release -r win-x64 --self-contained true --nologo `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:EnableCompressionInSingleFile=false `
        -p:DebugType=none -p:IncludeSourceRevisionInInformationalVersion=false `
        -p:PersonalGuards=$(if ($Personal) { 'true' } else { 'false' }) -o $out/app
}
Copy-Item $launcher $out/Akuma.exe -Force

Write-Host ("Готово: {0} ({1:N1} МБ вместе с app)" -f (Get-Item $out/Akuma.exe).FullName, ((Get-Item $out/Akuma.exe, $out/app/Akuma.exe | Measure-Object Length -Sum).Sum / 1MB)) -ForegroundColor Green
