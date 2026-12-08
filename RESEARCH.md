# Upstream findings

## rgbctrl

Reviewed [revision fed9c11](https://github.com/ryanries/rgbctrl/tree/fed9c115067459a63f8671af95c5eb76b45af76a). Its README explicitly says no licence has been chosen. Treat it as published technical evidence and implement independently. The native Zig Windows host loads device plugins. The GPU path uses NVIDIA driver I²C; the separate PawnIO motherboard/memory paths are unnecessary for LCD discovery.

The exact board allowlist in [lcd.zig](https://github.com/ryanries/rgbctrl/blob/fed9c115067459a63f8671af95c5eb76b45af76a/plugins/gigabyte_gpu/lcd.zig) covers NVIDIA 10DE:2C02 with Gigabyte subsystem 1458:418C. Upstream describes two panel families sharing that identity. Both use padded 256-byte command frames. The legacy device uses 7-bit address 0x61 at 400 kHz and a magic header. LcdEx uses 0x76 at 100 kHz and a different header. The firmware parsers expect different reply signatures. F1.4 is an upstream legacy example, not a reading from this unit.

The [device notes](https://github.com/ryanries/rgbctrl/blob/fed9c115067459a63f8671af95c5eb76b45af76a/docs/devices.md) describe built-in screens, overlay selection, telemetry pacing and optional colours. They also document write-based detection and possible conflicts with OpenRGB. This implementation supplies evidence for display modes and sensor overlays on the target family. It does not establish a custom-image or animation upload protocol for LcdEx.

## AorusLcd

Reviewed [revision 3818b12](https://github.com/CodeTorchAI/AorusLcd/tree/3818b1223ecee47669b699f0146c5704976e6479). The project uses C#, an Avalonia GUI, a separate core with transport and encoders, and a service for sensor feeds. Its [MIT licence](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/LICENSE) requires preserving its notice in copies or substantial portions. No source was imported. Third-party dependencies would need individual review before redistribution.

The authors report testing on one RTX 5090 MASTER. The [locator](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/Nvapi/NvApiPanelLocator.cs) iterates physical GPUs and probes 0x61 on NVIDIA port 1 by default. Its successful probe is a command/response exchange. Even though 0x418C appears in LcdSupport's SSID list, the locator itself does not establish a 5080 panel variant. The separate Blackwell RGB endpoint at 0x75 is irrelevant to LCD identity. Upstream reports reads there can wedge the bus.

The [protocol and encoding notes](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/docs/PROTOCOL.md) describe 320×170 RGB565 static backgrounds, framed and paced chunk transfers, and a distinct animated payload with compressed frames. Mode-switch timing differs for live GIF and stored static content. These are implementation candidates for a verified legacy profile. Neither the dimensions nor the transfer sequence have been validated for this machine. ProtocolFrames, GifPayload and the encoder tests give offline comparison points. NVML and SensorFeedLoop separate metric acquisition from panel refresh. Recovery and persistent save routines are outside the planned detector.

## Local evidence

The project directory and mapped vault were accessible. The alternate UNC vault path did not resolve in this session. A Markdown search found no relevant project notes under the mapped vault. Windows display inventory returned an NVIDIA RTX 5080 with PCI device 2C02 and subsystem 418C1458, an AMD integrated adapter and a Microsoft remote display adapter. Only the NVIDIA board matches the target. Driver version 32.0.16.1088 is Windows display-driver metadata. LCD firmware and controller remain unknown. No upstream binary was run.

## Passive identification follow-up, 7 December 2026

Checked the standard Gigabyte Program Files, ProgramData and per-user AppData directories. All five were absent. A filename check of the top-level Downloads folder and an event-provider name check yielded no relevant leads. No installed panel firmware record was identified. Gigabyte's [support page for GV-N5080AORUSM-ICE-16GD](https://www.gigabyte.com/Graphics-Card/GV-N5080AORUSM-ICE-16GD/support) lists downloadable firmware. Its release listings cannot establish which firmware this physical card currently runs.

Proposed initial hardware test, pending explicit approval: match exactly one physical GPU with the recorded PCI and subsystem IDs, check for competing GPU bus clients and defer if active. On that GPU alone, use the upstream LcdEx firmware query on port 1 at 100 kHz, 7-bit address 0x76. Write a single 256-byte frame beginning 10 01 with the remainder zero, then request four bytes once. Accept only 10 01 major minor with nonzero major as the documented LcdEx signature. Stop on success, failure or ambiguity. No retry or legacy fallback is included. Silence leaves both variant and firmware unresolved. No bus transaction was issued during this investigation.

The user approved the single LcdEx firmware query and temporary OpenRGB pause. Preflight found a desktop OpenRGB process and an automatic Windows service named OpenRGB in session 0. Windows denied this session a service handle with start, stop and status rights (error 5). Both processes were left running. The query has not been attempted; the approval remains unused.

The approved query was attempted once after the user stopped the OpenRGB service. The desktop client was closed and the NVAPI PCI check matched exactly one target GPU. The 256-byte LcdEx firmware request at port 1, 0x76 and 100 kHz returned NVAPI status -1 on the write. The read was skipped. This generic failure supplies no firmware bytes and does not distinguish the two controller families. There was no retry or fallback transaction. The desktop OpenRGB process was relaunched in its original session. Service restoration requires the elevated shell used to stop it.

### Follow-up evidence

Gigabyte lists F1.2 through F1.5 for this SKU on its [firmware page](https://www.aorus.com/us/graphics-cards/gv-n5080aorusm-ice-16gd/support/firmware). An independent [5080 MASTER ICE case study](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/main/CASE_STUDY.md) documents an F1.4 baseline on matching PCI IDs. Neither source identifies the installed firmware on this board. The prior generic NVAPI error leaves the transport and controller unresolved. Before proposing a legacy query, validate its frame and response parser against a known capture for this family and exercise the harness offline, including failed writes and malformed replies. Any live legacy query requires fresh approval.

### Legacy firmware exchange, offline validation

The matching 5080 MASTER ICE study identifies the request prefix in its [host command map](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/experiments/sendimage-tracing/Current_Diagnosis_20260527.md). Its [F1.4 firmware analysis](https://github.com/EKYavsil/aorus-lcd-panel-reverse-engineering/blob/ae5fcd7280fdb4c9b814317990d0ad10f50d9d9b/docs/gif-firmware-analysis/reports/AP_Parser_Command_Catalog_64KB_Readback_Search_20260601.md) identifies the first four response bytes. Both are static evidence. The [published physical readout](https://github.com/Maheidem/gigabyte-gpu-lcd/blob/787a1ba21481882a98955389fd314a8864856771/docs/hardware-notes.md) matches those bytes on a **5090** MASTER ICE, subsystem 4199. No live 5080 firmware exchange with both request and response was found in the reviewed material.

The offline fixture constructs the 256-byte zero-padded D6 request and recognises only the evidenced four-byte signature D6 14 01 02 after successful write and read statuses. Unknown version bytes and changed trailing bytes remain unclassified. Run the regression checks with Windows PowerShell from the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Test-LegacyFirmware.ps1
```

Verified request length, header, padding and ten parser cases. OpenRGB service was running. No GPU access was performed. Candidate live test subject to fresh approval: pause OpenRGB, require one exact NVAPI PCI match, send this single request on GPU port 1 to 7-bit 0x61 at 400 kHz and read four bytes once only after write success. Preserve raw statuses and bytes. Stop after that exchange. No fallback, retry, display change or persistent write.

Legacy query approval received. Preflight reconfirmed one target board and passed the offline frame and parser checks. Only the OpenRGB service process was present. Windows returned access denied (5) when requesting stop/start rights. The service remained running and no legacy I²C transaction was attempted.

### Target board legacy identification result, 7 December 2026

With the OpenRGB service stopped and no matching bus client process present, NVAPI found one GPU with PCI 10DE:2C02 and subsystem 1458:418C. The approved D6 request on port 1 at 0x61 and 400 kHz returned write status 0. The single four-byte read returned status 0 and **D6 12 01 02**. No retry or other panel command was issued.

This is a physical observation on this board. It identifies a responding legacy GvLcd protocol endpoint. The deliberately F1.4-only fixture returned UnrecognizedReply. Applying the [AorusLcd firmware version decoder](https://github.com/CodeTorchAI/AorusLcd/blob/3818b1223ecee47669b699f0146c5704976e6479/src/AorusLcd.Core/PanelController.cs) to byte 0x12 yields **F1.2**. This identifies the protocol family and reported version; the controller silicon part number is still unknown. OpenRGB service restoration requires the administrator shell. Display control, content uploads and coexistence during LCD traffic remain untested.
Verified that the OpenRGB service was running again. Added the recorded F1.2 reply to the offline parser alongside F1.4 and passed all eleven reply cases plus the request-frame check.

## Mode, media and telemetry follow-up

The [F1.2 investigation](docs/Legacy-LCD.md) records the verified signed package hashes, static evidence for mode and power fields, the limits of restoring screen state, upstream media behaviour, and local WPF and GPU telemetry measurements. The Windows inventory and both offline protocol suites remain independently runnable. No LCD traffic was issued during this follow-up.

## Mode-query preflight, 8 December 2026

The user approved one legacy DE mode query and a temporary OpenRGB pause. Windows inventory matched the target GPU and the offline mode tests passed. The project session lacks service stop/start rights. A Windows administrator consent prompt for a service-only helper closed with cancellation before the helper started. The OpenRGB service and desktop client stayed running. No LCD write or read was attempted; the query approval is unused.

The approved DE query ran once after Windows administrator consent. The service and desktop OpenRGB client stopped, NVAPI matched exactly one target GPU, and both the write and read returned status 0. Raw reply: DE 0B 01 00. The mode decoder returned UnknownMode. Byte 2 is the documented on value. The screen corresponding to 0B and a safe way to restore it are unverified. No screen selection, retry or fallback was sent. The service was verified running and the desktop client was relaunched with its original minimized startup argument.
