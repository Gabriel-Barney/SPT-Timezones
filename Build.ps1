[CmdletBinding()]
param(
    [string]$SptRoot = 'F:\SPT 4.1.6 - Singleplayer',
    [string]$FikaAssembly,
    [string]$FikaHeadlessAssembly,
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
$projectDirectory = $PSScriptRoot
$sptDirectory = (Resolve-Path -LiteralPath $SptRoot).Path
$buildDirectory = Join-Path $projectDirectory '.build'
if (!$FikaAssembly) {
    $installedFika = Join-Path $sptDirectory 'BepInEx\plugins\Fika\Fika.Core.dll'
    if (Test-Path -LiteralPath $installedFika) { $FikaAssembly = $installedFika }
}
if ($FikaAssembly -and !$FikaHeadlessAssembly) {
    $siblingHeadless = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $FikaAssembly).Path) 'Fika.Headless.dll'
    if (Test-Path -LiteralPath $siblingHeadless) { $FikaHeadlessAssembly = $siblingHeadless }
}
if ($FikaHeadlessAssembly -and !$FikaAssembly) { throw '-FikaHeadlessAssembly also needs -FikaAssembly (Fika.Core.dll).' }
$taskEnvironment = @{
    DOTNET_CLI_HOME = (Join-Path $buildDirectory 'dotnet')
    NUGET_PACKAGES = (Join-Path $buildDirectory 'packages')
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_NOLOGO = '1'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
}
$previousEnvironment = @{}
foreach ($entry in $taskEnvironment.GetEnumerator()) {
    $previousEnvironment[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key, 'Process')
    [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
}
try {
    & dotnet build (Join-Path $projectDirectory 'src\MainTimezones.csproj') -c Release --nologo --verbosity minimal "-p:SptRoot=$sptDirectory" -p:UseSharedCompilation=false -nodeReuse:false
    if ($LASTEXITCODE -ne 0) { throw 'Plugin build failed.' }
    $testProject = Join-Path $projectDirectory 'tests\MainTimezones.Tests.csproj'
    & dotnet build $testProject -c Release --nologo --verbosity minimal "-p:SptRoot=$sptDirectory" -p:UseSharedCompilation=false -nodeReuse:false
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    $testArguments = @($sptDirectory, $projectDirectory)
    if ($FikaAssembly) { $testArguments += (Resolve-Path -LiteralPath $FikaAssembly).Path }
    if ($FikaHeadlessAssembly) { $testArguments += (Resolve-Path -LiteralPath $FikaHeadlessAssembly).Path }
    & dotnet run --project $testProject -c Release --no-build -- @testArguments
    if ($LASTEXITCODE -ne 0) { throw 'Regression/compatibility checks failed.' }
    $fixtureProject = Join-Path $projectDirectory 'tests\Fixture\MainTimezones.Fixture.csproj'
    & dotnet build $fixtureProject -c Release --nologo --verbosity minimal "-p:SptRoot=$sptDirectory" -p:UseSharedCompilation=false -nodeReuse:false
    if ($LASTEXITCODE -ne 0) { throw 'Harmony fixture build failed.' }
    & (Join-Path $projectDirectory 'tests\Fixture\bin\Release\net472\MainTimezones.Fixture.exe')
    if ($LASTEXITCODE -ne 0) { throw 'Harmony fixture checks failed.' }

    $pluginFile = Join-Path $projectDirectory 'src\bin\Release\net472\MainTimezones.dll'
    $packageDirectory = Join-Path $buildDirectory ('package-' + [Guid]::NewGuid().ToString('N'))
    $packagePlugins = Join-Path $packageDirectory 'BepInEx\plugins\MainTimezones'
    $packageConfig = Join-Path $packageDirectory 'BepInEx\config'
    $dist = Join-Path $projectDirectory 'dist'
    New-Item -ItemType Directory -Path $packagePlugins, $packageConfig, $dist -Force | Out-Null
    Copy-Item -LiteralPath $pluginFile -Destination $packagePlugins
    Copy-Item -LiteralPath (Join-Path $projectDirectory 'config\local.main.timezones.cfg') -Destination $packageConfig
    Copy-Item -LiteralPath (Join-Path $projectDirectory 'README.md') -Destination (Join-Path $packageDirectory 'MainTimezones-README.md')
    Copy-Item -LiteralPath (Join-Path $projectDirectory 'LICENSE') -Destination (Join-Path $packageDirectory 'MainTimezones-LICENSE.txt')
    $zipFile = Join-Path $dist 'MainTimezones-SPT-4.1.6-1.2.0.zip'
    # Windows PowerShell's Compress-Archive stores '\' in entry names, which some extractors
    # and mod managers treat as part of the file name. Write '/' as the ZIP format requires.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    if (Test-Path -LiteralPath $zipFile) { Remove-Item -LiteralPath $zipFile }
    $archive = [IO.Compression.ZipFile]::Open($zipFile, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $packageDirectory -Recurse -File) {
            $entryName = $file.FullName.Substring($packageDirectory.Length + 1).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entryName, [IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally { $archive.Dispose() }
    Write-Output "Package: $zipFile"

    if ($Install) {
        $pluginDestination = Join-Path $sptDirectory 'BepInEx\plugins\MainTimezones'
        New-Item -ItemType Directory -Path $pluginDestination -Force | Out-Null
        Copy-Item -LiteralPath $pluginFile -Destination $pluginDestination
        $configDestination = Join-Path $sptDirectory 'BepInEx\config\local.main.timezones.cfg'
        if (!(Test-Path -LiteralPath $configDestination)) {
            Copy-Item -LiteralPath (Join-Path $projectDirectory 'config\local.main.timezones.cfg') -Destination $configDestination
        }
        Copy-Item -LiteralPath (Join-Path $projectDirectory 'README.md') -Destination (Join-Path $pluginDestination 'README.md')
        $installedDll = Join-Path $pluginDestination 'MainTimezones.dll'
        if ((Get-FileHash -LiteralPath $pluginFile).Hash -ne (Get-FileHash -LiteralPath $installedDll).Hash) { throw 'Installed DLL verification failed.' }
        Write-Output "Installed: $installedDll"
    }
}
finally {
    foreach ($entry in $previousEnvironment.GetEnumerator()) {
        [Environment]::SetEnvironmentVariable($entry.Key, $entry.Value, 'Process')
    }
}
