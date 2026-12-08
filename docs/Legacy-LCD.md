# Legacy LCD research on the RTX 5080 MASTER ICE

## What is known on this machine

Windows and NVAPI identified one matching GPU, PCI 10DE:2C02 with subsystem 1458:418C. The approved firmware exchange returned `D6 12 01 02` at 7-bit address 0x61 on NVIDIA port 1 at 400 kHz. Both driver calls succeeded. This establishes the legacy protocol and the panel's reported F1.2. The physical controller part number and current display mode are still unknown. The inventory utility performs passive Windows discovery on every run, so its firmware field remains empty even on a board that matches this report. [Local measurement](../RESEARCH.md)

On 8 December 2026 this card returned `DE 0B 01 00` to the single approved mode query. The power byte indicates on. The observed screen code 0B has no verified mapping in the table below. After the query, the owner saw a character spinning a skateboard and rocking to floating music icons, followed by “Hi Aorus” text and a static logo. The sequence appeared to return to the character. This provides a visual baseline for this card. Subsequent scene-labelled measurements returned 0B in all three scenes (see below). Restoration from this state remains unverified.

## Independent check against Gigabyte's F1.2 package

Windows validated the Authenticode signature from GIGA-BYTE TECHNOLOGY CO., LTD. on the 9,156,056-byte download. Its SHA-256 was `7B08371C48FB7B5FDFD3ED17677720E0C5EF3561E1FF4D7002B276E70F5D0F41`. Two 56,404-byte application images at file offsets 19,932 and 76,341 had identical SHA-256 `8F8F295036A025421CF85BB590FC86620088DECAFB647F3488F7537153F4DAD2`. The package and image hashes match the published extraction manifest. Analysis used the signed download as data. The project contains no vendor executable or firmware image. [Vendor download listing](https://www.aorus.com/us/graphics-cards/gv-n5080aorusm-ice-16gd/support/firmware) · [Extraction manifest](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/gif-firmware-analysis/manifests/ap_firmware_delivery_verifier_output.json)

To reproduce the static check, slice either image by the file offsets and sizes above. Decode the image as ARM Thumb, little-endian, with its first byte at address 0x1000. The addresses below use that base. Capstone 5.0.6 was used for the inspection.

| Image address | Observation | Significance |
| --- | --- | --- |
| 0x7C0C | The D6 branch writes D6 to response byte 0 and 12 hex to byte 1. | Independent corroboration of the version bytes measured on this board. The wrapper's embedded configuration says FW_Ver 1.1, illustrating why package metadata alone is unreliable. |
| 0x7CC0 | The DE branch writes DE to byte 0, copies two bytes from state to reply offsets 1 and 2, and prepares a length of four. | The parser can check the opcode, mode and power. This branch assigns no value to reply byte 3. Preserve the byte in the raw record without requiring a particular value. |
| 0x7F5C | The E5 branch consumes request byte 5 and updates the state byte returned in DE reply byte 1. It also stores to other state locations. | A readback can verify the selected mode. Switching back only establishes that the mode was restored. |
| 0x8532 | The E7 branch stores to the same state location read for DE reply byte 2. | The identified byte is associated with panel power. The on/off meanings below come from the host implementations. |

These observations corroborate the installed version and command family. They do not establish byte-for-byte identity of the firmware on this card with the download.

## Mode query and interpretation

The offline request is a 256-byte zero-filled frame starting `DE CB 55 AC 38`. Host references request four reply bytes. A candidate live test would use the already identified GPU, address, port and speed once. It would read only after a successful write, retain both driver statuses and all returned bytes, and stop. A rejected or malformed reply leaves the state unknown. The offline module exports no transport. [Mode query implementation](../diagnostics/LegacyMode.psm1) · [Host command map](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/experiments/sendimage-tracing/Current_Diagnosis_20260527.md)

| Reply byte 1 (hex) | Interpretation |
| --- | --- |
| 01, 02, 03 | Built-in screens 1, 2 and 3 |
| 04, 05, 06 | Static image, text and animated GIF |
| 07 | Chibi |
| 0A | Carousel |

Reply byte 2 uses 01 for on. The 02/off mapping agrees with the upstream power command and test fixture. Other values remain unknown. Published physical readbacks for image, text and GIF come from a **5090 MASTER ICE**. The eight mode mappings are source-derived. The F1.2 static check identifies the response layout but cannot tell which screen this card is showing. [5090 observations](https://github.com/Maheidem/gigabyte-gpu-lcd/blob/787a1ba21481882a98955389fd314a8864856771/docs/lessons-learned.md) · [rgbctrl mode and power fixtures](https://github.com/ryanries/rgbctrl/blob/fed9c115067459a63f8671af95c5eb76b45af76a/plugins/gigabyte_gpu/lcd.zig) · [AorusLcd host decoder](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/PanelController.cs)

**Restoration limit.** DE contains no overlay flags, interval, carousel playlist, custom content, or animation position. A future built-in screen experiment is easiest to verify when the panel starts on and already shows a built-in screen. Record its mode, compare it with what the user sees, select another built-in screen, then select the original and verify both readback and appearance. Those display changes need their own approval. A custom, carousel, off or ambiguous starting state calls for a different restoration plan. The present test proposal includes only the DE exchange.

## Media, telemetry and OpenRGB

| Feature | Evidence and design consequence |
| --- | --- |
| Image crop and preview | A 5080 MASTER ICE host trace measured 108,812 bytes for a static payload, including a 12-byte header and 320 × 170 × 2 bytes of RGB565 pixels. The candidate preview canvas has a 32:17 aspect ratio. Preserve the crop across preview and encoding. Preview can count as verified on the PC while physical orientation and colour reproduction still require a card test. [5080 trace](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/analysis/sendimage-trace-report.md) |
| GIF timing | AorusLcd composites content into an animation container with a frame table and RLE data. Its encoder chooses one delay from the average source timing unless overridden. A faithful panel preview should show this timing conversion for variable-delay GIFs. F1.2 media capacity and reliable upload limits remain unmeasured here. [Animation encoder](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/GifPayload.cs) |
| Telemetry | AorusLcd sends a one-second keep-alive. rgbctrl suppresses small legacy value changes and refreshes within 30 seconds. Their policies differ enough to require a stationary-value and a changing-value test on F1.2 before choosing a cadence. Sampling the GPU and refreshing the LCD are separate operations. An in-process loop can stop when the app closes. [Feed timing](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/Sensors/SensorFeedTiming.cs) · [rgbctrl legacy behaviour](https://github.com/ryanries/rgbctrl/blob/fed9c115067459a63f8671af95c5eb76b45af76a/docs/devices.md) |
| F1.2 field limitations | Gigabyte's F1.3 release notes for this SKU describe fixes for missing GIFs/GPU readings and black screens following an upload or shutdown. A successful host transfer alone cannot establish that F1.2 displays the media or recovers after shutdown. This is release-history evidence. No such failure has been observed on this card in this project. [Gigabyte releases](https://www.aorus.com/us/graphics-cards/gv-n5080aorusm-ice-16gd/support/firmware) |
| OpenRGB | An existing local OpenRGB log recorded the NVIDIA I²C interface for the exact GPU and subsystem IDs. Registering the interface establishes shared access potential. It gives no evidence of simultaneous writes or a compatible locking scheme. The Windows service was running during offline work. No concurrent LCD traffic was tested. |

## Repeat the offline checks

Run these commands from the repository root. Both consume in-memory bytes only.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-LegacyFirmware.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-LegacyMode.ps1
```

## Two host-side checks

**Can WPF render optimized GIFs frame by frame?** A synthetic 6 × 4 GIF with four frames and delays of 40, 120, 200 and 40 ms was decoded with Windows PresentationCore's GifBitmapDecoder. It returned frame sizes 6 × 4, 1 × 1, 1 × 1 and 6 × 4. The two small frames had offsets (1, 1) and (3, 2), and the third specified disposal method 2. Cropping or scaling each decoded rectangle as though it were a complete picture would visibly corrupt the preview. Compose onto the logical canvas first, respecting transparency, disposal and offsets, then crop and scale the composed image. Keep original GIF timing as input and render a second timing policy when simulating a single-delay panel format. Under the AorusLcd averaging rule this fixture would have a uniform 100 ms delay; the full loop duration would match while the individual holds would change.

**Can Windows obtain telemetry with OpenRGB running?** A single query through the installed NVIDIA driver tool returned one matching adapter at PCI bus 01:00.0. At the time of sampling it reported 37 °C, 1% GPU utilization, 367 MHz graphics clock, 405 MHz memory clock, 1,562 of 16,303 MiB allocated, 1% memory utilization, 0% fan and 18.12 W instantaneous draw. These are one-time observations. Memory activity and allocated memory measure different things. The fan reading is a percentage and cannot establish fan RPM. A future overlay should use explicit units and omit unsupported metrics. This check establishes host-side sampling alongside OpenRGB; the LCD received no telemetry.

Reproduce the read-only host query with the driver's bundled utility:

```powershell
nvidia-smi --query-gpu=name,pci.bus_id,pci.device_id,pci.sub_device_id,temperature.gpu,utilization.gpu,clocks.gr,clocks.mem,memory.used,memory.total,utilization.memory,fan.speed,power.draw.instant --format=csv
```

## Animation timing and capacity on F1.2

The signed F1.2 application provides a second source for the animation header. Using the same package hash, image hash and load base described above, the storage-type-2 branch at 0x7B4E reads header bytes 14 and 15 into a 16-bit count, most significant byte first. It stores byte 16 in a separate one-byte field. This agrees with the host encoder's frame count and uniform delay. Static inspection establishes field widths. Playback timing accuracy and the maximum animation this physical panel can store are open measurements. [Host header builder](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/ProtocolFrames.cs)

**Frame-count boundary.** In memory, the pinned Maheidem packet builder produced count/delay bytes `00 FF FF` for 255 frames at 255 ms, `01 00 FF` for 256 frames at 300 ms, and `01 01 64` for 257 frames at 100 ms. The count crosses 255 successfully and the 300 ms input saturates at 255. AorusLcd's 256-frame decoder cap therefore cannot be taken as proof of an F1.2 storage limit. [Maheidem protocol](https://github.com/Maheidem/gigabyte-gpu-lcd/blob/787a1ba21481882a98955389fd314a8864856771/src/gigabyte_lcd/protocol.py) · [AorusLcd decoder cap](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Gui/Services/GifDecoder.cs)

**Variable timing.** For the four-frame 40/120/200/40 ms example, Maheidem's GIF command chooses the first delay and would encode a 160 ms loop. AorusLcd's average gives a 400 ms loop with four equal holds. An offline conversion can preserve all four holds with a 40 ms interval and 1, 3, 5 and 1 copies of the respective frames. That costs ten encoded frame entries. Compare resulting payload sizes before choosing a timing policy, and preview the actual encoded schedule. No playback policy has been validated on the target panel. [Maheidem GIF command](https://github.com/Maheidem/gigabyte-gpu-lcd/blob/787a1ba21481882a98955389fd314a8864856771/src/gigabyte_lcd/cli.py) · [AorusLcd timing conversion](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/GifPayload.cs)

**Content changes transfer size.** Two synthetic single-frame animations both contained 54,400 RGB565 pixels. The flat black animation occupied 20 bytes including its table and needed one transfer page under the reference encoder. Alternating black and white pixels occupied 108,816 bytes and needed 426 pages. Independently decoding the RLE records reproduced every input pixel in both cases. The table's final offset equalled the last payload byte in both. A short animation can therefore cost more panel storage and bus time than a longer flat-colour animation. A local preview can calculate actual encoded bytes and pages without opening the GPU.

## Correlate a readback with a visible scene

The exact-model PrivateGER driver also lists legacy selection values 07 for Chibi/time and 0A for Carousel. It documents no field identifying the current visible frame. In the signed F1.2 image, the routine at 0x18A4 reads the same mode byte returned by DE and skips that routine's dispatch table for values of eight or greater. This particular table cannot identify the 0B artwork. The package and base used for the inspection are recorded above. [PrivateGER reference](https://github.com/PrivateGER/Gigabyte-Aorus-LCD-Driver/blob/2864474bd21c142bf4135c7cd67b8bc72fd3e70e/docs/protocol-spec.md)

Run the observer without arguments to compile its transport offline. For a separately authorized live observation session use:

```powershell
powershell -NoProfile -STA -ExecutionPolicy Bypass -File diagnostics/Observe-LegacyScenes.ps1 -Capture
```

The window waits for Start before pausing OpenRGB. The administrator prompt is for service control only. Watch the physical GPU and click the corresponding scene while it is visible. Each scene button is available once. The console records the chosen label, UTC start and end of the exchange, NVAPI statuses and raw bytes. The observer checks the PCI match each time. On close it restores the OpenRGB service and desktop client if it paused them. Active capture expires after two minutes. The previous unclassified reply 0B/on is an expected observation; another unclassified state ends the session.

Equal sampled mode bytes across different observed scenes would show that a constant mode can span those samples. Unequal valid replies would demonstrate that the reported mode changed between samples. Neither outcome proves that setting a mode restores the same artwork or playback position.

### Measured result, 8 December 2026

| Observed scene | UTC start | UTC end | Write / read status | Raw reply |
| --- | --- | --- | --- | --- |
| Skateboard / music | 08:21:02.430560 | 08:21:02.450259 | 0 / 0 | DE 0B 01 00 |
| Hi Aorus | 08:21:19.430887 | 08:21:19.441035 | 0 / 0 | DE 0B 01 00 |
| Static logo | 08:21:24.988661 | 08:21:24.993077 | 0 / 0 | DE 0B 01 00 |

Every observed scene reported the same mode and on-state. A DE query alone cannot distinguish these three scenes on this unit. The samples do not cover the transitions between scenes. Use the visible sequence as the local description for 0B on this F1.2 card. Its vendor name and the command sequence that would restore it remain unverified. The capture closed after the third query and the OpenRGB service and desktop client resumed.

## Gigabyte Control Center's legacy screen selector

Inspected the signed GCC 26.11.19.01 offline installer and its signed GBT_VGA_26.11.12.01.exe component from the [5080 MASTER ICE support page](https://www.aorus.com/us/graphics-cards/gv-n5080aorusm-ice-16gd/support/firmware). Used archive extraction and ILSpy 11.2 on the extracted managed assembly. Neither installer nor the assembly was executed. The VGA package SHA-256 was `3CEF009EC6977F2859203B80B0FD430811E77CB3BB98E20ECFEE40D94CFE26BE`; ucVga.dll was `BB181469DD6F662F30B08FB0BF6792A818F5F68640CB6A67083D75C75511E71D`. Only findings are committed.

The bundled device database maps 10DE_1458_418C_2C02 to the exact MASTER ICE model (UiId string 20). The assembly contains both LcdControl and LcdControlEx. The earlier physical firmware response points to the legacy path for this unit.

* **Reading the screen.** GvLcdApi.GetMode reads four bytes and subtracts one from the returned screen byte. It maps the resulting value 9 to UI index 7 for Carousel. Thus the measured 0B becomes UI index 10. LcdControl.LoadSetting accepts nonnegative values and passes the result through to ShowSetting. The inspected legacy DisplayMode enum and per-mode branches cover indices 0 through 7. There is no named index 10 or matching preview branch there.
* **Changing the screen.** The selection handler calls SetMode as soon as the selection changes. Depending on the selection, it can also set overlays, templates or the carousel configuration. Apply calls Save on the normal non-text path. A UI selection and a persistent save are distinct operations.
* **Restoring 0B.** SetMode's arithmetic would encode index 10 as 0B if called with that argument. That calculation supplies no evidence that the legacy selector offers index 10, that the panel treats it as a supported user selection, or that it reconstructs the observed sequence. Retain the raw value and power flag on discovery and defer screen changes from this baseline.
* **Artwork.** The installer contains “HI AORUS” text and distinct animation and pet preview assets. The legacy UI chooses local assets for its preview. A matching text string or similar mascot cannot establish how the panel entered 0B. The documented Carousel path reads its playlist separately through GetLoop, and its normal readback code is 0A.

## F1.2 startup and saved mode

Traced the signed F1.2 image identified above, using the same ARM Thumb load address of 0x1000. The startup code at 0xC53C reads a configuration record into RAM at 0x20002608. It checks the first word and a field at offset 0xF8 before using the record. The loader at 0x3770 copies the record's first byte into the active mode field at 0x2000001F, the same field the DE reply reads. A record whose first byte is 0B can therefore restore the numeric mode at startup. The installed record on this card was never read, so the source of the measured 0B remains open.

| Path | Verified effect |
| --- | --- |
| Startup fallback, 0xB52C | Initializes the record's first word to 02. It puts 0B at offset 0x24, which the loader copies to a separate runtime field at 0x20000033. The fallback's active mode is 02. |
| Mode selection, 0x7F5C | The E5 handler accepts 0B as the selection byte and stores it in the active mode field. It also resets runtime fields. In the traced branch it sets bytes 0x20000038–0x2000003D to 01 00 00 00 00 00. |
| Save, 0x7BFE and 0xB680 | AA sets a pending flag. The main loop checks and clears that flag at 0xC694 and calls the serializer. The serializer copies the active mode and other settings into the record before calling a flash routine. |

Verified those state changes with Unicorn 2.1.4, running isolated Thumb instruction ranges with only the firmware image and synthetic SRAM mapped. The fallback was stopped at 0xB65E before its branch to the flash routine. The loader's mode assignment at 0x3772–0x377A preserved both synthetic inputs, 02 and 0B. The E5 branch from 0x7F5C to 0x7FB4 stored each input and reset the six bytes above. The save serializer from 0xB680 to 0xB904 copied each mode back into the first record word. Emulation stopped before the save branch to the flash routine. The display renderer and onboard assets were outside those emulated ranges.

This establishes a route back to the numeric mode in the firmware's state. A later DE reply of 0B would verify that field alone. Firmware flashing, a factory reset and saving settings all fall outside this investigation.

## How mode 0B plays the loop

The startup trace extends beyond loading the configuration record. At 0xC7EC, after an early display pass, the firmware checks a runtime flag that the E5 handler clears. If the flag is zero, startup sets the active mode byte to 0B at 0xC7F4. With the flag set, that block leaves the current mode in place. In emulation, the same initial mode 02 therefore ended that block in mode 0B or 02 depending on the flag. This documents a firmware-managed route into 0B irrespective of whether the saved mode was already 0B.

The main display dispatch table at 0xC80A sends active mode 0B to 0x9034. The routine cycles through three renderer phases under one mode byte, consistent with the three identical physical readbacks. Labels for the visible scenes come from the owner's observation. The product name of the full sequence remains unknown.

| Phase | Verified F1.2 path |
| --- | --- |
| 1 | Calls 0x9284, which uses the text-slot pixel window starting at 0x0132000C when its enable flag is set. The phase requests an advance after more than 110 calls through this branch. |
| 2 | Calls 0x90BC, which uses the static-image pixel window starting at 0x0130000C. The phase requests an advance after more than 180 calls through this branch. |
| 3 | Calls the character renderer shared with part of mode 07. The page and repetition counters in that renderer eventually set the advance flag. When processing that flag, 0x9034 wraps phase 3 back to 1. |

The reported mode is separate from the phase byte at 0x2000005C, the advance flag at 0x20000057 and the phase counter at 0x2000014C. An isolated Unicorn 2.1.4 run mapped the signed image and synthetic SRAM. It verified the dispatch for modes 02 and 0B, phase transitions 0→1→2→3→1 when an advance was pending, and the text flag's effect on the selected read window. In a simulated E5 round trip from 0B to 02 and back, including one call through the mode 02 renderer, the three phase controls kept their starting values. Calls that access display hardware or artwork were stubbed. The results support trying a mode-only round trip while the existing artwork and configuration remain available. They do not establish physical playback timing or pixel output.

### Candidate first screen change

Obtain approval for a single mode-only round trip on the verified F1.2 board with OpenRGB paused. Use the established address 0x61, NVAPI port 1 and 400 kHz throughout. First read DE once and require mode 0B with the panel on. Select built-in mode 02 using E5, then read DE and have the owner confirm that the display changed. Attempt restoration using E5 with mode 0B, read DE once and watch for all three scenes to return. If the selection was attempted and its result is ambiguous, attempt the one approved restoration while the same GPU and bus remain available. Record driver statuses and visual results. Exclude save, flash, content upload, power, carousel and overlay commands from the round trip.

### Physical mode-only round trip, 8 December 2026

The owner approved the test and paused OpenRGB through the Windows service helper. Each transfer used the established PCI match, GPU port 1, address 0x61 and 400 kHz.

| Action | UTC | Result |
| --- | --- | --- |
| Read baseline | 08:41:52.346773 | DE 0B 01 00 |
| Select mode 02, then read | 08:41:52.394775 / 08:41:52.410773 | DE 02 01 00 |
| Select mode 0B, then read | 08:42:03.087160 / 08:42:03.118163 | DE 0B 01 00 |

All five writes and three reads returned NVAPI status 0. The owner confirmed a visible screen change after selecting mode 02 and confirmed that all three original scenes returned after restoring mode 0B. Readback confirmed the panel remained on and returned to numeric mode 0B. This validates a mode-only restoration of the loop on this F1.2 card with its existing artwork and settings. The test used only DE queries and E5 selections. The OpenRGB service and its original minimized desktop client were restored and verified.

### Desktop app confirmation, 8 December 2026

The owner selected Built-in screen 2 in the WPF app and saw frame rate, TGP, GPU temperature and GPU clock on the physical panel. The app displayed Legacy LCD firmware F1.2, Built-in screen 2 and confirmation by mode readback. This establishes the screen layout and successful selection from the desktop app. The current app sends mode selections and status queries only. The source, freshness and accuracy of the displayed metric values were outside this check.

## First telemetry frame on F1.2

The signed F1.2 image's branch at 0x7EF4 copies all eight telemetry values from E3 into runtime memory before checking a byte at 0x20000052. When that byte is zero, the firmware sets it and invokes the same configuration loader used during startup. The loader brings the mode, flags, carousel and other settings into RAM from the configuration record already in memory. The portion of E3 examined ends at 0x7F58. The reload in that branch does not call the firmware's flash writer. [Upstream E3 encoder](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/PanelController.cs) · [F1.4 parser observations](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/gif-firmware-analysis/reports/AP_Parser_Command_Catalog_64KB_Readback_Search_20260601.md)

Emulated the F1.2 E3 branch from 0x7EF4 through 0x7F58 with its actual configuration loader. Synthetic power, FPS and clock values decoded as 131 W, 60 FPS and 1824 MHz. With the byte initially zero, the test's starting mode 0B changed to saved mode 02 and the temperature overlay flag changed from enabled to disabled. With the byte already one, the same E3 frame preserved the mode and flag while replacing the readings. This demonstrates a side effect even if the host sends no mode-selection or overlay-configuration frame.

The live card's byte value and saved configuration are unknown. DF reports active overlay flags and interval, and DE reports active mode and power. Those readbacks alone cannot establish what E3 might reload, and E3 replaces the whole sample including FPS. A host-side GPU power or temperature query also cannot provide a current game's FPS. The LCD feed is therefore pending an approved test that can tolerate the first configuration reload and verify the resulting display. The GPU telemetry tab uses NVML and remains available without LCD traffic.

### Built-in screen 2 with unavailable FPS

The F1.2 screen 02 renderer calls the widget selector at 0x2B88. The selector uses the FPS flag and value at 0x2D1C and the TGP flag and value at 0x2D40. In emulation with both widgets enabled, FPS 60 reached the FPS formatter. FPS zero skipped that formatter and advanced the rotation to TGP. TGP zero also skipped its formatter. These results apply to the screen 02 path. The test stops at the formatter boundaries and does not measure display timing or the pixels on the physical panel.

The TGP formatter at 0x32E0 extracts the last three decimal digits of its input. Wire value 131 yielded digits `131` and value 1310 yielded `310`. A future feed should round NVML's power reading to whole watts within that display range. For screen 2, zero FPS is a candidate way to omit the widget until a frame-rate source is available. The first physical telemetry test can therefore use the real GPU temperature, graphics clock and power already available in the app. It must still account for the initial E3 settings reload. [Reference field layout and units](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/docs/PROTOCOL.md#4-live-sensor-feed---e3-sensorfeed)

The emulator regression accepts a local copy of the exact signed F1.2 package documented above. It verifies both E3 initialization states, all eight decoded values, the zero-value skips and the TGP numeric conversion. It runs on file data only.

```powershell
uv run --isolated --no-project --with unicorn==2.1.4 python tests/Verify-F12Telemetry.py "C:\path\to\Gv_lcd_fw_update_N50_ICE_F1.2.exe"
```

### Plan: first live telemetry test (E3)

**What the firmware does.**

- The E3 handler at 0x7EF4 is the only code that writes the eight sensor fields, either directly or relative to 0x20000010. The readings seen in GIF mode during the earlier checks therefore did not come from a host feed. They are whatever the overlay draws from fields that have not received E3 since the last panel restart.
- The first-feed flag at 0x20000052 is set only by E3. After every panel restart, including a sleep, the first E3 runs the configuration loader at 0x3770, which reloads mode, overlay flags, carousel, frame count, delay and the GIF selector from the saved block.
- The last save was the F1 header of the app upload, before its finish switched the selector to 01. An E3 now would therefore restore selector 02 with the saved frame count of 9. Bank 2 holds the three-frame payload, so playback would run past its table.
- DF, at 0x7CF4, only packs the active overlay flags and interval into its reply. It is a safe query to compare before and after.

**E3 layout**, decoded at 0x7EF4–0x7F46 and covered by `Verify-F12Telemetry.py`: `E3 CB 55 AC 38`, then

| Bytes | Field |
| --- | --- |
| 5 | Temperature, °C |
| 6–7 | Graphics clock, MHz, big-endian |
| 8 | GPU load, % |
| 9–10 | Fan RPM, big-endian |
| 11–12 | Memory clock, MHz, big-endian |
| 13 | Memory load, % |
| 14–15 | FPS, big-endian |
| 16–17 | Board power, W, big-endian |

The frame is zero-padded to 256 bytes. It is write-only.

**Sequence**, on the verified GPU, address and port, with OpenRGB stopped and the app's mutex held:

0. **No commands.** The owner reads the numbers currently shown over the uploaded animation and compares them with the app's GPU telemetry tab. This records what the overlay draws without a feed.
1. **Preflight queries.** Require D6 `12 01 02`, DE on in mode 06, and D8 selector 01. Record DF. Any other state stops the test before any write.
2. **AA save, then wait 2 s.** This aligns the saved block with the live state (mode 06, selector 01, nine frames, 250 ms, current overlay flags), so the first E3's reload changes nothing visible. Re-query DE, D8 and DF and require them unchanged.
3. **One synthetic E3** with values chosen to be recognisable: 42 °C, 1234 MHz, 56 %, fan 789 RPM, 2345 MHz memory, 67 % memory load, FPS 0 and 123 W. FPS 0 omits that widget, per the emulation. Re-query DE, D8 and DF and require them unchanged. Otherwise stop with no further E3. The owner watches the overlay for 30 seconds and reports which of 42, 1234, 56 and 123 appear.
4. **Live feed for 30 seconds.** Send one E3 per second from the app's existing NVML sample: temperature, graphics clock, load and power rounded to whole watts. Send 0 for fan, memory and FPS, because the app has no RPM or FPS source. The owner compares with the GPU telemetry tab. Then stop sending and re-query DE, D8 and DF.
5. **Afterwards**, note whether the panel keeps the last values. No restore is needed: the screen and selector are unchanged by design.

**Persistent effect to approve.** One AA save of the current live configuration. This is the uploaded numbers animation in GIF mode on bank 1, which is also what the panel would show after a restart once it receives a feed.

**Abort conditions:** any non-zero driver status, a malformed reply, a bus conflict, or any change in DE, D8 or DF after AA or E3.

**Not covered:** FPS (no source), fan RPM (NVML reports percent), stationary-value refresh policy, and a feed across a sleep. A feed in the app should stop when the app closes.

### Telemetry test result, 8 December 2026

The owner approved building and running the test. [Invoke-TelemetryTrial.ps1](../diagnostics/Invoke-TelemetryTrial.ps1) ran from 11:25:47 UTC with the OpenRGB service stopped, the desktop app closed and no sleep since the upload. Live samples came from `nvidia-smi`, filtered to PCI `0x2C0210DE`/`0x418C1458`. Every NVAPI status was zero.

| Stage | DE | D8 | DF |
| --- | --- | --- | --- |
| Before the save | 06 01 02 | 01 01 02 | FF 04 02 |
| After AA and a 2 s wait | 06 01 02 | 01 01 02 | FF 04 02 |
| After the synthetic E3 (first feed since the restart) | 06 01 02 | 01 01 02 | FF 04 02 |
| After 30 live E3 frames | 06 01 02 | 01 01 02 | FF 04 02 |

Aligning the saved block with AA made the first E3's configuration reload invisible, as planned. All eight overlay flags were on (DF FF). The second DF byte, 04, is presumably the rotation interval.

The owner's notes:

- **Before any feed:** the overlay showed GPU usage 90 %, VRAM usage 60 %, GPU clock 1710 MHz, fan speed 1680, TGP 523 W and 55 °C. Those values were not true at the time. `nvidia-smi` reported 38 °C, 360 MHz, 1 % and about 17 W. Without a host feed, the F1.2 overlay therefore shows demonstration values. That explains the "moving" readings seen in the GIF checks: the widget rotates through fixed placeholders. Where the firmware stores them has not been traced.
- **Synthetic frame (42 °C, 1234 MHz, 56 %, fan 789, 2345 MHz memory, 67 % memory, FPS 0, 123 W):** "All values stated appear", including "Fanspeed = 789" and "GPU CLOCK = 1234". The E3 layout decoded at 0x7EF4 is confirmed on hardware.
- **Live feed, 30 frames at about 1.06 s intervals** (37 °C, 300–367 MHz, 0–1 %, 16–17 W): the owner saw 16, 37 and 322, and 0 or 00 for the readings sent as zero. The panel shows the host's real values. Zero memory, fan and load values are drawn as 0 in GIF mode rather than hidden. The FPS zero-skip was emulated for screen 2 only.

**Consequences for the app.**

- A feed must send real values for every widget the owner leaves enabled, or turn those widgets off, because zeros are displayed.
- The first E3 after each panel restart reloads the saved configuration. The app should treat the saved state as authoritative, or save its intended state before starting a feed.
- Whether the panel returns to its placeholders when the feed stops was not observed.

### Widget selection (E1) and the app feed

The E1 handler at 0x7EA4 copies frame bytes 5–12 into the eight widget flags, in this order:

| E1 byte | Address | Widget |
| --- | --- | --- |
| 5 | 0x45 | temperature |
| 6 | 0x46 | clock |
| 7 | 0x47 | load |
| 8 | 0x4A | fan |
| 9 | 0x48 | memory clock |
| 10 | 0x49 | memory load |
| 11 | 0x4B | FPS |
| 12 | 0x4C | power |

Byte 13 is stored as `seconds × 1000` at 0x70. The handler does not set the save flag. DF at 0x7CF4 packs the same flags as bits 0–7 in that widget order, and reports the interval in seconds as `0x70 / 1000`. This matches the vendor's SetDisplay and GetDisplay order. DF readback can therefore confirm an E1 exactly.

[LcdFeed.cs](../src/AorusLcdManager/LcdFeed.cs) prepares the feed in this order:

1. Read D6, DE (on in 02, 06 or 0B), D8 and DF.
2. If the widgets are not `B7`, send E1 to turn off fan and FPS, keeping the current interval (or 4 s if it is outside 1–60), and require DF to confirm.
3. Record the state, send AA, wait 2 s and require the same state.
4. Send the first E3, wait 1 s and require the same state again.
5. Send one E3 per second until the switch is turned off, the app closes or any exchange fails.

Each send takes the app's panel mutex without waiting and skips that second if an upload or screen change holds it. NVML now also supplies memory clock (`NVML_CLOCK_MEM`) and memory utilization. The offline suite checks the E3 bytes against the hardware-verified layout, clamping and missing values, and the E1 bytes. It also covers the order of the preparation and first-reading checks, the refusals before any write, unconfirmed widgets, state changes after the save or first reading, and write failures. **First app feed, 8 December 2026.** At about 11:34 local time the owner authorized it, and the switch was turned on in the published build, with the OpenRGB service stopped and no competing client. Preparation completed. The feed's checks require the E1 selection to be confirmed by DF and the state to be unchanged after both AA and the first E3, so **E1 is confirmed on hardware**: the widgets went from `FF` to `B7`. The tab reported updates every second, including while the Screen tab was showing. Sample values at the time were 37 °C, 300 MHz, 0 % load, 405 MHz memory, 0 % memory load and 15 W. The owner confirmed that the LCD showed the readings without the fan speed and FPS widgets, and that the values matched the app's GPU telemetry tab. Live GPU readings from the desktop app are therefore verified on the card.

**Readings after the feed stops.** The owner then uploaded a JPEG with the switch off and still saw values drawn over it. Stopping E3 does not change the widget flags saved by the feed's AA. The panel keeps drawing the enabled widgets with the last values received, or the placeholders after a restart. With all eight flags clear, the selector at 0x2B88 falls through to 0x2C56: it clears its 0x398-byte widget buffer at 0x20000EDC, stores slot 8 and returns, with no search loop. `LcdFeed.HideReadings` therefore runs the same checks as the feed: D6, DE, D8 and DF, then E1 with every flag clear and the interval kept, confirmed by DF, then AA with the state confirmed after 2 s. Turning the switch off runs it once the feed loop has ended, and a separate button runs it when no feed is active.

On 8 December 2026, **Remove readings from LCD** in build `4fa1341` reported "Readings removed from the LCD and saved". The DF confirmation and the state checks after AA had passed. The owner confirmed that the uploaded JPEG then showed with no readings. Whether the cleared flags survive a sleep has not been observed.

## PC preview colour check

The 320 × 170 crop is composited over black and quantized to little-endian RGB565 before display. Checked packed bytes on primary colours, white and an intermediate colour and verified the same format through crop and GIF preview. The tests establish colour packing for the future encoder. Actual panel colour response and media transfer are still unmeasured.

### Offline media payload export

The app now exports an encoded payload and manifest using the same crop and RGB565 raster as the preview. The static descriptor matches the published 5080 trace. Animation entries record an inclusive end offset and use the legacy 15-bit count and high-bit RLE marker. Tests round-trip a flat and an alternating-colour frame, including their 32,767-pixel window boundary. In the desktop app, a four-frame 40/120/200/40 ms GIF exported as ten 40 ms frames. The resulting archive contained 236,268 payload bytes and reported 923 transfer pages. [5080 trace](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/analysis/sendimage-trace-report.md) · [Reference RLE and container](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/docs/PROTOCOL.md)

The app exports media data to a local file. The manifest's page count includes final padding and does not establish panel capacity. The F1.2 mode 0B renderer reads the same static-image slot used by the published upload path. Uploading a static image to that slot could therefore replace the logo scene in the observed loop. Return to mode 0B alone would not restore the overwritten image. A first static upload needs the owner's consent to that consequence or a verified way to recover the existing slot contents.

## Where a GIF upload lands on F1.2

Host references use F1 destination 0 for GIFs. The signed F1.2 firmware initially uses that value as the upload base. At 0x7BC6 it checks the firmware field at 0x20000029, latched when the dispatcher starts. If that field is 01 and the destination was zero, it changes the base to 0x01000000. Otherwise the base stays zero. This base is relative to a flash chip selection. The built-in screen 2 renderer at 0x90F4 also uses address zero, but selects the storage path for type 1. The F1 GIF branch uses type 2, and the program and read helpers select different chip lines for the two types. A shared numeric base therefore does not prove an overlap. The current GIF slot contents and the physical flash topology remain unverified. [Host GIF target](https://github.com/Maheidem/gigabyte-gpu-lcd/blob/787a1ba21481882a98955389fd314a8864856771/src/gigabyte_lcd/protocol.py) · [SPI selection analysis](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/analysis/ap-spi-4byte-address-and-status.md)

F1 also sets the pending-save byte at 0x2000004F before the first data frame. The main loop reaches the configuration serializer from its check at 0xC694. Thus omitting the explicit AA save command does not make the upload transient. Emulating the F1 branch confirmed the following results. Erase counts describe the firmware's calculation before the physical erase routine runs.

| Payload profile | Sector selection | Physical base | Erase count |
| --- | --- | --- | --- |
| One-page GIF with firmware field 00 | 4 KiB | 0x00000000 | 1 |
| One-page GIF with firmware field 01 | 4 KiB | 0x01000000 | 1 |
| 426-page static image | 4 KiB | 0x01300000 | 27 |
| 426-page static image | 64 KiB | 0x01300000 | 2 |

### Read the GIF routing field before considering an upload

The D8 branch at 0x7C84 writes D8 to reply byte 0 and copies the bytes at 0x20000029–0x2000002B into reply bytes 1–3. The first of these is the exact field tested by F1. Reproduction with synthetic SRAM returned D8 00 15 09, D8 01 15 09 and D8 02 15 09 without changing the source fields or setting the save flag. Bytes 2 and 3 are included in the raw record. [Related F1.4 parser findings](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/gif-firmware-analysis/reports/AP_Parser_Command_Catalog_64KB_Readback_Search_20260601.md)

The proposed live diagnostic sends one zero-padded 256-byte frame beginning D8 CB 55 AC 38 on NVAPI port 1, address 0x61 at 400 kHz, then reads four bytes once after a successful write. The verified device and clear-bus checks apply. This diagnostic requires the owner's approval. A D8 reply with byte 1 equal to 01 would identify the alternate base for the current firmware state. Any other result leaves a GIF upload excluded from the live test. Even with 01, media-storage changes and the implicit settings save need separate approval.

Reproduce the parser checks with the signed package as data, outside the app:

```powershell
uv run --isolated --no-project --with unicorn==2.1.4 tests/Verify-F12UploadRouting.py C:\path\to\Gv_lcd_fw_update_N50_ICE_F1.2.exe
```

### Physical D8 readback and GIF finalization

On 8 December 2026 at 09:20:33.815 UTC, the one approved query returned `D8 01 01 02` on the target. Both NVAPI statuses were zero. Byte 1 confirms that the next matching GIF header would use 0x01000000 on the GIF flash path, provided the field remains 01 at header time. OpenRGB was already stopped. The diagnostic held the app's panel-operation mutex and sent only the D8 exchange.

F2 begin captures the active mode. F2 finish restores that mode and, if it was GIF mode 06, replaces the selector with 3 minus its previous value. Emulation confirmed 01→02 and 02→01 after a finish in GIF mode. A finish from built-in mode 02 preserved selector 01. This explains why one upstream selects GIF mode before sending data. It also means a second upload can target a different bank, even if the first one succeeded. Both bank contents and the settings affected by the implicit save still require an explicitly authorized first upload test. [AorusLcd upload ordering](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/PanelController.cs)

### Proposed first persistent GIF upload

The offline fixture in [Prepare-GifTrial.ps1](../diagnostics/Prepare-GifTrial.ps1) produces a 38-byte animation with two full-panel colours, blue-teal and amber, at 250 ms each. The static checks verify all four 256-byte frames, zero padding, inclusive animation offsets and decoded 320 × 170 frames. The F1 header requests one page and 4 KiB erase preparation.

The signed GCC VGA module's legacy SendImage path uses F2 begin, F1, padded pages and F2 finish. For a 38-byte payload it waits 2 seconds before F2 begin, 500 ms after begin, 400 ms for the erase interval plus 1 second after the header, and 500 ms before finishing. Follow these waits during the first test. AorusLcd selects wire mode 06 before starting GIF upload. F1.2 finish uses that captured mode to select the newly written bank. [Reference host ordering](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/PanelController.cs)

The trial would use the established F1.2 GPU and address once, with OpenRGB paused throughout:

1. Require exact D6 firmware bytes, a DE reply reporting on in verified mode 02 or 0B, and D8 selector 01. A failed preflight ends before selecting a mode.
2. Select GIF mode 06 and verify it while the panel is still outside its upload receive state.
3. Run the four fixed frames once. Stop at the first transfer error. Sending further commands after an incomplete transfer is outside this test because the firmware may still be expecting a data page.
4. If all four writes succeed, verify D8 reports selector 02 and DE reports mode 06. Have the owner check for the alternating colours. Attempt to select the preflight screen once and verify its readback and appearance if the post-upload query confirms transfer completion.

This trial overwrites part of the alternate GIF bank and the header can trigger an implicit save of panel configuration, including the active mode. Restoring the preflight screen does not recover old GIF bytes or undo that save. No firmware updater, factory reset, explicit save or static-slot upload is part of the trial. Approval for the D8 query covered only that query. The upload requires explicit approval of its persistent effects.

Run the offline fixture check with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifTrial.ps1
```

The [trial workflow](../diagnostics/GifTrialSequence.psm1) takes an injected exchange function and contains no driver calls. Its offline suite checks both supported starting screens, the exact pacing and all 13 transfer failures. It also exercises seven invalid readbacks and loss of the visual observer. The workflow stops before sending another command after a transfer failure or ambiguous finalization. It attempts baseline restoration if the transfer and post-upload readbacks succeeded and the visual observation was negative or interrupted.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifTrialSequence.ps1
```

The [trial runner](../diagnostics/Invoke-GifTrial.ps1) compiles the transport and exercises its frame checks without contacting the driver by default. The diagnostic-only transport limits exchanges to the exact four trial frames, the three required queries and the mode selections used by the sequence. A separately authorized run requires the `-RunApproved` switch, an interactive STA PowerShell session and a clear bus. During a live trial the runner holds the app's LCD mutex, checks for competing tools before each exchange and records the driver results. Once the upload and its readbacks succeed, the owner has up to 25 seconds to confirm playback before the runner attempts to restore the starting screen.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifTrialTransport.ps1
```

### First GIF upload trial, 8 December 2026

The owner approved the persistent trial. It ran once from 09:42:46 UTC in an interactive STA Windows PowerShell session. The OpenRGB service was already stopped and no competing client was running. Every driver write and read returned status 0:

| Stage | Reply |
| --- | --- |
| Firmware | D6 12 01 02 |
| Starting mode | DE 02 01 02 |
| Starting bank | D8 01 01 02 |
| Verify GIF mode after select | DE 06 01 02 |
| Begin, header, page, finish | writes only |
| Verify bank | D8 02 02 01 |
| Verify playback mode | DE 06 01 01 |
| Verify restore | DE 02 01 01 |

At the protocol level the sequence behaved as the emulation predicted. All four transfer frames were accepted. Finalization moved the GIF selector from 01 to 02, mode 06 stayed active, and the single restore returned the panel to built-in screen 2. The trailing bytes of the D8 and DE replies changed during the trial (D8 `01 02` to `02 01`, DE byte 3 `02` to `01`). They are recorded here but have not been decoded.

**The owner did not confirm the two-colour animation and answered "No or unsure".** The dialog closed 25 seconds after the playback readback. A protocol-level success therefore does not show that the uploaded payload plays. Possible causes include the payload format, the page or erase layout, playback timing, and the 250 ms colour changes being missed. This trial cannot tell them apart. Asked afterwards, the owner described the panel during the observation window as lit, but showing only a very faint GPU reading and no colour fill. That fits a GIF-mode render of near-black frames with the sensor overlay drawn on top, but it was not measured. The alternate bank now holds the trial payload and the implicit save may have changed stored settings. No retry, second upload or bank switch was sent. The next GIF test should produce longer and visually distinct content and use a longer observation window. It also requires separate approval, because the next finish targets the other bank.

### GIF playback emulation of the trial payload

The F1.2 GIF-mode tick at 0x92C8 picks the bank base from the selector at 0x20000029: 01 plays from 0 and 02 plays from 0x01000000. The frame loader at 0x6538 reads 20 bytes of the frame table from base + 2 for frame 0, or base + 10n − 8 for frame n. Each 10-byte entry holds an inclusive end offset, width, height and a type, where 3 selects the RLE decoder at 0xC3B0. The decoder treats bit 15 as a run marker with a 15-bit count, which matches the trial encoding. Frame n ≥ 1 starts one byte after the previous entry's end, relative to the active base.

**Frame 0 is different.** At boot, 0x658C reads two bytes from absolute flash address 0, the bank-1 table, and stores `2 + 10 × count` at 0x20000487. Nothing else writes that field. Frame 0 of whichever bank is playing starts at that offset. The bank-2 frame 0 is therefore located correctly only when bank 1's frame count equals bank 2's. In bank 1 it is also stale after a new upload until the panel reboots.

Emulating the tick on the exact trial page (payload, zero padding to 256 bytes, then erased flash) with bank 1 holding 2 frames produced 54,400 pixels of `0x0312` and then 54,400 of `0x9200`. With bank-1 counts 1, 3, 5 and 20, frame 0 read from offsets 12, 32, 52 and 202 instead of 22. These decoded to fragments or long runs of padding and erased flash. Bank 1's real frame count is unknown, so the trial could not have shown frame 0 correctly unless that count happened to be 2. The owner's faint GPU reading is consistent with a misplaced frame 0, but this is not proven. Gigabyte's F1.3 release notes mention missing GIFs.

The RLE decoder only proceeds if the upper half of the word at 0x40080180 is 0x0376. It is in the flash-controller block that boot also configures. The emulation supplies that value, and the physical value is unread. If the gate failed, no GIF frames, including their overlay, would be drawn.

With selector 02 an F1 GIF header routes to address 0 (emulated with the existing routing harness), and finish would flip the selector to 01. A second upload would therefore overwrite bank 1. The frame-0 offset would match only after a power cycle recomputes it from the new bank-1 table. That approach needs fresh approval and a cold boot before observation.

```powershell
uv run --isolated --no-project --with unicorn==2.1.4 python tests/Verify-F12GifPlayback.py "C:\path\to\Gv_lcd_fw_update_N50_ICE_F1.2.exe"
```

### Vendor GIF upload compared with the trial

Decompiled the GIF path of the signed GCC 26.11.19.01 VGA module (ucVga.dll, SHA-256 as above) with ILSpy 11.2. Nothing was executed. Only findings are recorded.

- **Container.** The vendor encoder writes the same layout the trial used: a 2-byte frame count, then a 10-byte entry per frame with the inclusive end offset, width, height and compression format, followed by the compressed frames. Frames are 320 × 170 little-endian RGB565. The first entry's end counts from 2 + 10 × frame count.
- **Transfer.** SendImage uses GIF destination 0, which leaves the bank choice to the firmware selector. It requests one page per 256 bytes plus one, sends the first frame's delay only, and uses 4 KiB erase preparation below 20,480 bytes. It uses the same waits as the trial. It sends nothing after F2 finish. No reset, bank selection or frame-count handling follows.
- **Surrounding flow.** The user selects GIF mode before uploading. The crop dialog stops the AorusLcdService Windows service during the transfer and restarts it afterwards. **Apply** then sends an explicit save (0xAA).

The vendor app therefore has no workaround for the F1.2 frame-0 offset. Each alternate-bank upload on F1.2 would depend on bank 1's frame count in the same way, which fits the F1.3 release note about missing GIFs. The trial's only material differences from the vendor flow are the absent explicit save and Apply step. The trial's payload format agrees with it.

### What the panel saves during a GIF upload

Emulating the F1 header handler showed that it writes the new frame count and delay straight into the active fields at 0x20000074 and 0x20000028. It also sets the save flag at 0x2000004F. Two other paths set that flag: the explicit AA save, and a handler for a frame whose bytes 1–7 are `CB 55 AC 38 AB CD EF`. None of the reviewed hosts sends that frame. F2 finish flips the selector without setting the save flag. The boot-time configuration loader at 0x3770 restores mode, frame count, delay and the selector bytes 0x20000029–0x2000002B from the saved block.

For trial 1 this means the save happened while the selector was still 01 and the mode was 06. The selector moved to 02 only afterwards, and the restore to screen 2 was not saved. **On the next cold boot the panel is expected to start in GIF mode with selector 01, playing bank 1's old content with a frame count of 2.** This is a prediction from emulation and has not been observed. Gigabyte's Apply button sends AA after uploads, which would also save the flipped selector.

The frame counter wraps to 1, not 0. *Corrected after the post-sleep observation:* E5 and F2 finish also set it to 1, so frame 0 is not drawn after either (see below). With a stale offset, the emulated tick stayed on a misplaced frame 0 for every tick tested.

### Plan: bank-1 GIF trial with an explicit save and a cold boot

**Condition.** No cold boot since trial 1, so the live selector is still 02. The preflight enforces this. If a shutdown has happened, the selector will read 01, the trial stops before any write, and the plan needs revising.

**Payload.** 56 bytes in one page: three full-panel frames in pure red, green and blue (`F800`, `07E0`, `001F`) with RLE runs of 32,767 + 21,633 pixels and type 3. The F1 header targets address 0 with storage type 2, one page, three frames, delay 250, 4 KiB preparation and the template disabled. Emulated header routing with selector 02 gives address 0, which is bank 1.

**Emulated expectation.** With the boot offset computed from the new bank 1, frames play red, then green and blue in a loop. Before a reboot the stale offset comes from bank 1's old count, so frame 0 is expected to be wrong or stuck.

**Sequence**, with OpenRGB stopped, one exact NVAPI match and the app's mutex held:

1. Preflight: D6 `12 01 02`, DE reporting on in mode 02 or 0B, D8 selector **02**. Any mismatch ends the run before a write.
2. E5 06, then confirm DE 06.
3. F2 01, F1 header, one page, F2 02, with the vendor waits already used in trial 1. Stop at the first transfer error.
4. Confirm D8 selector **01** and DE 06.
5. **AA save**, which is new to the trial. It persists mode 06, selector 01, three frames and delay 250. Without it the boot loader would restore selector 02 from the header-time save, and bank 2 would play with the offset taken from bank 1.
6. Owner observes for up to 25 seconds. The expected result is a wrong or stuck first frame. Then select screen 2 once without saving, so the PC is usable until shutdown.
7. Owner shuts the PC down fully, leaves it off for 15 seconds and powers on. A restart might not remove power from the card. During boot the owner watches for red, then green and blue alternating.
8. After login, with OpenRGB stopped, send only the D6, DE and D8 queries and record DE 06 and D8 01.

**Persistent effects to approve.** Bank 1's current content is overwritten. Saved settings become GIF mode, selector 01, 3 frames and 250 delay, so **the panel will boot into this test animation until a screen is chosen and saved again**. A later return to screen 2 needs E5 02 followed by AA, which is a separate approved step. Bank 2 keeps the trial-1 payload. The transport allowlist must gain the new frames and AA, and nothing else.

**Offline build.** [Prepare-GifBank1Trial.ps1](../diagnostics/Prepare-GifBank1Trial.ps1) builds the frames. [GifBank1TrialSequence.psm1](../diagnostics/GifBank1TrialSequence.psm1) runs the sequence through an injected exchange, so it has no driver calls. It waits 2 seconds after AA before the next query, so a later screen change cannot race the asynchronous save. [Invoke-GifBank1Trial.ps1](../diagnostics/Invoke-GifBank1Trial.ps1) dry-runs both the trial and the post-boot check by default. The live trial needs `-RunApproved`, and the three post-boot queries need `-PostBootCheck`. It also refuses to run while AORUS LCD Manager is open. [GifBank1TrialTransport.cs](../diagnostics/GifBank1TrialTransport.cs) accepts only these frames: the three queries, E5 02/06/0B, a zero-padded AA, and the four transfer frames by SHA-256. Trial 1's header and page are refused. The trial-1 scripts are unchanged.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifBank1Trial.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifBank1TrialSequence.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifBank1TrialTransport.ps1
```

The sequence suite checks the exact order and waits. It covers every write failure and every invalid readback, and the selector-01 guard stopping before any write. It also covers restoration after a negative or interrupted observation, and a post-boot check limited to D6, DE and D8. The emulation regression now also plays the bank-1 payload after a simulated cold boot and checks red, green, blue, green, blue.

**First run, 8 December 2026, stopped by the guard.** The owner approved the trial. At 10:50:43 UTC the preflight returned D6 `12 01 02`, DE `0B 01 02` and D8 `01 01 01`. The selector guard stopped the run before any write, so the panel was not changed. Windows had not restarted since 6 December. The System log shows the PC sleeping (S3) from 10:30:10 to 10:39:16, which removes power from the card. The panel therefore restarted from its saved configuration. Selector 01 and D8 byte 2 = 01 match the predicted header-time save. **The prediction that it would start in GIF mode 06 was wrong:** it restored the original loop 0B. Saving the GIF header evidently does not store the active mode in the field the boot loader reads, or stores a different one. Sleep is therefore enough to reset the panel. The bank-1 plan has to be revised because the next upload would now go to bank 2.

### Proposed GIF mode check of bank 1

This check writes nothing to panel storage. After the S3 restart, the boot-time frame-0 offset was derived from bank 1 and the selector reads 01. Selecting GIF mode should therefore play bank 1's existing content with correct offsets, using the saved frame count of 2 from the trial-1 header. The check tests on hardware whether the RLE path, including its hardware-ID gate, draws at all. It also shows what bank 1 holds before any overwrite.

[Invoke-GifModeCheck.ps1](../diagnostics/Invoke-GifModeCheck.ps1) requires D6 `12 01 02`, DE on in 02 or 0B, and D8 selector 01. It then sends E5 06 and confirms DE 06. The owner picks moving picture, still picture or blank/white/garbled within 25 seconds. It then sends one E5 back to the starting screen, confirms DE, and confirms the selector is unchanged. Any failure after selecting GIF mode still attempts that single restore. No save is sent, and the firmware sets its save flag only for F1, AA and the `AB CD EF` frame. [GifModeCheckTransport.cs](../diagnostics/GifModeCheckTransport.cs) accepts only D6, DE and D8 as reads and E5 02/06/0B as writes.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifModeCheck.ps1
```

**Result, 8 December 2026.** The owner approved and ran the check at 10:56:17 UTC. Every NVAPI status was zero:

| Stage | Reply |
| --- | --- |
| Firmware | D6 12 01 02 |
| Starting mode | DE 0B 01 02 |
| Starting bank | D8 01 01 01 |
| Verify GIF mode after E5 06 | DE 06 01 01 |
| Verify restore after E5 0B, about 8 s later | DE 0B 01 01 |
| Verify bank | D8 01 01 01 |

The owner reported **a still picture** in GIF mode. The panel returned to the original loop and the selector was unchanged. DE byte 3 changed from 02 to 01 on entering GIF mode and stayed 01 after the restore. Its meaning is still unknown.

A still picture fits the emulated playback with the saved frame count of 2. Frame 0 shows once, the counter then wraps to frame 1 and stays there. The observation does not show what was drawn or that the RLE decoder ran, because a frozen previous image would also look still. The owner added that GPU readings on the LCD kept changing during the check. The GIF-mode tick therefore kept running and redrawing its sensor widgets: 0x92C8 calls the widget selector at 0x2B88 before drawing each frame. No host sent E3 data during the check, so where those values came from is not established. Whether the background was newly decoded is still open. The red, green and blue payload of the bank-1 trial would answer that unambiguously. One consequence holds either way: on F1.2, a two-frame animation can be expected to show its first frame once and then hold the second. The trial-1 payload could not have alternated even with correct offsets.

### Two-bank GIF trial

**Why the panel restarted on the original loop.** The boot code at 0xC546 calls the configuration loader whenever the saved block is valid. The save routine at 0xB680 writes the live mode 0x2000001F into the block's first word. Codex's E3 emulation showed a panel at 0B switching to its saved mode on the first E3 frame. The DE 0B readings after power-up and after the sleep fit a panel that shows the original loop until a host sends sensor data. No host did, so the restart does not show what mode was saved. An E5 selection is still needed to view GIF mode after a restart.

**Design.** With selector 01, the same three-frame red, green and blue payload is uploaded twice in one run. The first header routes to bank 2 and its finish selects 02. The second header routes to bank 1 and its finish selects 01. After the next panel restart the frame-0 offset is `2 + 10 × 3 = 32` for both banks, so the saved selector no longer matters, and no AA save is sent. Both banks' previous content is overwritten. Before the restart the offset still comes from bank 1's old table, so the observation at that point may show a wrong or frozen first frame. The run ends with an unsaved E5 back to the starting screen. After a sleep and wake, `Invoke-GifModeCheck.ps1 -RunApproved -AnyBank` views the result.

[Invoke-GifTwoBankTrial.ps1](../diagnostics/Invoke-GifTwoBankTrial.ps1) dry-runs by default. Its transport, [GifTwoBankTrialTransport.cs](../diagnostics/GifTwoBankTrialTransport.cs), accepts only the queries, E5 02/06/0B and the four transfer frames by hash. It refuses AA and trial-1 frames. The interactive dialog, bus check and mutex are shared in [LcdTrialHost.psm1](../diagnostics/LcdTrialHost.psm1).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-GifTwoBankTrial.ps1
```

**Run, 8 December 2026.** The owner authorized running the hardware steps from the session. The run started at 11:00:52 UTC with the OpenRGB service stopped, no competing client, and no sleep since the GIF mode check. Every NVAPI status was zero:

| Stage | Reply |
| --- | --- |
| Firmware | D6 12 01 02 |
| Starting mode, starting bank | DE 0B 01 02, D8 01 01 01 |
| GIF mode after E5 06 | DE 06 01 01 |
| After the bank-2 upload | D8 02 02 01, DE 06 01 01 |
| After the bank-1 upload | D8 01 01 02, DE 06 01 02 |
| Restore after E5 0B, 15 s later | DE 0B 01 02 |

Both banks now hold the three-frame payload and the selector is 01. The finish behaviour matched the emulation twice: 01→02 and 02→01. The owner answered **"Moving picture"** for the panel before the restart. The frame-0 offset still came from bank 1's previous table at that point. The owner then described it: **flashing colours that looked blue and green, with GPU readouts drawn over them**. After the restore, a noisy square slid back and forth, and then the original Chibi animation returned.

**This is the first physical evidence that F1.2 decodes an uploaded RLE GIF on this card.** The hardware-ID gate at 0xC3B0 passes on this chip. Full-panel green and blue are drawn at the payload's colours, with the sensor overlay composited on top. Green and blue alternating is the frames 1 → 2 → 1 loop that the emulation predicts after the counter wraps. Those frames are addressed from their table entries, so they are unaffected by the stale frame-0 offset. Red was not reported. That fits a misplaced frame 0 that was shown briefly or not at all, but the owner did not report frame 0 specifically. The noisy sliding square came after the E5 0B restore. It is most likely the opening of the original loop, but that is unverified.

**After sleep, 8 December 2026.** The PC slept from 11:03:07 to 11:03:09 UTC. At 11:04:29 `Invoke-GifModeCheck.ps1 -RunApproved -AnyBank` returned D6 `12 01 02`, DE `0B 01 02` and **D8 `02 01 01`**. E5 06 was confirmed as DE `06 01 01`. After 25 seconds E5 0B was confirmed as DE `0B 01 01`, and the selector was still 02. All statuses were zero. The restart restored selector 02, which was the live value when the bank-1 header's save ran, before its finish flipped it to 01. This confirms that F1 saves at header time and that finish changes are lost on restart without AA. Bank 2 holds the same three-frame payload and the boot offset is now 32, so bank 2's frame 0 is addressed correctly. The dialog timed out without an answer. The owner then reported **green and blue flashing with GPU values as text over them, and no red**. A noisy square sliding side to side followed after the restore, as in the previous run. It is most likely the opening of the original loop.

**Why red never appears.** The E5 handler stores 1 in the frame counter at 0x20000021 (0x7F64). So do F2 finish (0x8936) and the playback wrap (0x9322). Frame 0 is therefore never drawn after a screen selection or an upload. The only other writer, at 0x18A0, sits in a timer-driven path that dispatches on the active mode. It appears to belong to the rotating-screen feature and has not been emulated. The earlier emulation started with a zeroed counter and wrongly predicted red first. The regression test now asserts that frame 0 decodes when reached and that the loop after E5 is frames 1 → 2 → 1.

**Consequences for the app.** On F1.2:

- **Encode a placeholder frame 0 and put the visible animation in frames 1 to n−1.** A user GIF of k frames becomes k + 1 entries.
- **A one-frame user image needs two entries.** A still image would otherwise be frame 0 only and never be shown.
- **Frame 0's stale boot offset only matters where frame 0 is drawn.** Keeping every upload's frame count fixed, or uploading each animation to both banks as in this trial, still avoids it in the rotation path.
- **Uploads need no AA.** The F1 header saves the configuration, with the selector as it was at header time.
- **The delay byte is in milliseconds.** A later app upload showed 2 × 250 held for about 0.5 s; see below.

### Desktop app upload

[GifUpload.cs](../src/AorusLcdManager/GifUpload.cs) implements the verified sequence:

1. Read D6, DE (on in 02, 0B or 06) and the D8 selector.
2. Send E5 06 if needed and confirm DE 06.
3. Wait 2 s, send F2 01, wait 0.5 s and send the F1 header. The header targets address 0 with type 2, `length / 256 + 1` pages, the frame count, the delay and the erase mode.
4. Wait out the vendor erase time: 400 ms per 4 KiB below 20,480 bytes, otherwise 2 s per 64 KiB, then 1 s.
5. Send the pages, wait 0.5 s, then send F2 02.
6. Require D8 to report the other bank and DE 06.

All pages go through one NVAPI session ([ModeQuerySession.cs](../src/AorusLcdManager/ModeQuerySession.cs)) under the app's panel mutex. Bus conflicts are checked before every command and every 32 pages. Failures after the header are reported as possibly leaving the panel expecting data. `LcdMediaEncoder.PrepareUpload` always writes RLE entries and adds a leading copy of the first visible frame. It caps visible frames at 255 and the payload at 3 MiB. The Screen tab reads and selects mode 06 as "Uploaded animation".

The offline suite checks the following:

- For green and blue at 250 ms, the encoder reproduces the byte layout that played on the card, apart from the placeholder colour.
- The F1 header equals the trial header.
- The pages, padding, waits and order match the verified sequence.
- Firmware, screen, power, selector and bus refusals happen before any write.
- Each transfer stage stops at its first failure.
- A wrong bank or mode readback ends the upload.

**First app upload, 8 December 2026.** The owner asked for a test run, and the app was driven through its own UI. The OpenRGB service was stopped, no competing client was running, and there had been no sleep since the post-sleep check. **Read panel** reported F1.2 and the original loop. The test GIF `artifacts/test-media/numbers-1-4.gif` was loaded: four 320 × 170 frames, red "1", yellow "2", cyan "3" and magenta "4", at 500 ms each. The confirmation reported 8 frames at 250 ms, because each source frame is stored twice, and 16,904 bytes in 67 pages. After confirmation the app reported **"Uploaded 67 pages · playing from GIF bank 1"**. The selector had been 02 since the sleep, so the inactive bank 1 received the upload and the bank switch to 01 was confirmed by readback. The Screen tab then showed "Uploaded animation", confirmed by readback. The table holds nine entries, the placeholder plus eight. Entries 1–8 use their own table offsets, so the boot-time frame-0 offset from bank 1's previous three-frame table does not affect them.

The owner then observed **1 → 2 → 3 → 4 cycling, each number for about 0.5 seconds**. That completes the end-to-end check: crop, encode, placeholder frame, transfer, bank switch and playback. Each number is two table entries at delay byte 250, so **the F1.2 delay unit is approximately one millisecond**. This comes from one visual estimate. The app's millisecond timing and the source GIF's 500 ms holds were preserved.

**Open risks.** The decoder's hardware-ID gate is unverified. The delay unit is unmeasured. A misplaced frame 0 before the reboot may display flashing or white content.

One host-side approach follows from the firmware logic without changing firmware. Give every upload the same frame count, repeating frames where needed. After one upload to bank 1 and a cold boot, the boot-time offset would then suit both banks. This is untested and needs approved hardware steps.

### Upload-time estimate

The app's upload check estimates how long an upload will take:

`FixedWaitMilliseconds 3500 + GifUpload.EraseWait(bytes) + pages × PageMilliseconds`

The fixed part is the 2 s, 0.5 s and 0.5 s waits around the transfer plus 0.5 s for the queries and selection. `GifUpload.EraseWait` is the vendor erase time in step 4 above. `PageMilliseconds` is 7 ms per page, calibrated on the card as described below. The app also reports the actual elapsed time and byte count in the status line after each upload.

Measured page time, 8 December 2026: the Library's Plasma animation, 266,724 bytes in 1,042 pages, uploaded in 21.8 s end to end through the app. The erase wait was 11.0 s and the fixed waits 3.5 s, leaving about 7 ms per 256-byte page. The stopwatch also includes the panel queries and task scheduling, so the figure is slightly conservative. The owner confirmed that the animation played.

## OpenRGB coordination on Windows

OpenRGB revision 86938c5 registers the MASTER ICE GPU's RGB detector at address 0x75 on its Blackwell path and has a legacy registration at 0x71. Both use the same exact PCI identity. The Windows NVIDIA I²C path sets port 1, which is also the port used for the legacy LCD at 0x61. The upstream NVAPI implementation calls the driver directly. The named global SMBus mutex in OpenRGB is in the PawnIO implementation. The inspected NVAPI implementation and SDK packet definitions expose no cooperating lock for the LCD's multi-frame transactions. [Blackwell detector](https://github.com/CalcProgrammer1/OpenRGB/blob/86938c51c4fded54c4dcb713f0a607dde1411364/Controllers/GigabyteRGBFusion2BlackwellGPUController/GigabyteRGBFusion2BlackwellGPUControllerDetect.cpp) · [NVAPI implementation](https://github.com/CalcProgrammer1/OpenRGB/blob/86938c51c4fded54c4dcb713f0a607dde1411364/i2c_smbus/Windows/i2c_smbus_nvapi.cpp) · [PawnIO implementation](https://github.com/CalcProgrammer1/OpenRGB/blob/86938c51c4fded54c4dcb713f0a607dde1411364/i2c_smbus/Windows/i2c_smbus_pawnio.cpp) · [SDK packet definitions](https://github.com/CalcProgrammer1/OpenRGB/blob/86938c51c4fded54c4dcb713f0a607dde1411364/NetworkProtocol.h)

The installed desktop and service configuration files both enable the exact MASTER ICE detector. A local log records the matching NVIDIA GPU bus and the RGB controller's registration. The per-device setting can exclude the named detector, but doing so also gives up OpenRGB control of GPU lighting. The application leaves those settings intact. Simultaneous GPU RGB and LCD I²C traffic remains untested. [Detector settings lookup](https://github.com/CalcProgrammer1/OpenRGB/blob/86938c51c4fded54c4dcb713f0a607dde1411364/DetectionManager.cpp)

The Screen tab now shows a separate **Check bus access** action. It checks Windows service status and processes only. In the desktop smoke test the check found no competing client with OpenRGB stopped and the LCD status remained Awaiting panel read. The write path still checks before each actual exchange.
