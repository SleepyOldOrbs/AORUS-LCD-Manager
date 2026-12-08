# UI Redesign and GIF Library Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a GIF library (a built-in starter set of seven generated animations plus one user folder), with an upload-size check when media opens, and restyle the WPF app to FigCraft mockups the owner approves.

**Architecture:**

- **Starter set.** Python and Pillow scripts in `tools/starter-gifs/` generate deterministic GIFs. These are committed under `src/AorusLcdManager/Library/Starter/` and embedded as manifest resources.
- **Library logic.** `LibraryCatalog` and `AppSettings` are non-UI code tested offline. `UploadCheck` turns `LcdMediaEncoder.PrepareUpload` results into a fits/too-large verdict with a time estimate.
- **Interface.** A `LibraryView` user control and a restyle follow the FigCraft mockups, which need the owner's approval before they are built. The panel protocol code (`GifUpload`, `LcdFeed`, `ModeControl`, `WindowsPanel`) does not change.

**Tech Stack:** C#/.NET 10 WPF (`net10.0-windows`), Python 3 + Pillow via `uv`, FigCraft 0.20.0 CLI.

**Spec:** `docs/superpowers/specs/2026-12-08-ui-redesign-and-gif-library-design.md`

## Global Constraints

- **Panel media.** 320 × 170 pixels, RGB565. At most 255 visible frames, plus the placeholder frame 0 that `PrepareUpload` adds. At most 3 MiB encoded (`GifUpload.MaxPayloadBytes = 0x300000`).
- **Starter animations.**
  - Each is **at most 512 KiB (524,288 bytes)** encoded by `LcdMediaEncoder.PrepareUpload(media, 1, .5, .5)`.
  - Each is exactly 320 × 170, loops seamlessly, and is MIT-licensed project output.
  - The names are fixed: `plasma`, `aurora`, `starfield`, `synthwave-grid`, `rain`, `embers`, `stickman`.
- **Library sources.** The user folder accepts `.png .jpg .jpeg .bmp .gif`, case-insensitive. It is one folder, scanned non-recursively, and the path is stored in `%LOCALAPPDATA%\AorusLcdManager\settings.json`.
- **Preview limits are unchanged.** These are the 64 MiB file, 32 MP still, 256 frames and 96 MiB canvas checks in `PreviewMedia`/`ImageRaster`. Files that fail them, or fail to decode, appear greyed out with the reason as a tooltip.
- **The library never uploads.** Choosing an item only loads it into the Image view. The existing **Upload to LCD…** confirmation text stays word for word.
- **Do not edit the panel protocol files.** `GifUpload.cs`, `LcdFeed.cs`, `ModeControl.cs`, `WindowsPanel.cs` and `ModeQuery*.cs` stay as they are, beyond the additions named in a task.
- **Keep accessibility.** Existing `AutomationProperties` and keyboard access must keep working, and new controls get names.
- **Keep the close guard.** App close stays blocked while an upload, a feed preparation or a screen operation runs.
- **Builds are clean.** `dotnet build src/AorusLcdManager -c Release` shows 0 warnings, and all existing suites keep passing:
  - `tests/*.ps1` (each run with `powershell -NoProfile -ExecutionPolicy Bypass -File`)
  - `dotnet run --project tests/ModeControl`
  - `dotnet run --project tests/ImagePreview`

## Review Focus

These are the cases most likely to bite the owner. The owning task holds each test.

1. **The remembered folder no longer exists,** for example a NAS drive that is offline. The library shows "Folder not found" with **Add folder…** and does not throw (Task 2).
2. **A file with the right extension is not valid,** such as a truncated GIF or a text file renamed `.gif`. The item appears greyed out with the decode reason, and the scan continues (Task 2).
3. **The crop changes while an upload check is still running.** Only the newest check's result is shown, and a stale one never enables or disables **Upload to LCD…** (Task 3).
4. **A GIF has 256 frames,** which opens in the preview but is over the upload limit. The check reports "too large to upload", and the button is disabled with the reason (Task 3).
5. **A library item is clicked while an upload is running.** Nothing loads, and the upload continues (Task 5).

---

### Task 1: Starter animation generator and embedded starter set

**Files:**
- Create: `tools/starter-gifs/generate.py`
- Create (generated): `src/AorusLcdManager/Library/Starter/{plasma,aurora,starfield,synthwave-grid,rain,embers,stickman}.gif`
- Modify: `src/AorusLcdManager/AorusLcdManager.csproj`. Add `<EmbeddedResource Include="Library/Starter/*.gif" LogicalName="Starter/%(Filename)%(Extension)" />`.
- Modify: `tests/ImagePreview/ImagePreview.Tests.csproj`. Add the same `EmbeddedResource` item, with the path `../../src/AorusLcdManager/Library/Starter/*.gif`.
- Create: `tests/ImagePreview/StarterSetTests.cs`
- Modify: `tests/ImagePreview/Program.cs`, so that `Main` calls `StarterSetTests.Run()`.

**Interfaces:**
- **Produces:** the manifest resources `Starter/<name>.gif`, one for each of the seven names.
- **Produces:** `python tools/starter-gifs/generate.py [--check] <out-dir>`. The default writes the GIFs. `--check` regenerates them in memory and exits 1 if any byte differs from the files in `<out-dir>`.

- [ ] **Step 1: Write the failing test.** In `StarterSetTests.Run()`, for each of the seven names:
  - Open `typeof(LcdMediaEncoder).Assembly.GetManifestResourceStream("Starter/" + name + ".gif")` and assert it is non-null.
  - `PreviewMedia.Load` it and assert the first frame is 320 × 170 with more than one frame.
  - Run `LcdMediaEncoder.PrepareUpload(media, 1, .5, .5)` and assert `Data.Length <= 524_288` and `VisibleFrames <= 255`, and that `GifUpload.Validate` does not throw.

  Use the file's `Check(bool, string)` helper, naming the animation in each message.
- [ ] **Step 2: Run the test to confirm it fails.** Run `dotnet run --project tests/ImagePreview`. Expect `Check failed: starter plasma resource`.
- [ ] **Step 3: Implement `generate.py`.**
  - One function per animation, each `def <name>() -> tuple[list[PIL.Image.Image], int]`, returning frames and a delay in ms.
  - Output is 320 × 170 RGB. Fix the seed (`random.Random(8122026)`), use no dithering (`Image.Quantize.NONE`/`dither=Image.Dither.NONE` when palettising), and save with `loop=0` and `disposal=1`.
  - Keep encoded size low by using flat colour bands and limited palettes, since RLE only gains on runs of three or more identical pixels.
  - Make each loop seamless: the last frame must flow into the first.
  - Write each animation as `<out-dir>/<name>.gif`.
  - `stickman` is a stick figure performing a short readable loop, for example walking across, waving or jumping, on a flat background.
- [ ] **Step 4: Generate the set.** Run `uv run --isolated --no-project --with pillow python tools/starter-gifs/generate.py src/AorusLcdManager/Library/Starter`, then confirm `--check` exits 0.
- [ ] **Step 5: Run the test to confirm it passes.** Run `dotnet run --project tests/ImagePreview`, which should end with `… checks passed.`. If any animation is over budget, simplify that generator (fewer colours, flatter areas, fewer frames) and repeat Step 4.
- [ ] **Step 6: Commit** `tools/starter-gifs`, `src/AorusLcdManager/Library/Starter`, both csproj files and the tests, with the message `Generate and embed the seven starter animations`.

### Task 2: Library catalogue and settings

**Files:**
- Create: `src/AorusLcdManager/LibraryCatalog.cs`
- Create: `src/AorusLcdManager/AppSettings.cs`
- Modify: `tests/ImagePreview/ImagePreview.Tests.csproj`, to compile both files.
- Create: `tests/ImagePreview/LibraryTests.cs`. `Main` calls `LibraryTests.Run()`.

**Interfaces:**
- **Consumes:** the `Starter/<name>.gif` resources from Task 1, and `PreviewMedia.Load(Stream)`.
- **Produces:**
  - `internal enum LibrarySource { Starter, Folder }`
  - `internal sealed record LibraryItem(string Name, LibrarySource Source, string Location, string Error)`
    - `Location` is the resource name for starter items and the full path for folder items.
    - `Error` is null when the item is usable.
  - `internal sealed record FolderScan(string Folder, bool Found, IReadOnlyList<LibraryItem> Items)`
  - `static class LibraryCatalog`:
    - `IReadOnlyList<LibraryItem> Starter()`. Returns the seven items in the fixed order with display names "Plasma", "Aurora", "Starfield", "Synthwave grid", "Rain", "Embers" and "Stickman".
    - `FolderScan ScanFolder(string folder)`
    - `Stream Open(LibraryItem item)`
    - `PreviewMedia Load(LibraryItem item)`
  - `sealed class AppSettings { string LibraryFolder { get; set; } }`, with:
    - `static AppSettings Load(string path = null)`, where null means `%LOCALAPPDATA%\AorusLcdManager\settings.json`
    - `void Save(string path = null)`

- [ ] **Step 1: Write the failing tests.** In `LibraryTests.Run()`, using a fresh temporary folder:
  1. `Starter()` returns 7 items, all with `Error == null`, and `Load` of each succeeds.
  2. A folder holding `b.gif` (valid), `A.PNG` (valid), `notes.txt`, `broken.gif` (random bytes) and a subfolder `sub/c.png` scans to exactly `A.PNG`, `b.gif` and `broken.gif`. They are sorted by name, case-insensitive. `broken.gif.Error` is non-null and the other two have null `Error`.
  3. `ScanFolder(missingPath)` returns `Found == false` with no items and does not throw.
  4. `AppSettings` round-trips `LibraryFolder` through `Save(path)` and `Load(path)`.
  5. `Load` of a missing or corrupt settings file returns defaults (`LibraryFolder == null`).
- [ ] **Step 2: Run the tests to confirm they fail.** Expect a compile error: `LibraryCatalog` does not exist.
- [ ] **Step 3: Implement both files.**
  - `ScanFolder` lists files with `Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly)` and filters on the extension set.
  - Each file is validated with `PreviewMedia.Load`. Catch the exceptions `ImagePreview.ImportAsync` already catches, and store the error's `.Message` as `Error`.
  - `AppSettings` uses `System.Text.Json`. Create the directory on save, and write through a temporary file plus `File.Move(..., overwrite: true)`.
- [ ] **Step 4: Run the tests to confirm they pass.** Run `dotnet run --project tests/ImagePreview`, which should pass.
- [ ] **Step 5: Commit** with the message `Add the library catalogue and settings`.

### Task 3: Upload check

**Files:**
- Create: `src/AorusLcdManager/UploadCheck.cs`
- Modify: `src/AorusLcdManager/ImagePreview.xaml` and `ImagePreview.xaml.cs`. Add a `CheckText` `TextBlock` under the preview, run the check after import and on crop change with a 400 ms debounce, and enable `UploadButton` only when `Fits`.
- Modify: `tests/ImagePreview/ImagePreview.Tests.csproj`, to compile `UploadCheck.cs`.
- Create: `tests/ImagePreview/UploadCheckTests.cs`. `Main` calls `UploadCheckTests.Run()`.

**Interfaces:**
- **Consumes:** `LcdMediaEncoder.PrepareUpload`, `GifUpload.Validate`, `GifUpload.EraseWait`, `LcdPayload`.
- **Produces:**
  - `internal sealed record UploadEstimate(bool Fits, string Reason, int Bytes, int Pages, int VisibleFrames, int DelayMs, TimeSpan Duration)`
  - `static class UploadCheck`:
    - `UploadEstimate Evaluate(PreviewMedia media, double zoom, double x, double y)`
    - `const int PageMilliseconds`. Use a conservative placeholder of 40 until Task 7 measures it.
    - `const int FixedWaitMilliseconds = 3500`. This is the 2000 + 500 + 500 ms waits around the transfer plus 500 for the queries and selection.
  - `Duration = FixedWaitMilliseconds + GifUpload.EraseWait(bytes) + pages × PageMilliseconds`.

- [ ] **Step 1: Write the failing tests.**
  1. Two flat frames at 250 ms give `Fits`, `Bytes == 56` (the hardware-verified green/blue layout from `CheckUploadPayloads`), `Pages == 1` and `Duration == 3500 + 1400 + 40 ms`.
  2. A 256-frame flat GIF gives `!Fits` with a `Reason` containing "255".
  3. 30 frames of alternating-pixel stripes, plus the placeholder, give 31 × 108,804 bytes, about 3.37 MB. So `!Fits`, with a `Reason` containing "3,145,728" and `Bytes > 3_145_728`.
  4. `Evaluate` never throws for these inputs.
- [ ] **Step 2: Run the tests to confirm they fail.** Expect a compile error: `UploadCheck` does not exist.
- [ ] **Step 3: Implement `UploadCheck.Evaluate`.** Wrap `PrepareUpload` and `Validate`. An `InvalidDataException`, `InvalidOperationException` or `ArgumentException` becomes `Fits = false` with its message as `Reason`. Byte counts are 0 when nothing was encoded.
- [ ] **Step 4: Run the tests to confirm they pass.**
- [ ] **Step 5: Wire it into `ImagePreview`.**
  - Each import or crop change starts `Task.Run(() => UploadCheck.Evaluate(...))` tagged with an incrementing generation number. A result applies only if its generation is still the latest (Review Focus 3).
  - `CheckText` shows either "Fits · 56 bytes · 2 frames at 250 ms · about 5 s to upload" or "Too large to upload: <Reason>".
  - `UploadButton.IsEnabled = !working && media != null && latestEstimate?.Fits == true`.
  - While the check runs, the button stays disabled and the text reads "Checking upload size…".
- [ ] **Step 6: Verify by hand.** Build, then run the app from `src/AorusLcdManager/bin/Release/...`.
  - Open `artifacts/test-media/numbers-1-4.gif`. Expect "Fits · 16,904 bytes · 8 frames at 250 ms".
  - Move the zoom slider. The text should update about 0.4 s after you stop.
- [ ] **Step 7: Commit** with the message `Check upload size and time when media opens`.

### Task 4: FigCraft mockups (the owner's approval ends this task)

**Files:**
- Create: `docs/design/mockups.json` (the FigCraft command script)
- Create: `docs/design/aorus-lcd-manager.figcraft`
- Create: `docs/design/{screen,library,library-empty,image,image-uploading,telemetry-feed}.png`

**Interfaces:**
- **Produces:** the approved mockups that Tasks 5 and 6 follow, including the owner's chosen navigation (tabs or sidebar) and any changes they ask for.

- [ ] **Step 1: Write `mockups.json`.**
  - One 650 px wide desktop frame per PNG listed above, built with `frame.create`, `node.create`, `text.create` and `node.set` from `figcraft-cli commands`.
  - Start from the current palette (`#13171E`, `#1D242D`, `#303A46`, accent `#89DFC7`/`#9AF1D9`, text `#EDF2F6`/`#B4C1CF`) and Segoe UI. Fall back to `Inter` when using `--no-system-fonts`.
  - **Library** shows the Starter and My GIFs sections with 320:170 thumbnails, **Add folder…**, **Refresh** and **Open folder**, and one greyed item with its reason. **Library (empty)** shows the no-folder prompt.
  - **Image** shows the crop controls and the upload-check line.
  - **Telemetry** shows the feed switch on, plus **Remove readings from LCD**.
  - Show two navigation options as separate frames: tabs and a left sidebar.
- [ ] **Step 2: Build and render.** Run `figcraft-cli run docs/design/mockups.json --out docs/design/aorus-lcd-manager.figcraft`, then `figcraft-cli export docs/design/aorus-lcd-manager.figcraft -o docs/design/ --format png`. Rename the exports to the names above. Expect exit code 0 and the PNGs present.
- [ ] **Step 3: Check them.** View each PNG. The text must be legible, nothing clipped, and the 320:170 thumbnails correct.
- [ ] **Step 4: Commit** with the message `Mock up the redesigned app in FigCraft`.
- [ ] **Step 5: Get the owner's approval.** Show the owner the PNGs and ask them to pick a navigation option and request changes. Repeat Steps 1–4 until they approve. Record the decisions at the top of `docs/design/README.md`, and commit. **Tasks 5–6 do not start before this approval.**

### Task 5: Library view

**Files:**
- Create: `src/AorusLcdManager/LibraryView.xaml` and `LibraryView.xaml.cs`
- Modify: `src/AorusLcdManager/MainWindow.xaml` and `MainWindow.xaml.cs`. Add the Library view in the approved navigation, and handle `ItemChosen`.
- Modify: `src/AorusLcdManager/ImagePreview.xaml.cs`. Add `internal Task OpenAsync(Func<Stream> open, string displayName)` and `internal bool Busy`. The existing `ImportAsync(path)` becomes a call to `OpenAsync`.

**Interfaces:**
- **Consumes:** `LibraryCatalog`, `AppSettings` (Task 2) and `UploadCheck` (Task 3, through `ImagePreview`).
- **Produces:**
  - `LibraryView.ItemChosen` (`event EventHandler<LibraryItem>`)
  - `ImagePreview.OpenAsync`
  - `ImagePreview.Busy`, which is true while any import, export or upload runs.

- [ ] **Step 1: Build the view to the approved mockup.**
  - Thumbnails are decoded through `LibraryCatalog.Load` on a background task. Each is rendered at 160 × 85 with `ImageRaster.Render(frame, 1, .5, .5)`, capped at 64 frames, then frozen.
  - Thumbnails animate with one shared `DispatcherTimer` that stops while the view is hidden.
  - Greyed items have `Opacity = 0.45`, a tooltip with `Error`, and are not clickable.
  - **Add folder…** uses `Microsoft.Win32.OpenFolderDialog`, then saves `AppSettings` and rescans. **Refresh** rescans, and **Open folder** runs `explorer.exe "<folder>"`.
  - If the folder isn't found, show "Folder not found: <path>" with **Add folder…**.
  - Each item is a `Button` with `AutomationProperties.Name` set to its display name.
- [ ] **Step 2: Wire the item choice.**
  - `MainWindow` handles `ItemChosen`: if `ImageTab.Busy`, show "Wait for the current operation to finish." in the library status and do nothing (Review Focus 5).
  - Otherwise switch to the Image view and `await ImageTab.OpenAsync(() => LibraryCatalog.Open(item), item.Name)`.
- [ ] **Step 3: Run all suites and the build.** All must pass with 0 warnings.
- [ ] **Step 4: Verify by hand.**
  - The Library shows the 7 starters animating.
  - **Add folder…** pointed at `artifacts/test-media` shows `numbers-1-4.gif`. Restart the app and it is still there.
  - Clicking **Stickman** opens it in the Image view with a "Fits" check.
  - Rename the folder and click **Refresh** to see "Folder not found".
- [ ] **Step 5: Commit** with the message `Add the GIF library view`.

### Task 6: Restyle the remaining views

**Files:**
- Modify: `src/AorusLcdManager/MainWindow.xaml`, `ImagePreview.xaml` and `TelemetryView.xaml`
- Create: `src/AorusLcdManager/Theme.xaml` (shared brushes and styles, merged in `App.xaml`)
- Modify: `src/AorusLcdManager/App.xaml`

**Interfaces:**
- **Consumes:** the approved mockups from Task 4.
- **Produces:** visual changes only. Control names, event handlers and code-behind behaviour stay as they are.

- [ ] **Step 1: Move colours and styles into `Theme.xaml`.** Restyle each view to match its mockup, keeping every existing `x:Name`, `Click`/`Checked` handler and `AutomationProperties`.
- [ ] **Step 2: Run all suites and the build.** All must pass with 0 warnings.
- [ ] **Step 3: Compare with the mockups.** Screenshot each view of the running app at the default size and put it next to its mockup PNG. Fix visible differences in layout, spacing and colours.
- [ ] **Step 4: Commit** with the message `Restyle the app to the approved design`.

### Task 7: On-card verification, timing calibration, docs and release build

**Files:**
- Modify: `src/AorusLcdManager/ImagePreview.xaml.cs`. Time the upload with a `Stopwatch` around `WindowsPanel.Upload`, and show "Uploaded N pages in X s".
- Modify: `src/AorusLcdManager/UploadCheck.cs` (`PageMilliseconds`)
- Modify: `README.md` and `docs/Legacy-LCD.md`

- [ ] **Step 1: Upload a starter animation.** With the owner watching, upload one starter animation from the Library through the normal confirmation. The owner confirms it plays. Record the bytes, pages and elapsed time.
- [ ] **Step 2: Calibrate the upload-time estimate.**
  - Set `PageMilliseconds = round((elapsedMs − FixedWaitMilliseconds − EraseWait(bytes)) / pages)`, clamped to at least 1.
  - Update the Task 3 test's expected `Duration` to match.
  - Run all suites.
- [ ] **Step 3: Update the docs.**
  - In the README, describe the Library (starter set, **Add folder…**, upload check), the starter set's MIT origin, and `tools/starter-gifs`.
  - In `docs/Legacy-LCD.md`, add the measured page timing.
- [ ] **Step 4: Publish and commit.**
  - Run `dotnet publish src/AorusLcdManager -c Release -p:PublishProfile=WindowsX64 -o artifacts/AorusLcdManager-Windows-x64`.
  - Commit with the message `Verify the library on the card and calibrate upload time`.
  - Do not push or release without the owner's go-ahead.
