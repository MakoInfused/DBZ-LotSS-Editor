param(
    [Parameter(Mandatory=$true)][string]$RomPath,
    [string]$BuildFolder = 'Release/net471',
    [string]$OriginalRomPath
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot -Parent
$assembly = [Reflection.Assembly]::LoadFrom("$root\bin\$BuildFolder\DBZ LotSS Editor.exe")
$type = $assembly.GetType('DBZ_LotSS_Editor.BattlerSpriteRenderer')
$private = [Reflection.BindingFlags]'Static,NonPublic'
function Invoke-Renderer($name, [object[]]$arguments) {
    ,$type.GetMethod($name, $private).Invoke($null, $arguments)
}
function Assert($condition, $message) { if (!$condition) { throw $message } }
$rom = [IO.File]::ReadAllBytes((Resolve-Path $RomPath))
$header = Invoke-Renderer 'GetHeaderOffset' @(,$rom)
[byte[]]$original = if ($OriginalRomPath) { [IO.File]::ReadAllBytes((Resolve-Path $OriginalRomPath)) }
$items = (Get-Content -Raw "$root\Resources\SpriteEditor_Battlers.json" | ConvertFrom-Json).List
$offsets = [int[]]@($items | ForEach-Object { [Convert]::ToInt32($_.Offset.Substring(2), 16) })
$total = 0
$parts = 0
$complete = 0
foreach ($id in 0..30) {
    $args = [object[]]@($rom, $id, $null)
    Assert (Invoke-Renderer 'TryReadRuntimeGroup' $args) "Missing group $id"
    $group = $args[2]
    $count = Invoke-Renderer 'GetRuntimePoseSlotCount' @($rom, $group)
    foreach ($slot in 0..($count-1)) {
        $p = $group.GfxListPcOffset + $header + $slot * 3
        $address = [int]$rom[$p] + 256 * [int]$rom[$p+1]
        $bank = [int]$rom[$p+2]
        $gfx = [object[]]@($rom, $bank, $address, $null, 0)
        Assert (Invoke-Renderer 'TryDecodeRuntimeGfxChain' $gfx) "Graphics $id/$slot"
        if ($original) {
            $other = [object[]]@($original, $bank, $address, $null, 0)
            Assert (Invoke-Renderer 'TryDecodeRuntimeGfxChain' $other) "Original graphics $id/$slot"
            Assert ([Convert]::ToBase64String($gfx[3]) -eq [Convert]::ToBase64String($other[3])) "Original mismatch $id/$slot"
        }
        $layout = Invoke-Renderer 'ResolveRuntimePlacementPoseIndex' @($rom, $group, $slot)
        $p = $group.PlacementListPcOffset + $header + $layout * 2
        $address = [int]$rom[$p] + 256 * [int]$rom[$p+1]
        $args = [object[]]@($rom, $group.PlacementBank, $address, 0)
        $records = Invoke-Renderer 'ParseRuntimePlacementRecords' $args
        $part = [object[]]@($rom, $group, $slot, $gfx[4], $null, 0)
        if ($layout -eq $slot -and (Invoke-Renderer 'TryResolveRuntimeGraphicsPart' $part)) {
            # A reference from another frame is not a reconstructed full pose.
            # The production renderer omits this non-standalone entry.
            $parts++; $total++; continue
        }
        Assert (Invoke-Renderer 'IsValidRuntimePosePlacement' @(,$records)) "Placement $id/$slot"
        Assert (Invoke-Renderer 'HasCompleteRuntimePoseTileCoverage' @($gfx[4], $records, $args[3], $group.TileBase, $group.EmitAttrXor)) "Tile coverage $id/$slot"
        $total++
        $complete++
    }
}
Assert ($total -eq 847) "Unexpected slot count: $total (expected 847 for stock tables)"
Assert ($parts -eq 11) "Unexpected shared-part count: $parts"
Assert ($complete -eq 836) "Unexpected renderable-slot count: $complete"
[byte[]]$alternate = if ($header -eq 512) { New-Object byte[] ($rom.Length-512) } else { New-Object byte[] ($rom.Length+512) }
if ($header -eq 512) { [Array]::Copy($rom, 512, $alternate, 0, $alternate.Length) }
else { [Array]::Copy($rom, 0, $alternate, 512, $rom.Length) }
$render = $type.GetMethod('Render', [Reflection.BindingFlags]'Static,Public')
foreach ($id in 0..32) {
    $item = $items[$id]
    $first = $render.Invoke($null, @($rom, $id, $item.Name, $item.Offset, $item.Palette, [int]$item.Size, $offsets, 1))
    $second = $render.Invoke($null, @($alternate, $id, $item.Name, $item.Offset, $item.Palette, [int]$item.Size, $offsets, 1))
    try {
        Assert ($null -ne $first.Bitmap -and $null -ne $second.Bitmap) "Render failed $id"
        if ($id -lt 31) { Assert ($first.Summary -eq 'Runtime battler pose previews') "Unexpected fallback $id" }
        if ($id -in @(14,15,16,18,19,20,21,22,23,24,25)) {
            Assert (!$first.Detail.Contains('incomplete runtime slots 01')) "Unwanted slot-01 notice $id"
            Assert (!$first.Detail.Contains('no standalone pose')) "Unwanted standalone-pose notice $id"
        }
        Assert ((Invoke-Renderer 'GetBitmapSignature' @($first.Bitmap)) -eq (Invoke-Renderer 'GetBitmapSignature' @($second.Bitmap))) "Header mismatch $id"
    } finally {
        if ($first.Bitmap) { $first.Bitmap.Dispose() }
        if ($second.Bitmap) { $second.Bitmap.Dispose() }
    }
}
if (Invoke-Renderer 'HasKnownRecoomeTranslationOverwrite' @(,$rom)) {
    $changed = [byte[]]$rom.Clone()
    $changed[0x081FD7 + $header + 20] = $changed[0x081FD7 + $header + 20] -bxor 1
    Assert (!(Invoke-Renderer 'HasKnownRecoomeTranslationOverwrite' @(,$changed))) 'Recovery must not match edited graphics'
}
if ($original) { Assert (!(Invoke-Renderer 'HasKnownRecoomeTranslationOverwrite' @(,$original))) 'Recovery must not match original graphics' }
"PASS: $total slots checked, $complete directly renderable slots including aliases, $parts non-standalone entries omitted without GUI notices; all 33 sheets header-independent; recovery guard checked."
