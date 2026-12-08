#Requires -Version 5.1
[CmdletBinding()]
param()

# Fixed three-frame GIF for the bank-1 trial. This script builds frames in memory and opens no device.
$frameSize = 256
$magic = [byte[]](0xCB, 0x55, 0xAC, 0x38)
$colours = [uint16[]](0xF800, 0x07E0, 0x001F)  # Red, green, blue in RGB565.

function New-CommandFrame([byte]$opcode, [byte[]]$arguments) {
    $frame = [byte[]]::new($frameSize)
    $frame[0] = $opcode
    $magic.CopyTo($frame, 1)
    $arguments.CopyTo($frame, 5)
    return ,$frame
}

# Count, one 10-byte entry per frame (inclusive end offset, width, height, RLE type 3), then the frames.
# Each frame is two runs of 32,767 and 21,633 pixels in one colour.
$payload = [Collections.Generic.List[byte]]::new()
$payload.AddRange([BitConverter]::GetBytes([uint16]$colours.Length))
$end = 2 + 10 * $colours.Length - 1
foreach ($colour in $colours) {
    $end += 8
    $payload.AddRange([BitConverter]::GetBytes([uint32]$end))
    $payload.AddRange([BitConverter]::GetBytes([uint16]320))
    $payload.AddRange([BitConverter]::GetBytes([uint16]170))
    $payload.AddRange([BitConverter]::GetBytes([uint16]3))
}
foreach ($colour in $colours) {
    foreach ($run in [uint16]0xFFFF, [uint16]0xD481) {
        $payload.AddRange([BitConverter]::GetBytes($run))
        $payload.AddRange([BitConverter]::GetBytes($colour))
    }
}

$data = [byte[]]::new($frameSize)
$payload.ToArray().CopyTo($data, 0)
[pscustomobject]@{
    PayloadBytes = $payload.Count
    FrameCount = $colours.Length
    FrameDelayMs = 250
    Colours = $colours
    Begin = New-CommandFrame 0xF2 @(0x01)
    Header = New-CommandFrame 0xF1 @(
        0,0,0,0,    # GIF target, routed by the selector; selector 02 routes to bank 1 at address 0
        2,          # animated storage
        0,0,0,1,    # one page
        0,3,        # three frames
        250,1,0     # delay, 4 KiB preparation, template disabled
    )
    Page = $data
    Finish = New-CommandFrame 0xF2 @(0x02)
    Save = New-CommandFrame 0xAA @()
}
