# Packs the release from an already built .\publish (run build.ps1 first): Akuma.exe, the launcher, and app\Akuma.exe, the program:
# .\release\Akuma-<ver>-win-x64.zip, Akuma-<ver>-HardwareCheck.zip and SHA256SUMS.txt.
# CI runs it after the tests; a release is published only from that checked artifact.
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)

$version = ([xml](Get-Content src/Akuma.Host/Akuma.Host.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not ((Test-Path publish/Akuma.exe) -and (Test-Path publish/app/Akuma.exe))) { throw 'Нет publish\Akuma.exe или publish\app\Akuma.exe — сначала build.ps1' }

# the two must not be mixed up: only the small launcher may ask for administrator rights
function Test-AsksForRights([string]$Path) { [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Resolve-Path $Path))).Contains('level="requireAdministrator"') }
if ((Get-Item publish/Akuma.exe).Length -gt 1MB -or -not (Test-AsksForRights publish/Akuma.exe)) { throw 'publish\Akuma.exe — не запускатор' }
if (Test-AsksForRights publish/app/Akuma.exe) { throw 'publish\app\Akuma.exe не должен сам просить права администратора' }

dotnet publish scripts/HardwareCheck -c Release -r win-x64 --self-contained true --nologo `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:IncludeSourceRevisionInInformationalVersion=false -o publish/check
if ($LASTEXITCODE) { throw "HardwareCheck publish failed ($LASTEXITCODE)" }

$out = 'release'
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
$stage = Join-Path $out 'stage'
New-Item -ItemType Directory -Force "$stage/akuma/app", "$stage/check" | Out-Null

# the archive gets its own short README with absolute links: the repository README points at files that are not in the zip
(Get-Content scripts/release-readme.md -Raw -Encoding UTF8).Replace('{VERSION}', $version) |
    Set-Content "$stage/akuma/README.md" -Encoding UTF8
Copy-Item publish/Akuma.exe, LICENSE, THIRD-PARTY-NOTICES.txt "$stage/akuma"
Copy-Item publish/app/Akuma.exe "$stage/akuma/app"
Copy-Item publish/check/Akuma-HardwareCheck.exe, LICENSE, THIRD-PARTY-NOTICES.txt "$stage/check"
Copy-Item scripts/HardwareCheck/README.md "$stage/check/README.md"

Compress-Archive -Path "$stage/akuma/*" -DestinationPath "$out/Akuma-$version-win-x64.zip" -CompressionLevel Optimal
Compress-Archive -Path "$stage/check/*" -DestinationPath "$out/Akuma-$version-HardwareCheck.zip" -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force

Get-ChildItem $out -Filter *.zip | Sort-Object Name | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
} | Set-Content "$out/SHA256SUMS.txt" -Encoding ascii
Get-ChildItem $out | ForEach-Object { '{0} ({1:N1} МБ)' -f $_.Name, ($_.Length / 1MB) }
