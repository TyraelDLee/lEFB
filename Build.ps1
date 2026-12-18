param([string]$PackagePath, [switch]$SkipPublish, [switch]$ReusePackage, [string]$BundleName='lEFB-1.3', [switch]$AuthProbe)
$ErrorActionPreference='Stop'
$base=$PSScriptRoot
if ($BundleName -notmatch '^[A-Za-z0-9][A-Za-z0-9.-]*$' -or $BundleName.EndsWith('.')) { throw 'BundleName must be a simple directory name' }
$out=Join-Path (Join-Path $base 'dist') $BundleName
New-Item -ItemType Directory -Path $out -Force | Out-Null
if ((Get-Item -LiteralPath $out -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Bundle directory must not be a link' }
if (-not $SkipPublish) {
    $env:APPDATA=Join-Path $base '.build-profile'; $env:DOTNET_CLI_HOME=$env:APPDATA
    $env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
    dotnet publish (Join-Path $base 'Bridge') -c Release -r win-x64 --self-contained true --configfile (Join-Path $base 'NuGet.Config') -o (Join-Path $out 'service')
    if ($LASTEXITCODE) { throw 'Publish failed' }
    dotnet publish (Join-Path $base 'Setup') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:TargetPlatformDisplayName=Windows --configfile (Join-Path $base 'NuGet.Config') -o (Join-Path $base 'dist\setup-build')
    if ($LASTEXITCODE) { throw 'GUI publish failed' }
}
Copy-Item -LiteralPath (Join-Path $base 'web') -Destination (Join-Path $out 'service') -Recurse -Force
foreach($old in @('navigraph-app.js','navigraph-app.css')) {
    $file=Join-Path $out ('service\web\'+$old)
    if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file}
}
Copy-Item -LiteralPath (Join-Path $base 'dist\setup-build\lEFBSetup.exe') -Destination $out -Force
# SimConnect is only used for the A380 airport surface diagram. Copy the native x64
# runtime provided by the MSFS 2024 SDK just as its dynamic VS build props do.
$sdkRoot = if ($env:MSFS2024_SDK) { $env:MSFS2024_SDK } else { Join-Path $env:SystemDrive "MSFS 2024 SDK" }
$simConnect = Join-Path $sdkRoot "SimConnect SDK/lib/SimConnect.dll"
Copy-Item -LiteralPath $simConnect -Destination (Join-Path $out "service/SimConnect.dll") -Force
# Reused output folders must not retain the retired installer launchers.
foreach($old in @('Common.ps1','Configure.ps1','Stop.ps1','Status.ps1','Uninstall.ps1','Install.cmd','Install.ps1')) { $file=Join-Path $out $old; if(Test-Path -LiteralPath $file){Remove-Item -LiteralPath $file} }
$packageOut=Join-Path $out 'package\zzz-lEFB'
$instruments=Join-Path $packageOut 'html_ui\Pages\VCockpit\Instruments'
$extension=Join-Path $instruments 'lEFB'
$thin = !$PackagePath -and !$ReusePackage
if ($thin) {
    . (Join-Path $base 'installer\Common.ps1')
    if (Test-Path -LiteralPath $packageOut) {
        $safe=Assert-Child $packageOut $out
        Remove-Item -LiteralPath $safe -Recurse -Force
    }
    New-Item -ItemType Directory -Path $extension -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $base 'host') -Destination (Join-Path $extension 'lan-bridge') -Recurse
    Write-Utf8 (Join-Path $extension 'lan-bridge/lan-bridge-config.js') 'window.EFB_LAN_CONFIG = { enabled: false };'
    $version=([xml](Get-Content (Join-Path $base 'Setup/EfbV2Setup.csproj') -Raw)).Project.PropertyGroup.Version
    $manifest=[ordered]@{dependencies=@();content_type='UNKNOWN';title='lEFB Tablet Extension';creator='lEFB';package_version=$version;minimum_game_version='1.0.0';export_type='Community';package_order_hint='PANEL_PATCH'}
    Write-Utf8 (Join-Path $packageOut 'manifest.json') ($manifest | ConvertTo-Json)
    & (Join-Path $base 'Prepare-Shared.ps1') -InstrumentsPath $instruments -ThinImportsFile (Join-Path $out 'tablet-imports.html') -AuthProbe:$AuthProbe
} else {
if (-not $ReusePackage) {
New-Item -ItemType Directory -Path (Split-Path $packageOut) -Force | Out-Null
if (Test-Path -LiteralPath $packageOut) {
    . (Join-Path $base 'installer\Common.ps1')
    $safe=Assert-Child $packageOut $out
    Remove-Item -LiteralPath $safe -Recurse -Force
}
Copy-Item -LiteralPath $PackagePath -Destination $packageOut -Recurse
} elseif (-not (Test-Path -LiteralPath (Join-Path $packageOut 'manifest.json'))) { throw 'No existing package to reuse' }
# Reusing a payload must still refresh and validate the bridge entry points.
$tablet=Join-Path $instruments 'PMDGTablet'
. (Join-Path $base 'installer\Common.ps1')
# Older full builds carried the add-on inside the PMDG model tree.
foreach ($sub in 'shared','lan-bridge') {
    $legacy=Assert-Child (Join-Path $tablet $sub) $packageOut
    if(Test-Path -LiteralPath $legacy){Remove-Item -LiteralPath $legacy -Recurse -Force}
}
New-Item -ItemType Directory -Path $extension -Force | Out-Null
$bridgeFolder=Join-Path $extension 'lan-bridge'

if(Test-Path -LiteralPath $bridgeFolder){$safe=Assert-Child $bridgeFolder $packageOut;Remove-Item -LiteralPath $safe -Recurse -Force}
Copy-Item -LiteralPath (Join-Path $base 'host') -Destination $bridgeFolder -Recurse
$prefix='/Pages/VCockpit/Instruments/lEFB/lan-bridge/'
$tag='<script type="text/html" import-script="'+$prefix+'lan-bridge-config.js"></script>'+"`r`n"+'<script type="text/html" import-script="'+$prefix+'lan-bridge-host.js"></script>'+"`r`n"
. (Join-Path $base 'installer\Common.ps1')
Write-Utf8 (Join-Path $extension 'lan-bridge\lan-bridge-config.js') 'window.EFB_LAN_CONFIG = { enabled: false };'
$entries=@(Get-ChildItem -LiteralPath $tablet -Recurse -File | Where-Object Name -Match '^PMDGTablet(CA|FO)\.html$')
if($entries.Count -eq 0){throw 'No PMDG tablet entry pages in payload'}
$entries | ForEach-Object {
    $text=Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8
    $text=[regex]::Replace($text,'<script\b[^>]*import-script\s*=\s*["''][^"'']*/lan-bridge/lan-bridge-(?:config|host)\.js["''][^>]*>\s*</script>\r?\n?','',[Text.RegularExpressions.RegexOptions]::IgnoreCase)
    Write-Utf8 $_.FullName ($tag+$text)
}
. (Join-Path $base 'Prepare-Shared.ps1') -InstrumentsPath $instruments -AuthProbe:$AuthProbe
}
# Remove stale guides and nested Markdown before indexing the simulator package.
Get-ChildItem -LiteralPath $out -Recurse -File -Force -Filter '*.md' | ForEach-Object {
    $file=Assert-Child $_.FullName $out
    if ($file -notlike "$out\service\navigraph\*") { Remove-Item -LiteralPath $file -Force }
}
Update-Layout $packageOut
foreach($log in @((Join-Path $out 'service\bridge.log'),(Join-Path $out 'service\logs\bridge.log'))){if(Test-Path -LiteralPath $log){Remove-Item -LiteralPath $log}}
# Browser runtime profiles belong to the installed user, never to a release ZIP.
$archivePath=Join-Path (Join-Path $base 'dist') ($BundleName+'-win-x64.zip')
$archiveStream=[IO.File]::Open($archivePath,[IO.FileMode]::Create)
$archive=[IO.Compression.ZipArchive]::new($archiveStream,[IO.Compression.ZipArchiveMode]::Create,$false)
try {
    Get-ChildItem -LiteralPath $out -Recurse -File | ForEach-Object {
        $relative=[IO.Path]::GetRelativePath($out,$_.FullName).Replace('\','/')
        if($_.Extension -ine '.md' -and -not $relative.StartsWith('service/navigraph/',[StringComparison]::OrdinalIgnoreCase)) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$_.FullName,$relative,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
} finally {$archive.Dispose();$archiveStream.Dispose()}
Write-Host "Built: $out"
