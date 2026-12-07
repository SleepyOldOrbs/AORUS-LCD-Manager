# AORUS LCD Manager

A standalone Windows LCD manager for the Gigabyte AORUS RTX 5080 MASTER ICE. Milestone one provides board identification. Display control is under investigation.

The project card answered the legacy firmware query at address `0x61` with `D6 12 01 02`, identifying LCD firmware **F1.2**. This is a measurement from one card. Other boards with the same PCI ID can use a different LCD protocol. The next hardware milestone is reading the current screen and panel power. [F1.2 research and offline tests](docs/Legacy-LCD.md)

## Run the detector

From the checkout in Windows PowerShell, run ` .\Detect-AorusLcd.ps1 ` and inspect the JSON on stdout. Requires the Windows CIM cmdlets. Exit 0 means inventory succeeded, including machines with no matching board. A query failure produces an error and exit 1. The utility runs once, uses Windows display inventory, and requires neither GCC nor a service.

## Implementation decisions

Use built-in PowerShell for the initial field diagnostic so anyone on Windows 11 can inspect and run it without a build. Use C#/.NET 10 with WPF for the planned Windows-only app. AorusLcd demonstrates a managed NVIDIA transport; WPF offers local bitmap decoding, cropping, scaling and preview. Zig's small native runtime is attractive for a persistent lighting host, but that plugin infrastructure adds little to a one-window LCD tool. Compare self-contained build size and idle resource use when the GUI exists.

Keep board discovery independent from panel identification. A future controller profile must bind evidence of board identity, panel variant and firmware to individually verified capabilities. The UI should expose only capabilities available for that profile. Keep transport behind a single serialized owner, and test command generation against recorded fixtures offline. Never infer upload support from built-in mode support.

Media processing should decode and composite frames, crop to the chosen aspect ratio, resize to profile dimensions and preview timing in memory. The uploader consumes those same frames using profile-specific encoding. Built-in animations use the panel's mode selection. Telemetry should sample the selected GPU through NVIDIA's monitoring interface and feed the panel only while enabled in the running app. Closing the app ends polling. Keep RGB and motherboard SMBus out of scope. OpenRGB coexistence with future LCD transfers needs testing because both applications can access the GPU bus and an application-local lock cannot coordinate them.

## Hardware gate

Keep the panel variant and firmware unknown until supported by evidence for this physical unit. Prefer an existing diagnostic log identifying the panel or a vendor-confirmed mapping for its board revision. If a command-based identification test becomes necessary, document the exact transaction, source and expected response, and obtain explicit user approval before sending it. An ambiguous response ends the test. Require a separate approved initial display-change test after identification. Firmware flashing and speculative bus scans are outside scope.

See [upstream findings and local validation](RESEARCH.md).

On the kickoff machine, Windows PowerShell blocks direct script-file execution under its default policy. After reviewing the script, the verified one-process invocation is:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Detect-AorusLcd.ps1
```
