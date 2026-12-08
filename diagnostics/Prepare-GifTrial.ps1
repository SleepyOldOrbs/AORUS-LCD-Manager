#Requires -Version 5.1
[CmdletBinding()]
param()

# Fixed two-frame GIF trial. This script builds frames in memory and opens no device.
$frameSize = 256
$magic = [byte[]](0xCB, 0x55, 0xAC, 0x38)

function New-CommandFrame([byte]$opcode, [byte[]]$arguments) {
    $frame = [byte[]]::new($frameSize)
    $frame[0] = $opcode
    $magic.CopyTo($frame, 1)
    $arguments.CopyTo($frame, 5)
    return ,$frame
}

# Two RGB565 solid colours, each encoded as runs of 32,767 and 21,633 pixels.
$payload = [byte[]](
    0x02,0x00,
    0x1D,0x00,0x00,0x00, 0x40,0x01,0xAA,0x00, 0x03,0x00,
    0x25,0x00,0x00,0x00, 0x40,0x01,0xAA,0x00, 0x03,0x00,
    0xFF,0xFF,0x12,0x03, 0x81,0xD4,0x12,0x03,
    0xFF,0xFF,0x00,0x92, 0x81,0xD4,0x00,0x92
)
$data = [byte[]]::new($frameSize)
$payload.CopyTo($data, 0)
[pscustomobject]@{
    PayloadBytes = $payload.Length
    FrameCount = 2
    FrameDelayMs = 250
    Begin = New-CommandFrame 0xF2 @(0x01)
    Header = New-CommandFrame 0xF1 @(
        0,0,0,0,    # GIF target
        2,          # animated storage
        0,0,0,1,    # one page
        0,2,        # two frames
        250,1,0     # delay, 4 KiB preparation, template disabled
    )
    Page = $data
    Finish = New-CommandFrame 0xF2 @(0x02)
}
