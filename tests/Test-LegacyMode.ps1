$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot '../diagnostics/LegacyMode.psm1') -Force

$frame = New-LegacyModeRequest
if ($frame.Length -ne 256 -or [BitConverter]::ToString($frame,0,5) -ne 'DE-CB-55-AC-38' -or
    @($frame[5..255] | Where-Object { $_ -ne 0 }).Count) { throw 'Unexpected mode request' }

# Image, Text and Gif mirror published 5090 observations. Others exercise the source mappings.
$expectedModes = @('BuiltIn1','BuiltIn2','BuiltIn3','Image','Text','Gif','Chibi',$null,$null,'Carousel')
foreach ($code in 1..10) {
    if (!$expectedModes[$code-1]) { continue }
    foreach ($power in 1,2) {
        $bytes = [byte[]](0xDE,$code,$power,2)
        $actual = Read-LegacyModeExchange -WriteStatus 0 -ReadStatus 0 -Reply $bytes
        $expectedPower = if ($power -eq 1) { 'On' } else { 'Off' }
        if ($actual.Status -ne 'Decoded' -or $actual.Mode -ne $expectedModes[$code-1] -or
            $actual.Power -ne $expectedPower -or $actual.RawReply -ne [BitConverter]::ToString($bytes)) {
            throw "Incorrect decode for mode $code power $power"
        }
    }
}

# The inspected DE branch leaves the fourth response byte unspecified.
$otherTrailer = Read-LegacyModeExchange -WriteStatus 0 -ReadStatus 0 -Reply @(0xDE,4,1,0xA5)
if ($otherTrailer.Status -ne 'Decoded' -or $otherTrailer.RawReply -ne 'DE-04-01-A5') {
    throw 'Uninterpreted trailing byte was rejected or lost'
}

$cases = @(
    @{ WriteStatus=-1; ReadStatus=0; Reply=@(0xDE,1,1,2); Expected='WriteFailed' }
    @{ WriteStatus=0; Reply=@(0xDE,1,1,2); Expected='ReadMissing' }
    @{ WriteStatus=0; ReadStatus=-1; Reply=@(0xDE,1,1,2); Expected='ReadFailed' }
    @{ WriteStatus=0; ReadStatus=0; Expected='UnexpectedLength' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,4,1); Expected='UnexpectedLength' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,4,1,2,3); Expected='UnexpectedLength' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xD6,1,1,2); Expected='UnexpectedOpcode' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,0,1,2); Expected='UnknownMode' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,8,1,2); Expected='UnknownMode' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,9,1,2); Expected='UnknownMode' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,0x0B,1,0); Expected='UnknownMode' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,4,0,2); Expected='UnknownPower' }
    @{ WriteStatus=0; ReadStatus=0; Reply=@(0xDE,4,255,2); Expected='UnknownPower' }
)
foreach ($case in $cases) {
    $expected = $case.Expected
    $case.Remove('Expected')
    $actual = Read-LegacyModeExchange @case
    if ($actual.Status -ne $expected -or $null -ne $actual.Mode -or $null -ne $actual.Power) {
        throw "Failed rejection case $expected"
    }
}
"Passed mode request, 16 mode/power combinations, trailing-byte preservation and $($cases.Count) rejection cases."
