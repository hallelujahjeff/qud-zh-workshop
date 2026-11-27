param (
    [Parameter(Mandatory)][string]$Assignments,
    [Parameter(Mandatory)][string]$Inventory,
    [Parameter(Mandatory)][string]$Owner,
    [Parameter(Mandatory)][string]$Stock,
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Cecil
)

$ErrorActionPreference = 'Stop'
$operands = Join-Path $Inventory '方法IL调用与文本差异.csv'
$manifest = Get-Content -LiteralPath (Join-Path $Inventory 'inventory.json') -Raw -Encoding utf8 | ConvertFrom-Json
foreach ($inputFile in @(
    @{ Path = $Stock; Hash = $manifest.stock_sha256 },
    @{ Path = $Archive; Hash = $manifest.patch_sha256 },
    @{ Path = $operands; Hash = $manifest.method_operands_sha256 }
)) {
    if ((Get-FileHash -LiteralPath $inputFile.Path -Algorithm SHA256).Hash -ne $inputFile.Hash) {
        throw "Archive fingerprint differs: $($inputFile.Path)"
    }
}

$assigned = @{}
Import-Csv -LiteralPath $Assignments -Encoding utf8 |
    Where-Object { $_.'负责人' -ceq $Owner -and $_.'状态' -ceq '排队' } |
    ForEach-Object { $assigned[$_.'原版方法令牌'] = $_ }
$deltas = Import-Csv -LiteralPath $operands -Encoding utf8 |
    Where-Object { $assigned.ContainsKey($_.stock_token) } |
    Group-Object -Property stock_token

[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Cecil).Path)
$stockModule = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $Stock).Path)
$archiveModule = [Mono.Cecil.ModuleDefinition]::ReadModule((Resolve-Path -LiteralPath $Archive).Path)

function Same-Sequence($left, $right) {
    if ($left.Count -ne $right.Count) { return $false }
    for ($index = 0; $index -lt $left.Count; $index++) {
        if ($left[$index] -cne $right[$index]) { return $false }
    }
    return $true
}

function Same-Body($left, $right, $oldType, $newType) {
    if (!$left.HasBody -or !$right.HasBody -or $left.Attributes -ne $right.Attributes -or
        $left.ImplAttributes -ne $right.ImplAttributes -or $left.Body.InitLocals -ne $right.Body.InitLocals -or
        $left.Body.ExceptionHandlers.Count -ne 0 -or $right.Body.ExceptionHandlers.Count -ne 0) {
        return $false
    }
    $leftVars = @($left.Body.Variables | ForEach-Object { $_.VariableType.FullName })
    $rightVars = @($right.Body.Variables | ForEach-Object { $_.VariableType.FullName.Replace($newType, $oldType) })
    if (!(Same-Sequence $leftVars $rightVars)) { return $false }
    $leftCode = @($left.Body.Instructions | ForEach-Object { $_.ToString() })
    $rightCode = @($right.Body.Instructions | ForEach-Object {
        if ($_.Operand -is [string]) { $_.ToString() }
        else { $_.ToString().Replace($newType, $oldType) }
    })
    return Same-Sequence $leftCode $rightCode
}

$ctor = '^System\.Void (?<closure>[^:]+/<>c__DisplayClass[0-9]+_[0-9]+(?:__QudL10n)?)::\.ctor\(\)$'
try {
    foreach ($delta in $deltas) {
        if ($delta.Count -ne 2 -or @($delta.Group | Where-Object { $_.kind -cne 'call' }).Count -ne 0) { continue }
        $removed = $delta.Group | Where-Object { $_.stock_count -eq '1' -and $_.archive_count -eq '0' }
        $added = $delta.Group | Where-Object { $_.stock_count -eq '0' -and $_.archive_count -eq '1' }
        if ($removed.first -cnotmatch $ctor) { continue }
        $oldName = $Matches.closure
        if ($added.first -cnotmatch $ctor) { continue }
        $newName = $Matches.closure
        $outer, $oldSimple = $oldName -split '/', 2
        $newOuter, $newSimple = $newName -split '/', 2
        if ($outer -cne $newOuter -or $newSimple -cnotlike '*__QudL10n') { continue }

        $token = [Mono.Cecil.MetadataToken]::new([Convert]::ToUInt32($delta.Name, 16))
        $left = $stockModule.LookupToken($token)
        if ($left.DeclaringType.FullName -cne $outer) { continue }
        $rightOuter = $archiveModule.GetType($outer)
        $right = $rightOuter.Methods | Where-Object { $_.FullName -ceq $left.FullName }
        if (!(Same-Body $left $right $oldName $newName)) { continue }
        $oldClosure = $left.DeclaringType.NestedTypes | Where-Object { $_.Name -ceq $oldSimple }
        $newClosure = $rightOuter.NestedTypes | Where-Object { $_.Name -ceq $newSimple }
        if (!$oldClosure -or !$newClosure -or $oldClosure.Attributes -ne $newClosure.Attributes -or
            $oldClosure.Methods.Count -ne $newClosure.Methods.Count -or $oldClosure.Fields.Count -ne $newClosure.Fields.Count) {
            continue
        }
        $oldFields = @($oldClosure.Fields | ForEach-Object { "$($_.Attributes) $($_.FullName)" } | Sort-Object)
        $newFields = @($newClosure.Fields | ForEach-Object { "$($_.Attributes) $($_.FullName.Replace($newName, $oldName))" } | Sort-Object)
        if (!(Same-Sequence $oldFields $newFields)) { continue }
        $allEquivalent = $true
        foreach ($leftChild in $oldClosure.Methods) {
            $rightChild = $newClosure.Methods | Where-Object { $_.FullName.Replace($newName, $oldName) -ceq $leftChild.FullName }
            if (!(Same-Body $leftChild $rightChild $oldName $newName)) {
                $allEquivalent = $false
                break
            }
        }
        if ($allEquivalent) {
            [pscustomobject]@{
                Token = $delta.Name
                Method = $left.FullName
                StockClosure = $oldName
                ArchiveClosure = $newName
                Instructions = $left.Body.Instructions.Count
                ClosureMethods = $oldClosure.Methods.Count
            }
        }
    }
}
finally {
    $archiveModule.Dispose()
    $stockModule.Dispose()
}
