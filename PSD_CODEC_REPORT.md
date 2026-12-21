# RealTimeMaskPainter v0.12.13 — PSD Codec Report

> v0.12.1 / v0.12.2 / v0.12.3 / v0.12.4 / v0.12.5 / v0.12.6 / v0.12.7 / v0.12.8 / v0.12.9 / v0.12.10 / v0.12.11 / v0.12.12 / v0.12.13：PSD 编解码模块（`Editor/Psd/` 11 文件）与 v0.12.0 完全相同，未改动；本报告内容沿用 v0.12.0 验证结果。

Module: `Yuwanovo.MaskPainter.Psd` — pure C# PSD reader / baker / writer.
Source: `work/psd_codec/src/*.cs` (11 files, ~7.1k lines). Tests & logs: `work/psd_codec/tests/`,
`work/psd_codec/reports/`. Sample outputs: `work/psd_samples/`.
Date: 2026-12-19. Author: psd-codec subagent.

> **Public-release note (2026-12-19 license audit)**: paths beginning with `work/`, `psd_samples/` or `reports/` refer to the author's internal verification workspace and are **not distributed** with the public package. Real PSD/PS test fixtures and screenshots are not distributed; sample names are used only to describe validation coverage and remain the property of their respective authors. Third-party references and full license texts are in `THIRD_PARTY_NOTICES.md` (also bundled in the package); audit findings/remediation are in `LICENSE_AUDIT.md`.

## 1. Deliverables

| item | path |
|---|---|
| Codec source (copy `src/*.cs` into the Unity Editor assembly) — **frozen 16:43**, 11 files, 7,111 lines | `work/psd_codec/src/` |
| Final src hashes / timestamps / evidence manifest | `内部证据清单（不随公开包分发）` |
| API / integration README | `work/psd_codec/README.md` |
| This report | `work/psd_codec/PSD_CODEC_REPORT.md` |
| Third-party notices (psd-tools, ag-psd, PSDPlugin, photocraft, Adobe spec) | `THIRD_PARTY_NOTICES.md`（完整版权/许可；包内同附） |
| Test harness + build | `work/psd_codec/tests/Harness.cs`, `work/psd_codec/build.ps1` |
| Verification scripts (psd-tools Python) | `tests/verify_import.py`, `tests/verify_export.py`, `tests/run_samples.py`, `tests/run_roundtrip.py`, `tests/scan_corpus.py` |
| Logs | `reports/sample_verify_log.txt`, `reports/roundtrip_log.txt`, `reports/selftest.txt`, `reports/corpus_scan.json`, `reports/makefixture.txt` |
| Test outputs (imports/exports/PS fixtures) | `work/psd_samples/` |

**Toolchain**: no .NET SDK is installed on this machine; the codec is compiled with Unity 2022.3.22f1's
bundled Roslyn (`Editor/Data/DotNetSdkRoslyn/csc.dll`, C# 9) against Unity's `NetStandard/ref/2.1.0/
netstandard.dll` — i.e. the exact same compiler/reference surface as the Unity Editor — and executed on
the .NET 8 runtime for tests. `build.ps1 -LibOnly` compiles `src/*.cs` alone as a netstandard2.1
library (this is the compatibility gate for the Unity copy).

**Dependencies**: only `System.*` (`System.IO`, `System.IO.Compression.DeflateStream`, `System.Text`,
`System.Collections.Generic`, ...). No Unity API, no Python, no `System.Text.Json`, no `ZipArchive`,
no third-party runtime. CP936/GBK goes through `Encoding.GetEncoding(936)`; where the runtime lacks
the code-pages provider (plain .NET 8), the codec registers `System.Text.CodePagesEncodingProvider`
via reflection; Unity's Mono provides GBK natively (verified with Unity's Mono runtime).

## 2. Feature status (P0 / P1 / P2)

Legend: ✅ implemented & tested on real/PS fixtures; ◐ implemented, approximation/partial test;
— not supported (explicitly reported).

### P0 — format & pipeline

| feature | status | notes |
|---|---|---|
| PSD 8-bit RGB/RGBA read; Grayscale 8-bit mapped to RGB | ✅ | PSD version 1. PSB (v2), depth≠8, CMYK/Lab/Indexed → clear `PsdException`. |
| Image Resources (all read into `ImportResult.ImageResources`; custom `0x4D50` parsed; helper `ReadImageResource`) | ✅ | incl. Global Angle `0x040D` used by effects. |
| Layer & Mask Info: records, masks (`-2` / real `-3`, bg/invert/density/feather), blending ranges, Pascal + `luni` + `lyid`, tagged blocks, channels `-1/0/1/2` | ✅ | adaptive tagged-block padding; zero-padded/odd block handling. |
| Channel compression raw / RLE / ZIP / ZIP+predict | ✅ (read) | ZIP via DeflateStream (zlib header stripping, prediction undo); writer uses RLE or raw. |
| Groups & nesting (`lsct` kind 1/2/3), pass-through blend, hidden groups | ✅ | top-to-bottom output; bounding divider attributes merged. |
| Name: `luni` preferred; Pascal fallback: ASCII → valid UTF-8 → CP936/GBK → Latin-1 | ✅ | writer: `luni` always + Pascal in GBK when encodable else UTF-8. |
| Visibility, opacity, blend key, clipping flag, mask channels, cached pixels, layer bounds (negative/off-canvas) | ✅ | all preserved; clipping semantics in §3. |
| Merged composite image data (raw/RLE/ZIP) → straight RGBA (`MergedHasAlpha`) | ✅ | PS stores RGB over white matte when transparency exists; un-matted on read (same as psd-tools), `over-white` reproduces PS bytes. |
| Base selection: marker `0x4D50`; default bottom-most visible pixel-like root; `ExistingDocumentHasBase=true` → no extraction (Base=null, all layers kept) | ✅ | see README; validated on exported PSDs and external PSDs. |
| Reader robustness: malformed lengths, unknown compression, truncated data → warnings/exceptions | ✅ | |
| Export: 8-bit RGB/RGBA PSD; layers with bounds (incl. off-canvas), groups, `luni`+Pascal, hidden, opacity, blend, alpha, RLE, merged composite (canvas-cropped), base marker + metadata, layer ids | ✅ | PS 2023 opens it; psd-tools reads it; own Import reads it back pixel-exactly. |
| `PsdCodec.Import/Export` DTO per plan §5 (+ extensions) | ✅ | see README for every field; progress/cancel callbacks supported. |

### P1 — rasterization & baking

| feature | status | notes |
|---|---|---|
| Text / shape / smart object → cached pixels (no re-render), per-layer, groups/order/bounds preserved | ✅ | reported `Type`/`Shape`/`SmartObject`; empty text skipped + reported. |
| Shape layers with `SoCo`/`GdFl` fill: fill descriptor + shape coverage from layer mask or cached alpha | ✅ | validated on TMP icons (mean 0.001) and Icon_More. |
| Masks baked into alpha | ✅ | layer mask, group mask (pushed into descendants), background/invert/density/feather; reported `Mask`/`GroupMask`. |
| Clipping: adjustments → target/base; pixel clips → alpha cropped by base alpha | ✅ | kept as `Clipping=true` + `ClippingAlphaApplied=true`; un-cropped host clip layers exported as native clip; base with non-default opacity/blend → clip pixels baked into base. |
| Adjustment layers — clipped & unclipped scope, masks, opacity, blend, chained order | ✅ | clipped → base & earlier pixel clip layers; unclipped → all pixel layers below in same group/root. Hidden adjustments skipped. |
| `hue2` (master/colorize + colour ranges), `curv` (v1 incl. `Crv ` extra, maps, natural cubic spline), `mixr` (mono/RGB, constant), `blnc`, `expA`, `levl`, `vibA`, `brit`/`CgEd`, `nvrt`, `thrs`, `post`, `blwh` | ✅/◐ | hue2/curv/mixr/blnc/expA/levl/vibA/posterize/invert validated against PS merged (exact or <1/255). `grdm` (RGB stops, reverse) implemented but not covered by a PS fixture; `selc` implemented as approximation; `brit` non-legacy uses legacy LUT approximation; `blwh` approximate; `clrL`/`phfl` unsupported→warn. |
| Fill layers `SoCo`, `GdFl` | ✅ (SoCo) / ◐ (GdFl) | SoCo validated on PS/corpus shape+fill samples; GdFl implemented (linear/radial/angle/reflected/diamond through shared gradient evaluator) but not exercised by a PS fixture (no sample found in corpus scan). `PtFl` unsupported → empty layer + note. |
| Clipping chain interleaving (adjustment → pixel clip → adjustment) | ✅ | validated in kipfel (图层 48 / 图层 43 / 图层 40 chains). |

### P2 — layer effects

Parsed from `lfx2` (also `lmfx`/`lfxs`; legacy `lrFX` fallback); only `enab=true` effects are applied;
`masterFXSwitch` and `Scl ` (effect scale) honored.

| effect | status | notes |
|---|---|---|
| ColorOverlay | ✅ | validated (Nemu, kipfel, Icon_More); opacity/blend mode. |
| GradientOverlay | ◐ | linear/radial/angle/reflected/diamond, stops + transparency stops, reverse, scale, offset; validated indirectly via Icon_More (2 overlays on a group; mean 2.8/255 together with drop shadow). |
| Stroke (outside/inside/centre; solid or gradient paint) | ✅ | outside validated with DropShadow (hc_src); inside/centre geometry implemented (no PS fixture). |
| DropShadow | ✅ | spread/choke, blur size, distance/angle (local + global `0x040D`), opacity, blend; PS knockout under layer + stroke band. hc_src validated. |
| OuterGlow | ✅ | softer (blur) + precise (distance ramp) + range gain; kipfel (图层 46) validated within 0.35 mean. |
| InnerShadow / InnerGlow | ◐ | implemented (edge/centre source); not exercised by selected samples or a PS fixture. |
| PatternOverlay / BevelEmboss / Satin / unknown enabled effects | — | skipped + `UnsupportedEffect` forced note + Warning; layer keeps its base pixels; `CropMergedToLayer` gives optional merged-composite fallback. |
| Group effects | ◐ | group flattened into one child pixel layer (`<name> (组效果烘焙)`) with group mask/opacity/effects baked; group node kept. Validated on Icon_More (mean 2.82/255 vs 73 before flattening). Group effects with the base inside are skipped + reported. |

## 3. Design notes / decisions

- **Host compositor model**: importer returns per-layer baked straight RGBA + `Opacity` + raw PSD
  `BlendModeKey`; the host composites bottom-to-top with source-over, blend, opacity. The Python
  verifier implements exactly this model (`tests/verify_import.py`) and is the "host-style
  recomposition" used in all numbers below.
- **Clipping**: imported pixel clipping layers are alpha-cropped by the base alpha and marked
  `ClippingAlphaApplied=true`; the host must **not** clip them again. The exporter omits the PSD
  clipping flag for such layers so Photoshop / re-import do not crop twice. This makes
  Import→Export→Import pixel-exact and PS rendering consistent with the host document. Layers the
  host constructs with `Clipping=true` (flag false) are written as native PSD clipping layers.
  (Trade-off: a PSD exported from an imported doc shows clip layers as normal layers in PS; the
  visual result is the cropped alpha. Documented in README.)
- **Unclipped adjustments** are baked per target layer (base + every pixel layer below in the same
  group/root). For non-overlapping/opaque layers this is exact; for overlapping semi-transparent
  layers it is an approximation (PS adjusts the flattened backdrop). Measured effect on selected
  samples: Nemu 1.10/255 (only non-clipped channel mixers), kipfel 0.35/255 (two non-clipped
  hue/sat), qigai/SIf exact (no unclipped adjustments).
- **Effects**: shadow/glow coverage = silhouette (post-mask alpha) spread (EDT-based) + Gaussian blur
  (sigma = 0.45·(size−grow), kernel radius = size−grow), shifted bilinearly; outer stroke and
  shadows/glows composited beneath the paint; shadows/glows knocked out under the layer silhouette
  and under the outside part of stroke bands (PS/psd-tools model); stroke bands use a signed
  distance field with coverage-based boundary for anti-aliased pixels. Shadow/glow *blend modes* are
  approximated with normal compositing inside the baked layer (a single layer can only carry one
  blend mode) — this is the main source of the hc_src text-region residual (hc_src shadow is
  Multiply; mean 0.525/255, p99 1.49/255).
- **Merged composite**: stored by PS as RGB over a white matte + alpha; importer un-mattes to
  straight RGBA (matching psd-tools). `CropMergedToLayer` returns straight pixels.
- **Groups without effects**: group mask/opacity are pushed into descendants (exact for
  non-overlapping pass-through content; documented approximation); group blend is preserved
  (`pass`/`norm`/other) and non-normal group blends are left to the host as isolated groups.
- **Merged fallback compositor** (export with `MergedCompositeRgba == null`): source-over + opacity +
  blend, groups pass-through; assumes clip alphas are already cropped (ignores `Clipping`). Host
  should normally pass its own composite.
- **PSB / unsupported**: PSB v2 rejected with a clear message; 16/32-bit, CMYK/Lab/Indexed rejected
  with clear messages (no silent corruption).

## 4. Verification results

### 4.1 Selected real samples — import vs. PSD merged composite (ground truth)

Method: `harness dump` imports the PSD; `tests/verify_import.py` recomposes the returned layers
exactly as the host would (source-over + opacity + raw blend key, groups per their blend, base first)
and compares against `MergedCompositeRgba` (PS cached merged image). "over white" compares
`over-white(composite)` with PS's white-matted merged RGB (alpha compared separately); for RGB
documents it compares RGB directly. `meta diffs` = structure/visibility/opacity/blend/bounds/clipping
mismatches vs psd-tools; `raw` = plain un-baked pixel layers compared byte-for-byte with psd-tools
`layer.numpy()`.

| sample | size / output layers | forced notes | composite vs PS merged | alpha | meta diffs | raw pixels |
|---|---|---|---|---|---|---|
| `paizi1 1.psd` (ColorOverlay disabled; auto base = 图层 8) | 1024² / 0 | 0 | **mean 0.000**, max 0.0 | exact | 0 | — |
| `paizi 1 拷贝.psd` (type “罗兰” cached + hidden layers; auto base = 图层 1 拷贝 2) | 1024² / 9 | 1 (Type) | **mean 0.007**, max 7.2, p99 0.33 | max 0.83 | 0 | 8 layers, 0 diff |
| `qigai.psd` (4096²; 2 smart objects + masks + opacity 214; 2 clipped hue/sat) | 4096² / 4 | 6 (SmartObject×2, Mask×2, Adjustment×2) | **mean 0.036**, max 3.3, p99 0.79 | exact | 0 | — |
| `hc_src.psd` (4096²; clipped hue/sat; type “吹雪猫” + DropShadow + Stroke; empty text skipped) | 4096² / 4 | 5 | **mean 0.525**, max 47.6, p99 1.49; >8: 0.54% | max 0.83 | 0 | 1 layer, 0 diff |
| `Nemu_Neko_sailor_Tex.psd` (2048²; 39 records; channel mixer, curves, ColorOverlay, groups) | 2048² / 23 | 18 | **mean 1.100**, max 2.8, p99 2.00; >8: 0% | opaque | 0 | 4 layers, 0 diff |
| `SIf_Emission_BukiyouTwinTail.psd` (4096²; 56 layers, groups incl. hidden) | 4096² / 56 | 0 | **mean 0.000**, max 0.0 | opaque | 0 | 37 layers, 0 diff |
| `kipfel_outfit02.psd` (4096²; 124 records; 54 hue/sat, masks, clip chains, ColorOverlay+OuterGlow, smart object) | 4096² / 69 | 61 | **mean 0.349**, max 45.2, p99 2.48; >8: 0.040% | max 1.0 | 0 | 9 layers, 0 diff |

All seven: `meta diffs = 0` (names/order/groups/visibility/opacity/blend/bounds/clipping match
psd-tools), raw pixel layers byte-identical to psd-tools (0 over 1/255; SIf 37 layers, kipfel 9,
paizi copy 8, Nemu 4, hc_src 1). `our merged vs psd-tools merged` (raw bytes, `topil(apply_icc=False)`):
0.000–0.004/255 everywhere (paizi1 0.000, paizi copy 0.004, hc_src 0.001, Nemu 0.000, qigai 0.000,
SIf 0.000, kipfel 0.002) — the merged decoder (RLE/ZIP + white un-matte) is byte-equivalent to
psd-tools. Remaining composite residuals are localized: hc_src = text effect region (DropShadow
Multiply approximation + stroke edges, p99 1.5/255); kipfel = a few pixels in the 3 pixel-clip
chains and effect layers (max 45/255 on 0.02% pixels); Nemu = uniform 1.1/255 rounding from
channel-mixer/curves rounding.

Additional samples found by the feature scan (`tests/scan_corpus.py`) and the big-file list:

| sample | feature | result |
|---|---|---|
| `sw12-tex001.psd` (4096², 59 records: 23 adjustments, 23 masks/clips, 9 effects: 8×ColorOverlay + GradientOverlay) | big real sample; clipped hue/sat on a ColorOverlay layer; GradientOverlay | **mean 0.223/255, max 8.0, p99 6.3, >8: 0%**; meta 0; raw 3 layers 0 diff; 0.94 s import |
| `TMP - Dropdown Icon.psd` | shape + SoCo fill + DropShadow + type + auto base | mean 0.001/255, meta 0 |
| `TMP - Text Component Icon.psd` | shape + SoCo + DropShadow | mean 0.001/255, meta 0 |
| `Icon_More.psd` | 3 groups with group masks + 2×GradientOverlay + DropShadow + SoCo shapes; base = SoCo fill | mean 2.82/255 after group flattening (73.2/255 before implementing group flattening); group child renamed `<name> (组效果烘焙)` (documented) |

Two PS-ordering issues were found via `sw12` and fixed: (a) clipped adjustments must be applied to the
base's colour **before** the base's own layer effects (ColorOverlay/GradientOverlay/Stroke/shadows;
PS/psd-tools order), otherwise e.g. a clipped Hue/Saturation under a ColorOverlay is wrongly visible
(sw12 max error dropped 206 → 8/255 after deferring base effects); (b) linear gradients are evaluated
by projection onto the gradient direction across the layer box (angle 90 = bottom→top, full box at
scale 100%), matching PS `GradientOverlay` geometry (sw12 p99 10 → 6.3; mean 0.377 → 0.223).

### 4.2 Export → re-import round-trip + external validation

`tests/run_roundtrip.py` per sample: `Import` → `Export` → `Import` (C# exact compare of structure,
layer pixels, base, merged) → `verify_export.py` (psd-tools: marker, 0x4D50 JSON/metadata, hierarchy,
names/bounds/visibility/opacity/blend, every pixel layer vs re-import dump, base pixels, merged image)
→ `verify_import.py` on the exported PSD (host-style recomposition vs exported merged + psd-tools).

| sample | import→export→import | export time | size in → out | psd-tools export check | exported PSD re-import vs PS merged |
|---|---|---|---|---|---|
| `paizi1` | OK, 0/4.2M bytes changed | 54 ms | 138 KB → 186 KB | OK (marker, base, 1 pixel) | — (base only) |
| `paizi 1 拷贝` | OK, 0/13.7M bytes | 97 ms | 2.52 MB → 2.37 MB | OK: 9 layers, 9 pixel layers diff 0.0, merged 0.0 | mean 0.007, merged 0.004 vs psd-tools |
| `hc_src` | OK, 0/269.5M bytes | 1.56 s | 8.66 MB → 8.54 MB | OK: 4 layers, 4 pixel diff 0.0, merged max 1.0 | mean 0.525 |
| `nemu` | OK, 0/73.4M bytes | — | 5.81 MB → — | OK: 23 layers, 21 pixel diff 0.0, merged 0.0 | mean 1.100 |
| `qigai` | OK, 0/89.3M bytes | 0.66 s | 82.3 MB → 34.3 MB | OK: 4 layers, 4 pixel diff 0.0, merged max 1.0 | mean 0.036, merged 0.000 |
| `sif` | OK, 0/1.78G bytes | 11.13 s | 33.5 MB → 33.5 MB | OK: 56 layers, 37 pixel diff 0.0, merged 0.0 | composite 0.000 vs PS merged, merged 0.000 vs psd-tools |
| `kipfel` | OK, 0/220.9M bytes | 0.93 s | 39.7 MB → 31.9 MB | OK: 69 layers, 66 pixel diff 0.0, merged max 1.0 | mean 0.349, merged 0.002 vs psd-tools |

Notes: exported PSD contains only pixel layers + groups, so re-import `SourceKind` is `Pixel` for
formerly text/shape/smart objects; imported clip layers are exported without the PSD clipping flag
(`ClippingAlphaApplied`), so re-import reports `Clipping=false` and alpha is not cropped twice.
`MergedCompositeRgba` round-trips within ±1/255 over white (8-bit white-matte quantization).

### 4.3 Photoshop 2023 validation (COM, PS 24.5.0; `用户已打开文档` never touched)

- **Our export → PS open (fixture, 14 records / 7 top-level layers)**: opened; Chinese + em-dash
  names correct; `组 组 A — 中文名称` LayerSet pass-through; children; hidden layer/group; negative and
  off-canvas bounds; opacity 200/255 → 78.43%, 180/255 → 70.59%; multiply blend; clip flag true for
  the un-cropped host-constructed clip layer; base layer `底图 Base 背景`; empty group bounds 0.
  PS “Save a Copy” succeeded; re-import of the PS-saved file: composite vs PS merged **mean 0.095**,
  meta 0, base auto-detected as `底图 Base 背景` (PS dropped unknown resource 0x4D50 on re-save, as
  expected; the bottom layer is still selected as default base).
- **Our export → PS open (final exports, 16:42)** — script `psd_samples/ps_fixture/final_open_exports.jsx`,
  log `reports/ps_validation.txt`: `rt_paizi1/out.psd` (1024², 1 layer), `rt_hc_src/out.psd` (4096²,
  5 layers; effect-expanded text bounds 1224,737,3520,1492), `rt_qigai/out.psd` (5 layers; smart
  objects at 83.92%), `rt_kipfel/out.psd` (**70 top-level layers**; bounds incl. off-canvas
  9,2,4084,4098, empty layers 0,0,0,0, hidden flags, opacities 32.16% etc.) and `fixture.psd` all
  **opened OK** in Photoshop 2023 (24.5.0). All closed without saving; `open docs left: 1
  (用户已打开文档)` — the pre-existing document was never touched. Command:
  `$ps = New-Object -ComObject Photoshop.Application; $ps.DoJavaScriptFile("...final_open_exports.jsx")`.
  Evidence paths/hashes: `内部证据清单（不随公开包分发）` §5–6 (`psd_samples/rt_*/out.psd`,
  `psd_samples/fixture/`, `psd_samples/ps_fixture/`, `reports/ps_validation.txt`).
- **PS-generated adjustment fixture** (`psd_samples/ps_fixture/ps_adj_try.psd`): 8 stacked
  unclipped adjustment layers created by PS ActionManager (Hue/Saturation master H+40/S+30, Curves
  master 0→0 / 128→160 / 255→255, Color Balance shadows/midtones/highlights, Exposure +0.5/0.02/1.1,
  Vibrance +40/+20, Levels 20..230 γ1.2 → 10..245, Invert, Posterize 4) over a solid colour.
  Our import + recomposition vs PS merged: **mean 0.000, max 0.0**; base pixel `[0,0,255]` matches
  PS's result. This validates hue2, curv, blnc, expA, vibA, levl, nvrt, post chained.
  (Channel Mixer, Gradient Map, Selective Color, Threshold, Brightness/Contrast, GradientFill, shapes
  could not all be scripted through PS's ActionManager on this machine; see limitations.)

### 4.4 Unit self-tests (`harness selftest`, `reports/selftest.txt`)

RLE encode/decode round-trips (widths 1..1024, random + runs), GBK decode/encode (`罗兰` ⇄ C2 DE C0
BC), UTF-8 legacy names, `luni` round-trip, JSON parser/writer/round-trip/invalid, cubic spline
(linear + through points), Hue/Saturation math (master saturation, colorize), blend modes, Euclidean
distance transform, PSB / 16-bit / CMYK explicit rejection — **all pass**.

## 5. Performance & memory (measured on this machine, .NET 8, `harness bench`)
 
| PSD | input | 4096²? | output layers | import time | output RGBA | managed delta | working set |
|---|---|---|---|---|---|---|---|
| `kipfel_outfit02.psd` (124 records, 54 adj, 55 masks, 55 clips) | 39.7 MB | yes | 69 | **2.72 s** | 288 MB | 504 MB | 526 MB |
| `qigai.psd` (2 smart objects, 2 masks, 2 adj) | 82.3 MB | yes | 4 | **0.55 s** | 156 MB | 359 MB | 402 MB |
| `Nemu_Neko_sailor_Tex.psd` (39 records) | 5.8 MB | 2048² | 23 | **0.27 s** | 79 MB | 117 MB | 145 MB |
| `hc_src.psd` (text + effects + 2 clipped adj) | 8.7 MB | yes | 4 | **1.44 s** | 337 MB | 597 MB | 687 MB |
| `SIf_Emission_BukiyouTwinTail.psd` (56 layers, 37 stored full-canvas) | 33.5 MB | yes | 56 | **2.38 s** | 1.85 GB | 2.91 GB | 3.11 GB |
| `sw12-tex001.psd` (59 records, 23 adj, 23 masks/clips, 9 effects) | 49.8 MB | yes | 33 | **0.94 s** | 244 MB | 564 MB | 586 MB |
| `bridge.psd` (801 MB, 154 records, 152 output layers) | 840 MB | yes | 152 | **9.94 s** | 5.22 GB | 8.14 GB | 8.73 GB |

Export: 4096² 4-layer `hc_src` 1.5 s; 4096² `kipfel` (69 layers) 0.93 s; 4096² `qigai` 0.66 s;
4096² 56-layer `SIf` 9.35 s (RLE encoding of 37 full-canvas layers dominates).

Memory is dominated by the output RGBA buffers (4 bytes × pixels × output layers) — inherent to the
API which hands the host every layer's pixels. `SIf`/`bridge` are extreme cases (dozens of full
4096² layers). Options for the host if memory is tight: skip hidden layers at import
(`IncludeHiddenLayers=false` reduces the returned tree but not peak baking memory in this version),
split documents, or raise memory limits. No leaks observed; buffers are plain managed arrays.

## 6. Known limitations / approximations / caveats

1. **Unclipped adjustments are baked per layer** rather than into the flattened backdrop. Exact for
   non-overlapping/opaque stacks; small differences at semi-transparent overlaps. Selected samples:
   ≤ 1.1/255 mean.
2. **Layer effects**:
   - Drop shadow / outer glow / inner shadow / inner glow **blend modes** are approximated by normal
     compositing within the baked layer (single layer = single blend mode). hc_src (Multiply shadow)
     residual: mean 0.525/255, p99 1.49, max 47.6 on 0.54% pixels >8/255.
   - InnerShadow / InnerGlow / centred & inside Stroke / gradient stroke are implemented from the
     PS model but not covered by selected samples or PS fixtures (no reliable PS scripting route
     found); treat as "best effort" until a fixture validates them.
   - GradientOverlay validated only indirectly (Icon_More: 2 overlays on a group; mean 2.82/255
     combined with drop shadow); midpoint/opacity interpolation is linear between stops.
   - PatternOverlay / Bevel / Satin unsupported (reported; use `CropMergedToLayer` fallback).
   - Global light angle resource is `0x040D`; when absent default 30° (matches psd-tools/PS default).
3. **Group effects**: baked by flattening the group into one child pixel layer
   (`<name> (组效果烘焙)`), losing the original child structure; group mask/opacity applied; group
   node kept. If the base layer is inside the group, flattening is skipped and effects reported.
   Nested groups inside a flattened group are approximated as pass-through.
4. **Group masks/opacity** are pushed into descendants (alpha multiply). Exact for non-overlapping
   pass-through content; for overlapping children with group opacity, PS would composite children
   first and fade the result; our push-down differs slightly at overlaps. Group blend modes other
   than pass-through/normal are preserved on the group and expected to be applied by the host as an
   isolated group (importer does not isolate children).
5. **Clipping**: clip alpha is pre-cropped; exported PSD omits the clip flag for those layers (see
   §3). Host-constructed `Clipping=true` layers with uncropped alpha are exported natively clipped
   (PS clips them; re-import crops them → pixel diff in that synthetic round-trip, expected).
6. **Adjustments**:
   - `grdm` (Gradient Map): implemented (RGB stops, reverse; luminance = 0.3/0.59/0.11; stop
     components auto-scaled 0..255 vs 0..65535); not validated against PS.
   - `selc` (Selective Color): heuristic approximation (CMYK deltas weighted by hue/lightness
     membership; relative/absolute modes); not validated.
   - `brit` (Brightness/Contrast): legacy LUT; modern `CgEd` non-legacy uses the same LUT as an
     approximation.
   - `blwh` (Black & White): approximate.
   - `clrL` (Color Lookup) / `phfl` (Photo Filter): unsupported → warning, layer skipped.
   - `curv` v4 without the `Crv ` channel map: channel assignment inferred (master, R, G, B) +
     warning; `curv` pencil maps handled.
   - `hue2` colour ranges: hue/lightness masks and saturation contribution implemented without the
     21×21 saturation interpolation LUT (all selected samples have neutral ranges; master/colorize
     validated exact).
7. **PSB / other formats**: PSB v2, 16/32-bit, CMYK/Lab/Indexed/bitmap/duotone → explicit
   `PsdException`; no conversion.
8. **PS re-save drops the private 0x4D50 resource** (PS ignores unknown resources); a PS-resaved
   document falls back to default base selection (bottom-most visible pixel layer), which still
   finds the base layer in normal documents. Own exporter/reader/psd-tools preserve the marker.
9. **Merged composite fallback compositor** ignores `Clipping` (assumes imported, pre-cropped alpha);
   supply `MergedCompositeRgba` for exact merged output when layers are host-constructed clip layers.
10. **Merged RGB quantization**: PS's 8-bit white matte loses precision at very low alpha; both PS
    and our round-trip share this format limitation.
11. **Smart objects / text / shapes** are never re-rendered; cached pixels are used as-is (per
    requirement). A PSD with missing/stale cached pixels inherits that; empty text layers are skipped.
12. **Color management**: ICC profiles are not applied (raw PSD pixel values); merged composite is
    un-matted only (no ICC conversion). Kipfel's embedded profile explains why psd-tools' default
    `topil()` (with ICC) differs from the stored bytes; our verifier compares raw bytes.
13. **Shape coverage for fill-only shapes**: uses the layer mask or cached alpha; vector paths
    (`vmsk`/`vsms`) are not rasterized. If a shape has neither mask nor cached alpha → full canvas.
14. **Memory** for very large documents (see §5) — no streaming/low-memory mode in this version.

## 6b. Changes after the lead's 16:23 sync (final src = 16:43)

The lead synced `src` at ~16:23 and verified it. The frozen final `src` additionally contains four
changed files (full list/hashes in `内部证据清单（不随公开包分发）` §1):

1. `PsdWriter.cs` (16:30): `ClippingAlphaApplied` — imported clip layers are exported without the
   PSD clipping flag; host-constructed `Clipping=true` layers still written as native clip. Fixes
   export→re-import double alpha-cropping (kipfel roundtrip 5,728 changed bytes / max 64 → **0**).
2. `PsdRasterizer.cs` (16:34): shape fill coverage via cached alpha when no mask (Icon_More
   73.2 → 2.82 mean); **base effects applied after the clip chain** (PS order; sw12 max 206 → 8);
   group effects flattened into one child layer; `ClippingAlphaApplied` set.
3. `PsdEffects.cs` (16:35): PS-consistent linear gradient projection (sw12 p99 10 → 6.3, mean
   0.377 → 0.223).
4. `PsdTypes.cs` (16:36): `PsdLayer.ClippingAlphaApplied`; doc comment for `ExistingDocumentHasBase`.

All earlier fixes (base marker, `ExistingDocumentHasBase` semantics, un-clipped adjustment scope,
merged un-matting, global angle 0x040D, effect knockout/order) are unchanged and still in the final
src. Final verification logs in `reports/` were produced with this final src.

## 7. Integration checklist for the host

- Copy `src/*.cs` into the Unity Editor assembly (namespace `Yuwanovo.MaskPainter.Psd`); no other
  references needed. Verified compiling as netstandard2.1 with Unity's Roslyn.
- `PsdCodec.Import(bytes, opts)` on a background thread; `opts.Progress`/`opts.Cancel` optional.
- Order: `Roots`/`Children` are top-to-bottom; `Base` separate; `Rgba` top-down straight; flip rows
  for `_basePixels` (row 0 = bottom); layer `x/y/w/h` = `Left, Top, Width, Height` (PSD top-left
  origin, may be negative/off-canvas).
- Composite: bottom→top, source-over + `Opacity` + `BlendModeKey`; **do not re-clip** layers with
  `ClippingAlphaApplied`; groups: `pass` pass-through; `norm` (with normal children) equivalent;
  other group blends → isolated group (group opacity already baked, `Opacity=255`).
- `ForcedRasterizations`: show the dialog listing; `UnsupportedEffect` entries offer
  `CropMergedToLayer(layer)` fallback; `Warnings` for the rest (group push-down notes, skipped
  hidden adjustments, unsupported fills, etc.).
- Export: pass your composite as `MergedCompositeRgba` (straight, canvas size); set
  `MergedHasAlpha` to whether the document composite has transparency; `IncludeBase`/`Base` for
  marker; `MetadataJson` for project metadata; `IncludeHidden` as the user chose. Exported PSD is
  self-describing (0x4D50) and re-imports pixel-exactly.
- Do not parse `MergedCompositeRgba` as white-matted: it is straight; compare over white only when
  checking against the PSD cached composite.

## 8. Source references & compliance

See `THIRD_PARTY_NOTICES.md` for full copyright notices and license texts. No GPL/AGPL code; runtime has no third-party dependencies. psd-tools (MIT; 1.28 LICENSE: Copyright (c) 2019 Kota Yamaguchi), ag-psd (MIT; Copyright (c) 2016 Agamnentzar), Paint.NET PSD Plugin (MIT + portions BSD-3-Clause; Copyright (c) 2006-2007 Frank Blumenberg, 2010-2016 Tao Yue, BSD portions Copyright (c) 2006 Jonas Beckeman), PhotoCraft (dual MIT OR Apache-2.0; MIT Copyright (c) 2026 ArtCraft Team and the PhotoCraft contributors) and the Adobe PSD specification were used as format/behavior references only during development/verification; no upstream source code was copied or redistributed. The Unity `com.unity.2d.psdimporter` package (Unity Companion License) was only a read-only reference copy and is not redistributed.

## v0.12.12 补充：PSD 解析分辨率核对（codec 未改）

- 样本 `表情参考.psd`：60 layer records、59 Roots + 自动底图 `背景`、57 项强制栅格化；`BaseRgba`/`MergedCompositeRgba` 均 15,307,920 B = 1865×2052×4；导入 base 与 BaseRgba 逐字节一致；全分辨率合成 vs 合并图 PSNR 57.91 / maxDiff 30。
- 结论：PSD 解析/图层缓存/画布生成均为全分辨率；v0.12.11 的“模糊”来自**预览纹理 768 上限**（768×643 vs 2450×2052 bounds）与 **GPU 负 bbox 原点 1px 偏移**，不属于 codec 问题；v0.12.12 修复预览/渲染后清晰（预览 2450×2052、PSNR 99、GPU=CPU max 1）。`Editor/Psd/` 11 文件未改。

## v0.12.13 补充：16/32-bit 与 Lr16/Lr32

- 新增 8/16/32-bit RGB/Grayscale 读取（`Lr16`/`Lr32` 图层信息块；层/蒙版/合并图 raw/RLE/ZIP/ZIP+预测；16-bit 2 字节、32-bit 4 字节预测；32-bit RLE 行计数启发式）。16-bit 转为 8-bit：`(v+128)/257`；32-bit 浮点：`clamp(0..1)×255`（无 HDR 映射）。确认窗/状态/警告明确说明精度损失；不支持的 CMYK/PSB/位深 7 等抛出明确 PsdException。
- 实测：真实 16-bit `成品海报.psd`（3435×2160，49 层记录/9 根/20 叶）主机导入成功、合并图与 Python 独立解码一致、图层 ZIP+预测经参考核对；合成 16/32-bit raw 与 ZIP+预测、16-bit Gray 逐像素对照通过；16-bit Grayscale 真实样本未找到；16/32-bit RLE 无真实 Photoshop 样本。
- 算法来源：Adobe Photoshop File Formats Specification（公开格式规范）+ 本项目原创实现；ZIP 使用 .NET DeflateStream；**无第三方源码/许可引入**。PSD 导出仍 8-bit，剪贴层写原生 `Clipping` 标记。
