# Redesign mockups

**Owner decision, 8 December 2026: approved, with left-sidebar navigation (`nav-sidebar.png`) and all of the designer's additions kept.** The additions are:

- the "On the LCD now" chip
- value labels on the crop sliders
- the upload progress bar
- the folder path and file count in the My GIFs header
- the dark title bar
- the rename of the "Image preview" tab to "Image"

Each view's content follows its mockup. The tab mockups show the views; only the Library has a sidebar mockup. In the WPF build, each view sits in the content column to the right of a 150 px sidebar.

Controller ruling: the window widens so that the content column keeps the 650 px layout drawn in the tab mockups. That makes the window about 800 px wide, with the Library scrolling vertically. The no-image, pre-read and waiting-for-metrics states are not drawn and keep the current app's behaviour (`DropHint`, `AllowDrop`, disabled controls and placeholders).

## Files

| File | What it is |
| --- | --- |
| `build-mockups.mjs` | Node script that writes `mockups.json`. Edit this, not the JSON. |
| `mockups.json` | The FigCraft command script (`node.create` trees, then `image.place`, `fill.copy` and `fill.paste` for the thumbnails). Self-contained: the images are embedded as base64. |
| `aorus-lcd-manager.figcraft` | The FigCraft document built from `mockups.json`. One page, eight top-level frames, each named after its PNG. |
| `thumbs/` | Stills used as thumbnails: a frame of each starter GIF (frame n/3 of `src/AorusLcdManager/Library/Starter/*.gif`) and two placeholder images, `koi-pond` and `sunset-drive`, standing in for the owner's own GIFs. Those two are original placeholder art drawn for the mockups; they contain no third-party content. |
| `*.png` | The frames exported at 2× (1300 px wide for the 650 px window). |

Rebuild from the repository root:

```sh
node docs/design/build-mockups.mjs
figcraft-cli run docs/design/mockups.json --out docs/design/aorus-lcd-manager.figcraft
figcraft-cli export docs/design/aorus-lcd-manager.figcraft -o docs/design/ --format png --scale 2
```

`figcraft-cli` is FigCraft 0.20.0 portable (`H:\James_NAS\Software-Tools\Art-Craft-Apps\figcraft-0.20.0-windows-x64-portable`). The export writes the PNGs under their final names, so no renaming is needed. The renders use the system fonts Segoe UI and Segoe Fluent Icons, which Windows 11 has.

## The PNGs

The six view mockups use the **tabs** navigation. With the sidebar instead, each view keeps the same content in a 460 px column to the right of the sidebar.

| PNG | Shows |
| --- | --- |
| `screen.png` | Screen view after a panel read. The **Current screen** card (Uploaded animation, Legacy LCD firmware F1.2), the three screens as radio cards with "On the LCD now" on the current one and **Original animation loop** selected, **Apply screen**, **Read panel**, **Check bus access**, and the status line. |
| `library.png` | Library view with a folder set. **Starter animations** (Plasma, Aurora, Starfield, Synthwave grid, Rain, Embers, Stickman) with Aurora under the pointer, then **My GIFs** with the folder path and file count, **Add folder…**, **Refresh** and **Open folder**, and three files. `long-render.gif` is greyed out, with the reason in its tooltip: "The GIF exceeds 256 frames or 96 MiB of decoded canvas data." |
| `library-empty.png` | Library view with no folder set. **My GIFs** shows the "Add a folder of your own GIFs" prompt and **Add folder…**. Refresh and Open folder are not shown, as the spec says. |
| `image.png` | Image view with a GIF open: file details, the RGB565 preview with **Pause**, the crop card (**Zoom**, **Horizontal position**, **Vertical position**, **Reset crop**), the upload check "Fits · 16,904 bytes · 8 frames at 250 ms · about 5 s to upload", the status line, **Export LCD payload…** and **Upload to LCD…**. |
| `image-uploading.png` | The same view during an upload: "Uploading page 23 of 67…" with a progress bar, and every other control disabled. The confirmation dialog that comes before this is unchanged and not shown. |
| `telemetry-feed.png` | GPU telemetry with the LCD feed on: six metric cards, the **Show these readings on the LCD** switch on, **Remove readings from LCD**, the feed status and the explanation. |
| `nav-tabs.png` | **Navigation option A, tabs.** The Library view in a 760 px tall window, scrolled to the top. |
| `nav-sidebar.png` | **Navigation option B, left sidebar.** The same Library view and window height with a 150 px sidebar. The thumbnails go to two columns of 224 × 119. |

The two navigation frames are cut at the same window height on purpose, so the owner can compare how much of the Library each option shows. The scroll bar on the right marks the rest. `library.png` shows the whole Library.

**Tabs** keep the full 600 px width, so three thumbnails fit across. The brand header and status line sit above the tabs. **The sidebar** keeps the navigation and the board status visible while the Library scrolls and leaves room for more views later. It costs width, so the Library needs four rows of starters instead of three and scrolls further.

## Palette

The starting palette is kept. The additions are marked "new".

| Role | Colour | Use |
| --- | --- | --- |
| Window background | `#13171E` | As now. |
| Title bar | `#0E1116` | New. Dark title bar (WPF: `DwmSetWindowAttribute` with `DWMWA_USE_IMMERSIVE_DARK_MODE`, or a custom chrome). |
| Sidebar | `#0F1318` | New. Option B only, with a `#222A33` edge. |
| Card | `#1D242D` | As now, with `#303A46` border, corner radius 12 (was 10). |
| Raised (secondary button) | `#232B35` | New, with a `#3A4654` border. |
| Preview well | `#0A0C10` | As now. |
| Accent | `#89DFC7` | Primary buttons, selection, switch, progress, slider fill. |
| Accent strong | `#9AF1D9` | Values, icons and accent text. |
| Accent soft | `#1C3532` | New. Icon tiles and chips behind accent glyphs. |
| Upload check strip | `#162826` with `#24433F` border | New. The "Fits" line. |
| Text | `#EDF2F6` | As now. Text on the accent is `#111A1C`. |
| Secondary text | `#B4C1CF` | As now. |
| Tertiary text | `#8593A3` | New. Inactive tab icons, the long feed explanation, greyed file names. |
| Disabled | `#5F6B78` on `#1A2028` | New. Disabled buttons and sliders. |
| Warning | `#F2C27B` | New. The warning glyph on a greyed library item. |
| Tooltip | `#2A333E` with `#3A4654` border | New. |

**Contrast.** FigCraft's `inspect.contrast` was run on all 304 text layers. All text on enabled controls passes WCAG AA. The lowest body text is `#8593A3` on the card at about 5:1. The only layers under 4.5:1 are disabled controls, which WCAG exempts, the disabled maximise glyph and the greyed-item placeholder icon, which is 3.18:1 (graphics need 3:1).

## Typography and icons

- **Segoe UI** throughout. Window heading 20 SemiBold, section headings 16 SemiBold, body and buttons 14, captions and status lines 13, telemetry values 26 SemiBold.
- **Segoe Fluent Icons** glyphs as text, the way WPF can draw them with `FontFamily="Segoe Fluent Icons"`. Navigation: Screen `E7F4`, Library `E8F1`, Image `EB9F`, GPU telemetry `E9D9`. Brand mark `E950`. Others: Add folder `E8F4`, Refresh `E72C`, Open folder `E8DA`, Open image `E838`, Upload `E898`, Export `E896`, Pause `E769`, Reset crop `E7A7`, Check bus access `E9F5`, check `E930`, warning `E7BA`, info `E946`; metrics `E9CA`, `EC4A`, `E9D2`, `E945`, `E964`, `EEA1`.
- Shapes are flat fills, 1 px borders and rounded corners only: no shadows, blurs or gradients, so each maps onto a WPF `Border`, `Ellipse` or restyled control template.

## Panel aspect ratio

Every thumbnail and the preview are exactly 320:170 (32:17). Library thumbnails are 192 × 102 (tabs) and 224 × 119 (sidebar). The Image preview is 384 × 204, 1.2× the panel, as now.

## Changes from the current UI

For Tasks 5 and 6. Every existing control and status message is kept.

- **Navigation.** A fourth view, Library, between Screen and Image. The "Image preview" tab becomes **Image**. The Screen status message "See the Image preview tab." must follow the new name.
- **Screen.** The radio buttons become full-width option cards. The option matching the current screen gets an "On the LCD now" chip. **Read panel** and **Check bus access** get icons.
- **Image.** **Pause** moves into the preview well. **Reset crop** moves to the crop card's heading. The sliders show their values. During an upload, the status line becomes the heading of a progress card. The bar uses the page counts the upload already reports through `Progress<(int Page, int Pages)>`, so the panel code is unchanged.
- **GPU telemetry.** Six metric cards in three columns with icons. The feed check box becomes a switch. The feed status line stays live, and the explanation becomes a fixed caption under it.
- **Library.** As in the spec. The My GIFs header also shows the folder path and the file count.
