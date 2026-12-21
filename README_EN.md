<div align="center">
  <img src="docs/assets/banner.svg" alt="RealTimeMaskPainter — Unity Editor real-time mask painter" width="100%">
</div>

# RealTimeMaskPainter · Real-Time Mask Painting in Unity

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b> · <a href="README_JP.md">日本語</a>
</p>

> **Paint masks like in Photoshop. See the result live in Unity.**

**An Editor-only plugin for VRChat / character / texture creators and Unity tool developers**: paint masks directly inside the Unity Editor, manage Photoshop-style layers, transform and edit Bézier pen curves, watch the scene model update in real time while you paint, and interoperate with PSD. **MIT-licensed · zero third-party runtime dependencies · never modifies original textures or materials · no Photoshop required at runtime.**

![License](https://img.shields.io/badge/license-MIT-22c55e.svg)
![Unity](https://img.shields.io/badge/Unity-2022.3%20LTS%2B-111827.svg?logo=unity&logoColor=white)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20x64-0ea5e9.svg)
![Editor-only](https://img.shields.io/badge/Editor--only-yes-8b5cf6.svg)
![Runtime deps](https://img.shields.io/badge/runtime%20deps-0-ffb86b.svg)
![Version](https://img.shields.io/badge/version-v0.12.13-7c5cff.svg)
![GitHub](https://img.shields.io/badge/GitHub-VRChatCN--Kipfel%2FRealTimeMaskPainter-181717.svg?logo=github&logoColor=white)

**[Full User Guide (中文)](USER_GUIDE.md) · [Changelog](CHANGELOG.md) · [Validation Report](VALIDATION_REPORT.md) · [PSD Interop Report](PSD_CODEC_REPORT.md) · [Repository Rules](AGENTS.md) · [License Audit](LICENSE_AUDIT.md)**

> [!NOTE]
> The detailed [USER_GUIDE.md](USER_GUIDE.md) is currently written in Chinese. This README covers all the essentials in English; the Japanese version is [README_JP.md](README_JP.md). The in-editor UI is also in Chinese (menu paths are quoted as-is below with English notes).

---

## ✨ Why give it a try

**Paint a mask in PS → export PNG → switch to Unity → check the model → go back to PS if it's off** — a loop familiar to many VRChat outfit, texture and model creators.

RealTimeMaskPainter moves that loop into the Unity Editor:

- 🎯 **What you paint is what you see**: paint in the plugin canvas while the scene model renders live in the Scene view. Supports `original + color overlay / grayscale mask only / original + half-transparent overlay`; original materials/textures are never modified.
- 🖼️ **Pick a texture = default base layer**: select a texture in the left “Textures” list and it appears in the Layers panel as the default base layer (thumbnail = texture, name = texture name) — paint, erase, fill, transform and undo directly on it; old projects migrate automatically; no separate base overlay is composited any more.
- 🪄 **Quick selection = one-click hair tuft**: when a texture has a UV mesh, click a tuft with Quick Selection to immediately select the UV island (region) under the cursor, bounded by UV edges — ready to fill or paint as a mask; adjacent tufts are distinguished (Shift add / Alt subtract); textures without UV mesh fall back to color quick selection.
- 🎯 **Better UV quick selection**: UV mode now uses a click-target cursor (corner brackets + crosshair + UV tag instead of a big brush circle); the left panel is leaner (shorter image/PSD hint, 3-line realtime preview, load-mask entry removed while drag-in still works); Quick Selection gains **Edge Expand** (0–32px, default 0, reset button) that live-expands the selection and updates marching ants/pixel count; UV island interior gaps are auto-filled (no holes/inner ants) and the overlay is cleared on every rebuild so only current edges show.
- 🎨 **PS-style color picker + cleaner panels**: click the foreground/background swatch to open a color picker (HSL / RGB / hex inputs; 12 default swatches + “My swatches” with add/remove, persisted locally); Settings moved to the top toolbar; layer up/down arrows removed in favour of drag sorting; long panel notes trimmed and wording corrected.
- 🎨 **PS-style picker redesign + layer Fill/Opacity**: the picker now has a saturation/value color field + vertical hue strip on the left, new/current preview, HSL/RGB/hex inputs on the right, and default + custom swatches at the bottom; the layer panel gains Opacity and Fill sliders wired to CPU/GPU compositing, undo and `.mpmask` (live canvas updates); layer/save button widths fixed without clipping.
- ♟️ **Transparency checkerboard + layer blend modes + undo/redo**: the canvas shows a white/light-gray checkerboard behind transparent/semi-transparent areas (view-only; not part of export/save/selection); the layer panel gains a 26-mode blend dropdown (Normal/Multiply/Screen/Overlay/Darken/Lighten/…) wired into CPU/GPU compositing; full redo added (Ctrl+Shift+Z / Ctrl+Y; menu/toolbar/button) covering blend, opacity, fill, sorting, pixels and more.
- 🖼️ **Dropped images become independent layers + WEBP/TIFF and more**: dropping an image into an existing project now adds a new top layer (never merges/overwrites the selected layer; empty project still creates a new project); Windows WIC decoding adds PNG/APNG, JPG, TGA, BMP, GIF, WEBP (lossy/lossless), TIFF, ICO, HEIC/HEIF, AVIF, JXL; unsupported formats show an explicit message and non-native formats are transcoded to PNG assets.
- 📂 **Open accepts PSD / PSD import no longer needs a pre-selected base**: the Open button / Ctrl+O now accepts `.psd/.psb` and enters the layered PSD import flow (no more false "open project failed"); PSD append works without a base, in blank documents and after adding a new layer; flattened PSDs (0 layer records) fall back to the merged composite as base or a `PSD 合成` layer; CMYK/empty/corrupt files fail with explicit reasons.
- 🔍 **PSD sharpness fix**: canvas preview no longer capped at 768 — it samples at physical screen pixels for the current zoom (min long edge 768, max 4096, 1:1 source pixels at >=100%, 100 ms debounce on zoom/resize, explicit downscale indicator when capped); fixed a 1 px GPU shift when the compositor bbox origin is negative (no more soft/offset text); realtime preview cap 1024→4096. Sample `表情参考.psd`: preview PSNR 24.57→99.00, GPU/CPU max diff 255→1.
- 🆕 **v0.12.13**: PSD 16/32-bit RGB/Grayscale (`Lr16`/`Lr32`, raw/RLE/ZIP+prediction; 8-bit conversion stated; CMYK/PSB/invalid depth fail explicitly); fixed text-field focus blocking shortcuts (Ctrl+T/Ctrl+Enter etc.); fixed layer-list wheel direction (scroll + keep drag sort/scrollbar); added **Clipping Mask (Ctrl+Alt+G)** (CPU composite, GPU fallback, undo/project/PSD native flag, ↳ marker); added **Move tool V** (Move Layer / Move Group, Shift axis lock); **Marquee Shift-drag = equal-width/height square** (no longer adds to selection); reorganized Settings into cards.
- 🧱 **More than a single-layer mask**: Photoshop-style layers, groups, opacity, 26 blend modes and **off-canvas pixels preserved, never cropped**, plus simultaneous free transform for multiple layers/groups.
- 🔄 **Two-way PSD interop**: pure-C# codec (no Photoshop at runtime); imports groups/hidden layers/clipping/adjustments/effects/text cache/smart-object cache/masks; exports pixel layers + groups + hidden layers + merged composite + base-layer marker, verified by round-trips.
- ⚡ **Built for 2K/4K textures**: GPU compositing (GPU-first / auto / CPU-first, with automatic fallback) plus a CPU reference; 2048² multi-layer compositing drops from seconds to milliseconds.
- 🧰 **Complete workflow**: undo budget (100 steps / 512 MB), autosave & crash recovery, `.mpmask` projects, PNG/JPEG/PSD export, Photoshop-style save shortcuts, scene-save locking, hardware HUD and two re-runnable self-test suites.

> The goal is not to "replace Photoshop", but to keep the **mask-painting / iteration** step inside the engine and treat PSD as an exchange format. Text, shapes and smart objects in a PSD are rasterized from their cached pixels; adjustments/effects are baked into pixels. Keep the original PSD for lossless editing — this plugin never overwrites it (it reads originals and works on copies inside the project). See [Known limitations](#limitations).

---

## 🚀 Core features

| Feature | What you get |
|---|---|
| **Photoshop-style layers** | Multi-layer, groups/ungroup, drag-to-reorder, visibility, opacity, 20 separable + 6 non-separable blend modes (hue/saturation/color/luminosity/darker color/lighter color); off-canvas pixels are **preserved, not cropped**, and shown dimmed. |
| **PSD import / export** | 8-bit RGB/RGBA/grayscale PSD; groups, hidden layers, clipping, opacity, blend keys, masks; text/shapes/smart objects rasterized from cached pixels; adjustments/fills/effects baked by affected range; export does not flatten layers and keeps groups, hidden layers, negative/off-canvas bounds, RLE, merged composite and the `0x4D50` base-layer marker. |
| **Image import** | PNG/JPG (Unity decode) + TGA/BMP (pure C#); drag/Add/Set as base; copied into the project with SHA-256 dedup; empty document → image becomes the base of a new project; existing document → image applies to the selected layer. |
| **Free transform** | Corner/edge scale (Shift = uniform), rotate outside the box (Shift = 15° steps), move inside the box, `−90°/+90°/Reset`; multi-layer/group unified transform; **live canvas + scene preview while transforming**; commit with half-float GPU or CPU bilinear resampling (premultiplied alpha). |
| **Pen curves** | Bézier anchors/handles; after closing you can still drag the last/coincident anchors; drag anchors/coincident points to pull symmetric handles; drag any segment of a closed path to bend the curve; `Ctrl` moves anchors, `Alt` single-side/releases the outgoing handle, `Esc` cancels; one-step undo. |
| **GPU compositing** | Custom `Hidden/MaskPainterCompose` (Built-in, half-float intermediate RT, integer pixel mapping) covering canvas preview, realtime preview, export, PSD merged composite and transform resampling; **max ≤ 1** vs the CPU reference (preview/export/transform); about **22–138×** faster for 1–8 layers; unsupported blends / over-budget / errors automatically fall back to CPU. |
| **Undo budget** | 64×64 tile copy-on-write; default **100 steps / 512 MB**; automatically evicts oldest beyond the budget; ≥75% / ≥95% warning bars + `清理旧撤销` (trim old undo); `Alt+Z` undo (`Ctrl+Z` is left to Unity's scene undo). |
| **Save / autosave** | `.mpmask` (MPK1 + Deflate + SHA-256, atomic write + `.bak`); `Ctrl+S` overwrites current, `Ctrl+Alt+S`/`Ctrl+Shift+S` save as; default 10-minute idle autosave; PSD/unsaved documents only write a recovery point (**never touches the original PSD**); next launch shows `恢复/忽略` (Recover / Ignore) at the bottom. |
| **Export & delivery** | `.mpmask` project, PSD, PNG (B&W mask / color layers / composite with base / current layer), JPEG (4 contents + quality); `导出到电脑…` defaults to Downloads; overwrite confirmation, default paths, remembered folders, inline feedback. |
| **Realtime preview + hardware HUD** | Live preview via a material copy of the scene model (auto-restored on close/save/texture switch); always-on bottom-right `CPU · Memory · GPU · VRAM` HUD (1 s sampling, click-through, hideable; Windows PDH; shows `—` on failure). |
| **Engineering quality** | Two production self-test suites (legacy 23 + v0.12 6); real PSD samples / PS 2023 open & round-trip checks, GPU↔CPU comparison and benchmarks; [Validation Report](VALIDATION_REPORT.md) and [License Audit](LICENSE_AUDIT.md) are public. |

---

## 🖼️ A quick look

> The screenshots below use **synthetic test patterns drawn by this project** (stripes / rings / gradients / bands). They contain no user or third-party art, real PSD samples or local machine information; asset provenance and checksums are in [docs/assets/README.md](docs/assets/README.md).

### Multi-layer / group free transform · live preview

![Multi-layer free transform with live preview](docs/assets/transform-preview.png)

*Select multiple layers or a group and press `Ctrl+T`: one shared bounding box, live transform preview, off-canvas content kept and dimmed; layers/grouping can be dragged on the right.*

### Image as the selected layer's base

![Image as the selected layer's base](docs/assets/image-layer.png)

*Replace/add an image on the selected layer: an empty layer becomes the image; with existing content, the image is placed underneath and the old content stays on top; only that layer changes, other layers stay untouched.*

### Pen: edit closed anchors and curves

![Pen curve editing](docs/assets/pen-curve.png)

*After closing a path you can still edit any anchor/handle; drag an anchor or coincident point to pull symmetric handles, or drag a segment to bend the curve; undo/cancel are complete.*

---

## ⚡ Three steps to start

**Requirements**: Unity **2022.3 LTS+** (tested on 2022.3.22f1), Windows 10 x64, Built-in render pipeline + Linear; Editor-only (not part of runtime builds).

```bash
git clone https://github.com/VRChatCN-Kipfel/RealTimeMaskPainter.git
# or use Code → Download ZIP on GitHub
```

1. **Install** — copy the repository's `Editor/` directory into your Unity project at `Assets/Editor/RealTimeMaskPainter/` (the repo includes `.meta` for clean upgrades). If the maintainers have provided `RealTimeMaskPainter_vX.Y.Z.unitypackage`, you can import it directly.
2. **Open** — menu `实时蒙版绘制/打开面板` (Open panel).
3. **Paint** — pick a texture on the left (or `新建空白文档` (New blank document) / `添加图片…` (Add image…) / `添加 PSD…` (Add PSD…)), paint in the center canvas, and use layers/color/blend on the right. `保存/导出` (Save / Export) stays pinned at the bottom; the hardware HUD sits in the bottom-right corner.

**Run the self-tests first** (they never modify materials or the scene):

- `实时蒙版绘制/自检（不改材质）` (Self-test, does not modify materials) — the legacy 23 checks (brush/color/segment/layers/save/wand/selection/pen/fill/AA/cleanup).
- `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）` (v0.12 self-test: PSD/GPU/HUD/blend) — 6 checks (defaults, 26 blend keys, PSD round-trip, GPU compositing/transform vs CPU, HUD).

> Until the maintainers publish a `unitypackage`/`zip` Release, install from source. Packaging and releases require the repository owner's confirmation per [AGENTS.md](AGENTS.md).

---

## ⌨️ Common shortcuts

| Action | Shortcut |
|---|---|
| Save current file (default format / Save As when there is no current file) | `Ctrl+S` |
| Save As (project / PSD / PNG / JPEG) | `Ctrl+Alt+S`, `Ctrl+Shift+S` |
| Open project | `Ctrl+O` |
| Undo (plugin undo stack; no redo) | `Alt+Z` or menu `实时蒙版绘制/撤销`; `Ctrl+Z` is Unity's scene undo |
| Free transform / commit / cancel | `Ctrl+T`; `Enter` commits, `Esc` cancels (`Ctrl+Enter` converts a pen path to a selection) |
| Fit to window / 100% | `Ctrl+0` / `Ctrl+1` |
| Pan / zoom | `Space+Left drag` or middle drag; wheel; `-`/`=` |
| Tools | Brush `B`, eraser `E`, quick selection `Q`, lasso `L`, marquee `M`, magic wand `W`, pen `P`, gradient `G`, eyedropper `I`; `U` UV wireframe |
| Brush size / duplicate layer / colors | `[` `]`; `Ctrl+J`; `X` swaps foreground/background, `D` resets defaults |

For the full guide to layers/selection/magic wand/quick selection/pen/gradient/eyedropper/palette/save & autosave, see **[USER_GUIDE.md](USER_GUIDE.md)** (Chinese).

---

## 🧪 Quality, verification and "no hype, no hiding"

**Verified (local machine + automation)**

| Item | Result |
|---|---|
| Production self-tests | Legacy `自检（不改材质）` **23 PASS**; `自检 v0.12（PSD/GPU/HUD/混合）` **6/6 PASS** |
| Version regression | v0.12.13: `V0133V` **20 PASS** + `V0133P` **13 PASS** + real 16-bit `成品海报.psd` (3435×2160, 9 roots/20 leaves, merged pixel verified), 16/32 raw+ZIP prediction, 16 gray, CMYK/PSB/depth7 explicit failures, 60.psd/image/hide-show/save-load regressions, PSD native clipping roundtrip, selftests 23+6 PASS; v0.12.12: `V0132V` **13 PASS** + `V0132` before/after (PSD parse/base full-res PSNR 57.91; preview 768×643→2450×2052, PSNR 24.57→99.00, gradient 0.582→1.000, GPU/CPU max 255→1; Open in no-base/base/new-layer + Add PSD/drop entries; high-frequency sharp.psd 1px stripes preserved; 60.psd; image/hide-show/save-load; downscale indicator) + 231% UI screenshot; v0.12.11: `V0131V` **17 PASS** (Open→PSD for 12345.psd in no-doc/no-base/selected-base/new-layer states; PSD layer content signatures identical; direct PSD entry regression; 60.psd text baking; flattened PSD merged fallback; CMYK/fake PSD/bad mpmask explicit errors; image drop/hide-show/save-load) + `V0131`/`V0131P2` root-cause matrix (12345/60/fs1/123/23456/4 all succeed via PSD import in 3 states); v0.12.10: `V0130` **20 PASS** (PNG 8/16-bit/palette, WEBP lossy/lossless, TIFF raw/LZW/Deflate, GIF, ICO decode; bad WEBP/unknown ext explicit errors; dropping PNG after selecting project texture = +1 independent layer, original untouched, hide/opacity independent; dropping WEBP/PNG/TIFF = 2→5 layers with old layers unchanged; PNG asset copies; SVG/bad WEBP warnings; empty project → new project; menu Add Image merge regression; 4-layer save/load byte-identical) + 4-layer UI screenshot; v0.12.9: `V0129` **13 PASS** (checkerboard white/gray + export byte-identical + preview/mode3 alpha; 26-mode menu & required six values; CPU-vs-GPU 0 mismatch for all 26 modes; UI helper blend + undo/redo; opacity/fill undo/redo; new action clears redo; Ctrl+Shift+Z / Ctrl+Y; duplicate copies attrs; project save/load + old Normal default; drag-sort undo/redo; pixel undo/redo; new doc clears stacks) + real keyboard undo/redo + checker/multiply screenshots; v0.12.8: `V0128` **11 PASS** (opacity/fill composite alpha 255/128/64/0, structure undo, project save/load 180/90, HSV field pick, HSL/RGB/hex, swatch add/persist/select/remove, cancel, button text widths, picked-color brush, layer drag-sort+undo) + real mouse slider drags (255→71 / 28% canvas dim), field click (#95413F), red swatch, add-swatch; v0.12.7: `V0127ColorLayers` **16 PASS** + `V0127Selection` **8 PASS** (HSL/RGB/hex inputs, swatch add/persist/remove, bg target, cancel, picked colors painted, settings entry/window, layer drag-sort + undo, duplicate/delete/undo, project save/load; UV select/expand/overlay/fill/undo/color fallback) + real-click settings + picker UI screenshots; v0.12.6: `V0126Probe` **15 PASS** (big UV island hole-filled 884,917 px/no enclosed holes; old-hole click; exact overlay edges across small→big→+2→+4→reset→rapid→ants tick; reset==raw; adjacent island disjoint; +2 fill/undo; synthetic ring deep-hole fallback; independent/overlapping island clickable) + real mouse big-island 880,548→+2 908,920 px; v0.12.5: `V0125Probe` **8 PASS** (ExpandSelection r0/r1/r2; live UV expand with ants overlay/pixel count sync; fill+undo on expanded selection; add/subtract then whole-selection expand; color quick selection expand; context invalidation; realtime toggle/mode persistence; load-mask UI removed while dropped-image path works) + real mouse target cursor/tuft click/+2px expand screenshots + 1818×1000 layout; v0.12.4: `V0124Probe` **16 PASS** (UV island build 50 islands, click selection == island raster, largest island 5,194 tris/160ms, adjacent islands disjoint, empty-area no-select, 3px snap, Shift add, Alt hard subtract, fill+undo, color mode, no-UV fallback, 512² texture) + real mouse click on small/tall tufts + fill mask + real Alt+Z; v0.12.3: `V0123Probe` **20/20 PASS** + real mouse migration/paint/Alt+Z; v0.12.2: `V0122PerfProbe` / `V0122VerifyProbe` / `V0122Pen2Probe` / `V0122BreakProbe` PASS + real mouse fast drag / anchor drag / segment drag / coincident point / texture switch checks (probes removed from the repo before delivery) |
| PSD samples | 7 real-world samples (including 4096², 124 layers, 54 adjustments, 19 groups): recomposed vs PSD merged composite **mean 0.00–1.10 / 255**; export→re-import changedPixels=0; PS 2023 (24.5.0) open + PS-generated adjustment-layer fixture verified (not every effect has a per-item PS check; see limitations) |
| GPU vs CPU | Canvas preview / visible composite / color & grayscale export / transform resampling **max ≤ 1**; 20-blend stress case max ≤ 3; 1–8 layer speedup 22–138× (RX 6900 XT / D3D11) |
| Real input | Real mouse paint/undo; real `Ctrl+S` / `Ctrl+Alt+S` / `Ctrl+Shift+S` / `Alt+Z`; real scene-save-lock verification; captures of the PSD import dialog / settings / export windows |
| Clean-up & safety | Test residue/probes/EditorPrefs cleaned; scene left unsaved; user PSDs untouched; sensitive scan true hits 0; no GPL/AGPL |

**Not yet verified / boundaries** (details in [VALIDATION_REPORT.md](VALIDATION_REPORT.md) and [PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md)):

<a id="limitations"></a>

- URP/HDRP, NVIDIA/Intel, macOS/Linux and mobile are untested; GPU is verified only on AMD RX 6900 XT / D3D11 / Built-in (errors fall back to CPU automatically; you can force CPU-first).
- External file drag & drop relies on Unity's `DragAndDrop`; when Unity runs as administrator and Explorer does not, Windows UIPI may block external drops — use the `添加图片…/添加 PSD…` buttons in the left panel instead.
- Real-mouse automation of utility dialog buttons is unreliable; real-mouse transform handle dragging was not automated (math, preview, commit, undo and GPU-vs-CPU are covered).
- PSD is not a lossless layered editor: text/shapes/smart objects are rasterized; adjustments/effects are baked approximately; PatternOverlay/Bevel/Satin etc. are unsupported; PSB/16-bit/CMYK etc. are rejected; PS re-saving loses the base marker; export contains only pixel layers + groups.
- No redo; undoing to the save point does not clear "unsaved"; HUD GPU/VRAM depends on Windows PDH (`—` on RDP/VM); autosave was verified via forced trigger rather than waiting a real 10 minutes.

---

## 🧭 Who it's for

- **VRChat outfit / texture / model creators**: draw masks, manage layers and preview the model directly in Unity, cutting the PS ↔ Unity round-trips.
- **Unity artists / indie developers**: a Photoshop-style, scriptable (MIT source), zero-runtime-dependency mask tool.
- **PSD workflow users**: layered PSD assets you want to keep editing/transforming/previewing in Unity; or Unity layers you want to export as PSD for an artist to continue.
- **Tool developers / contributors**: a clean structure (editor modules + pure-C# PSD codec + GPU shader + Windows HUD sampler) that is extensible and auditable.

---

## 🏗️ Tech overview

- **Editor-only C# (Unity 2022.3 LTS / C# 9 / .NET Standard 2.1)**; namespaces `Yuwanovo.MaskPainter` (PSD: `Yuwanovo.MaskPainter.Psd`; HUD: `RealTimeMaskPainter.Hardware`).
- **`Editor/`**: 43 code files + `Editor/LICENSE.md` + `Editor/THIRD_PARTY_NOTICES.md` + `.meta` (including `Psd/` 11 files, `Shaders/MaskPainterCompose.shader`, two self-test suites, HUD sampler).
- **`Editor/Psd/`**: original pure-C# PSD reader/writer/rasterizer/adjustments/effects (~7.1k lines, zero third-party runtime dependencies).
- **GPU**: `MaskGpuCompositor` + `Hidden/MaskPainterCompose` (4 passes: BASE/LAYER/COPY/TRANSFORM; `ARGBHalf` intermediate RT + one quantization; layer textures cached by `(id, version, ref, bounds)`; >2 GB texture budget falls back to CPU).
- **HUD**: `HardwareSampler` (Windows PDH 3D + High Priority 3D from `\GPU Engine(*)\Utilization Percentage`, `\GPU Adapter Memory(*)\Dedicated Usage`, `K32GetProcessMemoryInfo`, DXGI adapter names; background thread + 25 ms timeout + cache; no network, no external processes).
- **Verification**: two production self-test suites; 9 dev probes (Core/Project/Image/Undo/Flow/GPU/PSD/PSD-Ext/Dialog) and v0.12.1/v0.12.2/v0.12.3/v0.12.4/v0.12.5/v0.12.6/v0.12.7/v0.12.8/v0.12.9/v0.12.10/v0.12.11/v0.12.12 regression probes (removed before delivery); PS 2023 is used only for test fixtures/open checks, never at runtime.
- **Docs**: [README.md](README.md) (中文) · [README_JP.md](README_JP.md) (日本語) · [USER_GUIDE.md](USER_GUIDE.md) (detailed guide, Chinese) · [VALIDATION_REPORT.md](VALIDATION_REPORT.md) · [PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md) · [OPTIMIZATION_ROUNDS.md](OPTIMIZATION_ROUNDS.md) · [CHANGELOG.md](CHANGELOG.md) · [LICENSE_AUDIT.md](LICENSE_AUDIT.md) · [PUBLISHING_CHECKLIST.md](PUBLISHING_CHECKLIST.md) · [AGENTS.md](AGENTS.md) · [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) · [NOTICE](NOTICE) · [LICENSE](LICENSE).

---

## 🤝 Contributing & repository rules

- Issues and PRs are welcome: read **[AGENTS.md](AGENTS.md)** first — it requires **checking git changes and remote state (issues/PRs/behind/ahead/tags/releases) at the start of every round**, and defines the project structure, development/verification workflow, licensing/privacy red lines and release process.
- **`commit`/`push` may be done as needed**; **creating/moving/deleting tags or creating/updating a Release requires the repository owner's confirmation**.
- No GPL/AGPL or unauthorized assets/code; third-party references must update [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [LICENSE_AUDIT.md](LICENSE_AUDIT.md).
- Never commit real PSD/texture/model samples, screenshots containing user assets, local paths/usernames/credentials/contact info; screenshots may only use self-drawn synthetic test assets (see [docs/assets/README.md](docs/assets/README.md)).
- This project follows the **VRChatCN-Kipfel** community rules: it does not contain or distribute any VRChat model/texture files; please respect the original user agreements of Kipfel and other creators.

---

## ⚖️ License & credits

- **Project**: **MIT License** ([LICENSE](LICENSE)); use, modify, distribute and commercial use are welcome — keep the copyright and license notice.
- **Third-party references** (format/field/algorithm behavior only; **no source copied, not bundled, no runtime dependency**): psd-tools (MIT), ag-psd (MIT), Paint.NET PSD Plugin (MIT + portions BSD-3-Clause), PhotoCraft (MIT OR Apache-2.0), the Adobe PSD format specification. Full copyright and license texts: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) and [NOTICE](NOTICE).
- **Documentation assets**: everything in `docs/assets/` is original SVG / self-captured synthetic test imagery (see [docs/assets/README.md](docs/assets/README.md)); no real PSD/texture/model samples or screenshots are included.
- **Trademarks & disclaimer**: Adobe, Photoshop and PSD are trademarks of Adobe Inc.; Unity is a trademark of Unity Technologies; VRChat is a trademark of VRChat Inc.; Paint.NET, PhotoCraft and others belong to their respective owners. This is an independent community open-source tool — **not affiliated with, sponsored or endorsed by** those companies/projects. Software is provided "AS IS"; keep originals and backups of important PSD files.
- **Community**: one of the open-source tools maintained by the [VRChatCN-Kipfel](https://github.com/VRChatCN-Kipfel) community. Thanks to all creators and open-source authors.

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b> · <a href="README_JP.md">日本語</a>
</p>

<div align="center">

**Building better tools for Kipfel cats and more creators 🐾**

`MIT · Unity 2022.3 LTS+ · Editor-only · Zero runtime deps · Made with care`

</div>
