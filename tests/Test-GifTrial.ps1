$ErrorActionPreference = 'Stop'
$trial = & (Join-Path $PSScriptRoot '../diagnostics/Prepare-GifTrial.ps1')
$expected = @{
    Begin = 'F2-CB-55-AC-38-01'
    Header = 'F1-CB-55-AC-38-00-00-00-00-02-00-00-00-01-00-02-FA-01-00'
    Finish = 'F2-CB-55-AC-38-02'
}
foreach ($frame in 'Begin', 'Header', 'Finish') {
    $bytes = $trial.$frame
    $prefixSize = ($expected[$frame].Length + 1) / 3
    if ($bytes.Length -ne 256 -or [BitConverter]::ToString($bytes, 0, $prefixSize) -ne $expected[$frame] -or
        @($bytes[$prefixSize..255] | Where-Object { $_ -ne 0 }).Count) {
        throw "Malformed $frame frame"
    }
}

$page = $trial.Page
if ($page.Length -ne 256 -or [BitConverter]::ToUInt16($page, 0) -ne 2 -or $trial.PayloadBytes -ne 38 -or
    @($page[38..255] | Where-Object { $_ -ne 0 }).Count) {
    throw 'Unexpected GIF count, payload size or zero padding'
}

$offset = 22
foreach ($index in 0, 1) {
    $table = 2 + 10 * $index
    if ([BitConverter]::ToUInt16($page, $table + 4) -ne 320 -or
        [BitConverter]::ToUInt16($page, $table + 6) -ne 170 -or
        [BitConverter]::ToUInt16($page, $table + 8) -ne 3) {
        throw 'Frame dimensions or encoding invalid'
    }
    $end = [BitConverter]::ToUInt32($page, $table)
    $pixels = 0
    $color = @(0x0312,0x9200)[$index]
    while ($offset -le $end) {
        $token = [BitConverter]::ToUInt16($page, $offset)
        if (($token -band 0x8000) -eq 0 -or [BitConverter]::ToUInt16($page, $offset + 2) -ne $color) {
            throw "Frame $index has an unexpected pixel run"
        }
        $pixels += $token -band 0x7FFF
        $offset += 4
    }
    if ($offset -ne $end + 1 -or $pixels -ne 54400) { throw 'Frame does not decode to 320 × 170' }
}
'Verified all four trial frames, both decoded GIF colours, and one zero-padded transfer page.'
