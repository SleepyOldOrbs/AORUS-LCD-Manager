# AORUS LCD Manager

A standalone Windows LCD manager for the Gigabyte AORUS RTX 5080 MASTER ICE. The first desktop build offers built-in screen 2 and the original animation loop on the verified legacy F1.2 profile.

The project card answered the legacy firmware query at address `0x61` with `D6 12 01 02`, identifying LCD firmware **F1.2**. On that card, selecting mode `0x02` changed the visible screen. Selecting `0x0B` brought back the skateboard animation, “Hi Aorus,” and the logo. Other boards with the same PCI ID can use a different LCD protocol. [F1.2 research and hardware verification](docs/Legacy-LCD.md)

This is an independent project. It is not made, endorsed or supported by Gigabyte, AORUS or NVIDIA.

## Supported hardware

Only one configuration has been tested, on one physical card:

| | |
|---|---|
| Card | Gigabyte AORUS GeForce RTX 5080 MASTER ICE (GV-N5080AORUSM-ICE-16GD) |
| PCI identity | `10DE:2C02`, subsystem `1458:418C` |
| LCD firmware | **F1.2**, legacy protocol, reply `D6 12 01 02` at address `0x61` |
| OS | Windows 11 x64 with the NVIDIA driver |

The app refuses any other PCI identity. Every panel operation first checks the F1.2 signature and stops on anything else. Gigabyte lists F1.2 through F1.5 for this card, and other firmware can use a different protocol. Other AORUS cards, including the RTX 5090 MASTER, are not supported. Supporting them would need its own evidence. The detector below reports what Windows sees without touching the panel.

## Read this first

- **Panel writes persist.** **Upload to LCD** permanently replaces the animation stored in one of the panel's two GIF banks and cannot be undone. Upload and the telemetry feed both save the panel's LCD settings. The built-in screens and the original loop are firmware modes and are not overwritten.
- **Close OpenRGB first.** OpenRGB and this app use the same GPU bus, and an app-local lock cannot coordinate them. Close the OpenRGB desktop app and stop its Windows service, if installed, before reading or changing the panel. Do the same for any other lighting tool. **Check bus access** lists the known clients it finds.
- **Don't interrupt an upload.** Keep the PC awake. After a failure, send no other LCD commands until the panel restarts. Sleeping and waking the PC is enough.
- **No flashing, no bus scans.** The project never flashes firmware or probes unknown addresses. The scripts under `diagnostics/` send real panel commands and are kept as the evidence for each verified step. Read a script before running it.
- **No warranty.** This software drives undocumented hardware through the NVIDIA driver. It is provided as is, and you use it at your own risk.

## Build and run the Windows app

Requires Windows x64 and an NVIDIA driver. Building needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). There are no third-party packages. The single-file build includes the .NET Desktop Runtime. Clone the repository and publish it from the checkout:

```powershell
dotnet publish src/AorusLcdManager -c Release -p:PublishProfile=WindowsX64 -o artifacts/AorusLcdManager-Windows-x64
```

Run `artifacts/AorusLcdManager-Windows-x64/AorusLcdManager.exe` directly. For development on a machine with the desktop runtime installed:

```powershell
dotnet run --project src/AorusLcdManager -c Release
```

The app checks for the exact PCI identity at startup through NVIDIA's adapter inventory. Choose **Read panel** to identify the firmware and screen. To change the screen, select one of the two entries and choose **Apply screen**. Apply rechecks the F1.2 signature and starting state. It sends a selection only when the target differs from the current screen, then reads the new mode back. An off panel, unexpected reply or unverified starting mode stops selection.

Use **Check bus access** to see which OpenRGB instance or other known lighting client is running. This checks Windows processes and service state without querying the panel. Close the OpenRGB desktop app and stop its Windows service, if installed, before reading or applying a screen. The app checks the bus again before each exchange. Restart OpenRGB after panel operations. The app runs without GCC or a background service.

On the **Image preview** tab, open or drop a PNG, JPEG, BMP or GIF. Use zoom and position to crop to the 320 × 170 panel aspect ratio. The preview quantizes colours to the panel's RGB565 format. JPEG orientation is applied before cropping, and transparent pixels show against black. **Reset crop** returns to the centered crop. GIF playback uses the source frame delays and loop count, with 100 ms for an unspecified frame delay. Pause or replay it using the playback button. The preview stops advancing when its tab is hidden. Files must be at most 64 MiB. Still images are limited to 32 megapixels and GIFs to 256 frames and 96 MiB of decoded canvas data.

**Upload to LCD** sends the cropped image or animation to the panel. The panel then shows it in GIF mode with its GPU readings drawn on top. Close OpenRGB and stop its service first, and keep the PC awake during the upload. A confirmation lists the size and frame timing before anything is sent. The upload permanently replaces the animation in the panel's inactive GIF bank and saves the panel's LCD settings. It cannot be cancelled once started. The app checks the F1.2 signature and the starting screen, then switches to GIF mode. It sends the upload with the vendor tool's waits and confirms the bank switch and GIF mode by readback. Nothing is retried: the first failure stops the upload. If a failure happens after the upload has started, send no other LCD commands until the panel restarts. Putting the PC to sleep and waking it is enough. F1.2 resumes playback at the second stored frame, so the app stores a copy of the first frame ahead of every upload. A still image becomes two frames. Uploads are limited to 255 visible frames and 3 MiB encoded, which fits either bank. The frame delay is sent in milliseconds, capped at 255. Longer holds repeat a frame. A four-frame test GIF at 500 ms per frame played on the card at about half a second per frame. **Uploaded animation** on the Screen tab shows the stored upload again. [Upload findings](docs/Legacy-LCD.md#two-bank-gif-trial)

**Export LCD payload** saves a ZIP with the cropped, encoded `payload.bin` and a timing and size manifest. Static payloads contain raw RGB565 pixels. Animations use the legacy RLE format and one uniform frame delay. The encoder repeats frames to preserve individual holds when they fit within 256 encoded frames. Larger schedules use a uniform approximation and the export reports it. The preview and export run on the PC while OpenRGB is active.

The **GPU telemetry** tab reads temperature, graphics clock, utilization and instantaneous power once per second from NVIDIA's NVML interface. It identifies the card by the same PCI IDs as screen control. Unavailable metrics show a dash. The tab stops polling when hidden. These readings stay on the PC. The tab also shows memory clock and memory load.

**Show these readings on the LCD** sends them to the panel once a second while the app is open, whichever tab is showing. Close OpenRGB and stop its service first. Starting the feed:

1. Checks the F1.2 signature and that the panel is on in a verified screen.
2. Turns off the fan and FPS widgets, which the driver cannot supply, and confirms this by readback.
3. Saves the panel's LCD settings, so the reload that the first reading triggers after each panel restart changes nothing.
4. Confirms that the screen, GIF bank and widgets are unchanged after the first reading.

The feed then sends temperature, graphics clock, GPU load, memory clock, memory load and power. Power is shown in whole watts. It skips a second while another LCD operation, such as an upload, holds the panel, and stops on the first error. The panel draws its reading widgets for as long as they are switched on, using the last values it received, or built-in placeholder numbers after a restart. Turning the switch off therefore also turns every widget off, confirms that by readback and saves it, so the readings stay gone across sleeps and restarts. **Remove readings from LCD** does the same when no feed is running. [Telemetry findings](docs/Legacy-LCD.md#telemetry-test-result-8-december-2026) [NVIDIA monitoring interface](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html)

The owner successfully selected built-in screen 2 from the desktop app. The app reported F1.2 and confirmed the selected mode by readback. The full round trip to the original loop was verified with the diagnostic harness.

## Run the tests

The offline tests need no card and send nothing to the panel. From the checkout:

```powershell
dotnet run --project tests/ModeControl
```

```powershell
dotnet run --project tests/ImagePreview
```

```powershell
Get-ChildItem tests\Test-*.ps1 | ForEach-Object { powershell.exe -NoProfile -ExecutionPolicy Bypass -File $_.FullName; if ($LASTEXITCODE) { throw "$($_.Name) failed" } }
```

The `tests/Verify-F12*.py` scripts check firmware behaviour by emulating the signed F1.2 image. They need Python 3 with [Unicorn](https://www.unicorn-engine.org/) (`pip install unicorn`) and Gigabyte's official `Gv_lcd_fw_update_N50_ICE_F1.2.exe`, which you download yourself. Each script checks the package's SHA-256 before using it. Pass the package path, for example `python tests/Verify-F12Telemetry.py C:\path\to\Gv_lcd_fw_update_N50_ICE_F1.2.exe`. This repository contains no Gigabyte executables or firmware.

## Run the detector

From the checkout in Windows PowerShell, run ` .\Detect-AorusLcd.ps1 ` and inspect the JSON on stdout. Requires the Windows CIM cmdlets. Exit 0 means inventory succeeded, including machines with no matching board. A query failure produces an error and exit 1. The utility runs once, uses Windows display inventory, and requires neither GCC nor a service.

## Implementation decisions

Use built-in PowerShell for the field diagnostic so anyone on Windows 11 can inspect and run it without a build. The desktop app uses C#/.NET 10 with WPF and the NVIDIA driver already on the machine. WPF also provides bitmap decoding, cropping, scaling and preview for the planned media flow.

Board discovery and panel identification are independent. The F1.2 controller profile verifies the documented board identity, firmware bytes and starting state before applying either verified mode. A mutex serializes panel operations across desktop instances in the same Windows session. Upload support requires its own evidence.

Media processing should decode and composite frames, crop to the chosen aspect ratio, resize to profile dimensions and preview timing in memory. The uploader consumes those same frames using profile-specific encoding. Built-in animations use the panel's mode selection. Telemetry should sample the selected GPU through NVIDIA's monitoring interface and feed the panel only while enabled in the running app. Closing the app ends polling. Keep RGB and motherboard SMBus out of scope. OpenRGB coexistence with future LCD transfers needs testing because both applications can access the GPU bus and an application-local lock cannot coordinate them.

## Hardware gate

These rules governed the work on this card and apply to any new board or firmware. Keep the panel variant and firmware unknown until supported by evidence for the physical unit. Prefer an existing diagnostic log identifying the panel or a vendor-confirmed mapping for its board revision. If a command-based identification test becomes necessary, document the exact transaction, source and expected response, and obtain explicit user approval before sending it. An ambiguous response ends the test. Require a separate approved initial display-change test after identification. Firmware flashing and speculative bus scans are outside scope.

See [upstream findings and local validation](RESEARCH.md).

On the kickoff machine, Windows PowerShell blocks direct script-file execution under its default policy. After reviewing the script, the verified one-process invocation is:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Detect-AorusLcd.ps1
```

## Licence

[MIT](LICENSE). Upstream projects are cited in [RESEARCH.md](RESEARCH.md) and [docs/Legacy-LCD.md](docs/Legacy-LCD.md) by link only. No upstream source code is included. Gigabyte, AORUS and NVIDIA names are used only to identify the hardware.
