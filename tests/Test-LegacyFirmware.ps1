$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../diagnostics/LegacyFirmware.psm1') -Force
$frame = New-LegacyFirmwareRequest
if ($frame.Length -ne 256 -or [BitConverter]::ToString($frame, 0, 5) -ne 'D6-CB-55-AC-38' -or
    @($frame[5..255] | Where-Object { $_ -ne 0 }).Count) {
    throw 'Incorrect firmware request bytes'
}

$reference = [byte[]](0xD6, 0x14, 1, 2)
$cases = @(
    @{ WriteStatus = 0; ReadStatus = 0; Reply = @(0xD6,0x12,1,2); Expected = 'LegacyF1.2' }
    @{ WriteStatus = 0; ReadStatus = 0; Reply = $reference; Expected = 'LegacyF1.4' }
    @{ WriteStatus = -1; ReadStatus = 0; Reply = $reference; Expected = 'WriteFailed' }
    @{ WriteStatus = 0; Reply = $reference; Expected = 'ReadMissing' }
    @{ WriteStatus = 0; ReadStatus = -1; Reply = $reference; Expected = 'ReadFailed' }
    @{ WriteStatus = 0; ReadStatus = 0; Expected = 'UnexpectedLength' }
    @{ WriteStatus = 0; ReadStatus = 0; Reply = @(0xD6,0x14); Expected = 'UnexpectedLength' }
    @{ WriteStatus = 0; ReadStatus = 0; Reply = @($reference) + 3; Expected = 'UnexpectedLength' }
    @{ WriteStatus = 0; ReadStatus = 0; Reply = @(0x10,1,1,4); Expected = 'UnrecognizedReply' }
    @{ WriteStatus = 0; ReadStatus = 0; Reply = @(0xD6,0x15,1,2); Expected = 'UnrecognizedReply' }
    @{ WriteStatus = 0; ReadStatus = 0; Reply = @(0xD6,0x14,0,0); Expected = 'UnrecognizedReply' }
)
foreach ($case in $cases) {
    $expected = $case.Expected
    $case.Remove('Expected')
    $actual = Read-LegacyFirmwareExchange @case
    if ($actual -ne $expected) { throw "Expected $expected, got $actual" }
}
"Passed request frame and $($cases.Count) offline reply cases."
