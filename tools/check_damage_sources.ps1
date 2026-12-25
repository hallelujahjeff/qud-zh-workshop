# Report stock damage format strings with no matching code or localization resource.
# This checks literal coverage only. Conditional routes still need game testing.
param([Parameter(Mandatory)][string]$Managed)
$ErrorActionPreference = 'Stop'
$mod = Join-Path $PSScriptRoot '../Mods/Coq_zh_Ehekatl'
$code = (Get-ChildItem $mod -Filter '*.cs' | Get-Content -Raw -Encoding UTF8) -join "`n"
$keys = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($file in Get-ChildItem $mod -Filter '*.xml') {
    $xml = [xml](Get-Content $file.FullName -Raw -Encoding UTF8)
    foreach ($entry in $xml.SelectNodes("//string[starts-with(@ID,'from %t ')]")) {
        if ($entry.Value -or $entry.InnerText.Trim()) { [void]$keys.Add($entry.GetAttribute('ID')) }
    }
}
[void][Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $Managed 'Trivial.Mono.Cecil.dll')).Path)
$game = [Trivial.Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path (Join-Path $Managed 'Assembly-CSharp.dll')).Path)
try {
    $count = 0
    $missing = foreach ($type in $game.MainModule.GetTypes()) {
        foreach ($method in $type.Methods) {
            if (!$method.HasBody) { continue }
            foreach ($op in $method.Body.Instructions) {
                if ($op.OpCode.Name -ne 'ldstr' -or $op.Operand -cnotmatch '^from %t .+[.!]$') { continue }
                $count++
                if (!$keys.Contains($op.Operand) -and !$code.Contains('"' + $op.Operand + '"')) {
                    "$($type.FullName).$($method.Name)  $($op.Operand)"
                }
            }
        }
    }
    if (!$count) { throw 'No stock damage source formats found. Check the game build.' }
    if ($missing) { throw ($missing -join "`n") }
    Write-Output "Game $($game.Name.Version)  $count damage source literals covered"
} finally {
    $game.Dispose()
}
