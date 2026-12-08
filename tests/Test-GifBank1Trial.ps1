$ErrorActionPreference = 'Stop'
$trial = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifBank1Trial.ps1')
$expected = @{
    Begin = 'F2-CB-55-AC-38-01'
    Header = 'F1-CB-55-AC-38-00-00-00-00-02-00-00-00-01-00-03-FA-01-00'
    Finish = 'F2-CB-55-AC-38-02'
    Save = 'AA-CB-55-AC-38'
}
foreach ($frame in $expected.Keys) {
    $bytes = $trial.$frame
    $prefixSize = ($expected[$frame].Length + 1) / 3
    if ($bytes.Length -ne 256 -or [BitConverter]::ToString($bytes, 0, $prefixSize) -ne $expected[$frame] -or
        @($bytes[$prefixSize..255] | Where-Object { $_ -ne 0 }).Count) {
        throw "Malformed $frame frame"
    }
}

$page = $trial.Page
if ($page.Length -ne 256 -or [BitConverter]::ToUInt16($page, 0) -ne 3 -or $trial.PayloadBytes -ne 56 -or
    @($page[56..255] | Where-Object { $_ -ne 0 }).Count) {
    throw 'Unexpected GIF count, payload size or zero padding'
}

# Frame data starts at 2 + 10 x count, the offset the F1.2 boot code derives from bank 1.
$offset = 32
$colours = 0xF800, 0x07E0, 0x001F
foreach ($index in 0..2) {
    $table = 2 + 10 * $index
    if ([BitConverter]::ToUInt16($page, $table + 4) -ne 320 -or
        [BitConverter]::ToUInt16($page, $table + 6) -ne 170 -or
        [BitConverter]::ToUInt16($page, $table + 8) -ne 3) {
        throw 'Frame dimensions or encoding invalid'
    }
    $end = [BitConverter]::ToUInt32($page, $table)
    $pixels = 0
    while ($offset -le $end) {
        $token = [BitConverter]::ToUInt16($page, $offset)
        if (($token -band 0x8000) -eq 0 -or [BitConverter]::ToUInt16($page, $offset + 2) -ne $colours[$index]) {
            throw "Frame $index has an unexpected pixel run"
        }
        $pixels += $token -band 0x7FFF
        $offset += 4
    }
    if ($offset -ne $end + 1 -or $pixels -ne 54400) { throw 'Frame does not decode to 320 × 170' }
}
'Verified the five bank-1 trial frames, three decoded colours and one zero-padded transfer page.'
