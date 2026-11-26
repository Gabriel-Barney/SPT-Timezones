param(
    [string]$SptRoot = 'F:\SPT 4.1.6 - Singleplayer',
    [string]$AssemblyPath,
    [string]$Types = 'EFT.GameDateTime|EFT.RaidSettings|EFT.UI.Matchmaker.LocationConditionsPanel',
    [string]$Methods = '.',
    [string]$Calls,
    [switch]$ListOnly
)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $SptRoot 'BepInEx\core\Mono.Cecil.dll')
if (!$AssemblyPath) { $AssemblyPath = Join-Path $SptRoot 'EscapeFromTarkov_Data\Managed\Assembly-CSharp.dll' }
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($AssemblyPath)
function Get-AllTypes($items) {
    foreach ($item in $items) { $item; Get-AllTypes $item.NestedTypes }
}
foreach ($type in (Get-AllTypes $assembly.MainModule.Types)) {
    if ($Calls) {
        foreach ($method in $type.Methods) {
            if ($method.HasBody -and ($method.Body.Instructions | Where-Object { $_.Operand -and $_.Operand.ToString() -match $Calls })) {
                $method.FullName
                if (!$ListOnly) { $method.Body.Instructions | ForEach-Object { $_.ToString() } }
            }
        }
    } elseif ($type.FullName -match $Types) {
        $type.FullName
        $type.Fields | ForEach-Object { 'FIELD ' + $_.FullName }
        foreach ($method in ($type.Methods | Where-Object { $_.Name -match $Methods })) {
            $method.FullName
            if (!$ListOnly -and $method.HasBody) { $method.Body.Instructions | ForEach-Object { $_.ToString() } }
        }
    }
}
$assembly.Dispose()
