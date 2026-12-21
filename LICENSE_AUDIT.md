# 开源许可证审核报告 — RealTimeMaskPainter v0.12.13

- 审核日期：2026-12-19 ~ 2026-12-21（v0.12.0 交付前/后复核；v0.12.1 增量复核见 §10；v0.12.2 增量复核见 §11；v0.12.3 增量复核见 §13；v0.12.4 增量复核见 §14；v0.12.5 增量复核见 §15；v0.12.6 增量复核见 §16；v0.12.7 增量复核见 §17；v0.12.8 增量复核见 §18；v0.12.9 增量复核见 §19；v0.12.10 增量复核见 §20；v0.12.11 增量复核见 §21；v0.12.12 增量复核见 §22；v0.12.13 增量复核见 §23）
- 审核对象：`<plugin-repo>`（源码+文档）、`<delivery-package>/`、`RealTimeMaskPainter_v0.12.13.unitypackage`、`RealTimeMaskPainter_v0.12.13.zip`、开发期参考素材/工作区（`<internal-workspace>/`，不随包分发）
- 审核范围：第三方代码/算法/文档参考的许可证与归属；交付包中第三方代码/素材/二进制；GPL/AGPL 等 copyleft 风险；文档/截图/测试样例的版权与隐私；MIT/BSD/Apache 义务履行（版权声明、许可文本随附、NOTICE、商标）。
- 结论：**可开源发布（低残余风险）**。未发现 GPL/AGPL 或未声明第三方代码；审核发现并已整改：交付包截图含第三方/用户美术、许可声明不完整/个别版权信息不准确、文档含本机绝对路径与内部证据、unitypackage 未随附 MIT 许可文本。整改后公开包仅含原创代码 + 文档 + 许可声明（无样例/截图/参考源码）。**v0.12.1 增量复核（§10）、v0.12.2 增量复核（§11）、v0.12.3 增量复核（§13）、v0.12.4 增量复核（§14）、v0.12.5 增量复核（§15）、v0.12.6 增量复核（§16）、v0.12.7 增量复核（§17）、v0.12.8 增量复核（§18）、v0.12.9 增量复核（§19）、v0.12.10 增量复核（§20）、v0.12.11 增量复核（§21）、v0.12.12 增量复核（§22）与 v0.12.13 增量复核（§23）：仅修改本项目原创代码与文档，未新增第三方代码/素材/依赖；PSD codec 本轮扩展 16/32-bit（原创实现，来源为 Adobe 公开格式规范）；验证截图不随公开包分发（v0.12.1 为自绘图案，v0.12.2~v0.12.13 为真实窗口实拍，仅内部证据）；结论维持“可开源发布（低残余风险）”。** 本报告为工程合规审核，不构成法律意见；商业/高风险发布建议由律师复核。

---

## 1. 审核方法

1. **交付物清单**：dist 目录、zip 条目、unitypackage 条目（解包检查 `pathname`）；按扩展名/类型检查是否含 `.dll/.py/.psd/.png/.jpg/.exe/.so/字体/第三方源码` 等。
2. **源码扫描**：对 `Editor/` 全部 `.cs/.shader/.asmdef` 扫描 `Copyright/GPL/AGPL/Apache/BSD/psd-tools/ag-psd/PsdPlugin/PhotoshopFile/photocraft/stackoverflow/codeproject/codeplex/URLs` 与本地绝对路径；人工复核命中项。
3. **相似性抽查**：提取 `Psd/*.cs` + `MaskBlend.cs` 的字符串字面量，与本地参考源码（`PsdPlugin` 46 个 C# 文件、psd-tools 60 个 Python 文件）做精确匹配；人工抽查关键文件结构与注释（`PsdBlend/PsdReader/PsdWriter/PsdAdjustments/PsdEffects/PsdRasterizer`、`MaskSelection`）。
4. **许可证核实**：读取本机参考包内 LICENSE/Third Party Notices 与 GitHub 官方仓库元数据/原始 LICENSE 文件（核对版权人、许可类型、双许可、NOTICE 要求）。
5. **文档/素材扫描**：扫描插件文档与归档中的本机绝对路径、用户名、邮箱、真实样例/用户素材名、用户文档名 等；逐张检查公开包截图内容。
6. **工作区风险**：区分“随包分发内容”与“开发期参考/测试素材/用户工程”；对可能误提交到 GitHub 的内容给出排除清单。

---

## 2. 组件与许可证清单（事实核对）

| 组件/来源 | 实际许可证与版权（已核实） | 使用方式 | 是否随包分发 | 归属/合规状态 |
|---|---|---|---|---|
| **RealTimeMaskPainter 本项目** | **MIT**；Copyright (c) 2026 RealTimeMaskPainter contributors | 原创代码 | 是（源码+unitypackage） | `LICENSE` + 包内 `Editor/LICENSE.md` + `NOTICE` + `THIRD_PARTY_NOTICES.md` |
| **psd-tools 1.28**（GitHub `psd-tools/psd-tools`；PyPI 1.28.0） | **MIT**；1.28.0 LICENSE：`Copyright (c) 2019 Kota Yamaguchi`；元数据作者：Mikhail Korobov、Kota Yamaguchi | 仅开发期参考格式/字段/算法行为（Python），并用于独立验证；**未复制源码**；运行时不依赖 | 否 | 完整 MIT 文本+版权已写入 `THIRD_PARTY_NOTICES.md` §2.1 |
| **ag-psd**（GitHub `Agamnentzar/ag-psd`） | **MIT**；`Copyright (c) 2016 Agamnentzar`；其 LICENSE 附注：仓库图片/笔刷不在 MIT 范围；`src/psdReader.ts` 的 CMYK→RGB 系数来自 pdf.js（Apache-2.0） | 仅文档/README 字段语义参考；**未使用其源码/图片/笔刷/pdf.js 代码**；本插件不支持 CMYK | 否 | 完整 MIT 文本+附注写入 `THIRD_PARTY_NOTICES.md` §2.2 |
| **Paint.NET PSD Plugin / PhotoshopFile**（`PsdPlugin/PsdPlugin`，经 Unity `com.unity.2d.psdimporter` 内嵌只读副本） | **MIT**（Copyright (c) 2006-2007 Frank Blumenberg；2010-2016 Tao Yue）**+ 部分 BSD-3-Clause**（Copyright (c) 2006 Jonas Beckeman；来自 Yet Another PSD Parser） | 仅字段布局/tagged block padding/RLE 行布局/行为观察；**未复制 C# 源码** | 否（仅参考的 Unity 包不随包分发） | 完整 MIT + BSD-3 文本/版权写入 `THIRD_PARTY_NOTICES.md` §2.3 |
| **Unity `com.unity.2d.psdimporter`**（整体） | **Unity Companion License**；Copyright © 2020 Unity Technologies ApS | 只读参考其内嵌 PsdPlugin；**未复制/未分发其代码**；本插件只调用 Unity Editor 标准 API | 否 | 已在通知中明确说明；不触发 Unity Companion License 再分发义务 |
| **PhotoCraft**（GitHub `storytold/photocraft`，tag `v0.24.2`） | **MIT OR Apache-2.0 双许可**（仓库含 `LICENSE-MIT` + `LICENSE-APACHE`；GitHub API 元数据默认显示 Apache-2.0）；MIT 版权：`Copyright (c) 2026 ArtCraft Team and the PhotoCraft contributors` | 仅参考 `crates/io/src/adjust_map.rs` 调整块字段布局；选区边界抗锯齿“思路”（`MaskSelection.cs` 注释）；**未复制源码** | 否 | 完整 MIT 文本+双许可说明写入 `THIRD_PARTY_NOTICES.md` §2.4；更正了早期通知中的“MIT / storytold”表述 |
| **Adobe Photoshop File Formats Specification** | 公开格式规范（Adobe 版权；仅引用格式事实） | 格式文档 | 否 | 归属+商标声明见 §2.5 / §6 |
| **HUD 采样器**（`HardwareSampler.cs`） | 原创纯 C#；无第三方代码；P/Invoke `pdh/kernel32/dxgi` | 运行时代码 | 是（本项目原创） | 已在 `THIRD_PARTY_NOTICES.md` §3 说明；无第三方义务 |
| **开发/测试工具**：psd-tools、NumPy(BSD-3)、SciPy(BSD-3)、Pillow(HPND)、aggdraw、Adobe Photoshop 2023、Unity 2022.3 / Unity MCP、typeperf | 各自许可/商业软件 | 仅开发期验证/夹具 | 否 | 列表见 `THIRD_PARTY_NOTICES.md` §4；不随包分发 |
| **真实 PSD/贴图/模型/用户素材**（含 `用户已打开文档` 等） | 版权归各自作者/用户；无再分发许可 | 仅本机测试 | **否**（且整改后公开包不含含其内容的截图） | 见 §3、§5；样例名仅出现在验证数据中并附声明 |
| **自制测试图**（`test_image_*` 等） | 本项目自制 | 开发期测试 | 否 | 可安全用于公开测试素材（如需） |

**参考核实来源**
- psd-tools：https://psd-tools.readthedocs.io/en/stable/contributing.html （"The license is MIT"）；本机 1.28.0 `dist-info/licenses/LICENSE`、`METADATA`。
- ag-psd：本机 `work/research/ag_psd_LICENSE`（MIT，Copyright 2016 Agamnentzar + 附注）；仓库 https://github.com/Agamnentzar/ag-psd 。
- PsdPlugin：本机 `com.unity.2d.psdimporter` 的 `Third Party Notices.md`（MIT + BSD-3 全文）与 `LICENSE.md`（Unity Companion License）。
- PhotoCraft：GitHub API `https://api.github.com/repos/storytold/photocraft`（license: Apache-2.0）；tag v0.24.2 目录含 `LICENSE-MIT`（Copyright 2026 ArtCraft Team and the PhotoCraft contributors）与 `LICENSE-APACHE`；官网说明 MIT/Apache-2.0 双许可。
- Adobe 规范：https://www.adobe.com/devnet-apps/photoshop/fileformatashtml/ 。

---

## 3. 审核发现与整改（按风险）

| # | 发现 | 风险 | 整改（本次已完成） | 状态 |
|---|---|---|---|---|
| R1 | **公开包 `screenshots/` 12 张实拍含用户/第三方美术**：左侧贴图缩略图（Kipfel/2222 等用户贴图）、画布上的真实贴图/模型 UV、真实 PSD 图层名；部分截图含本机路径（`<internal-workspace>/...`） | **高（版权/隐私）**：公开分发可能被视为再分发用户/第三方美术素材与本地信息 | 从公开 dist/zip 移除全部截图；内部证据保留在 `work/`（不随包分发）；文档改为“内部实拍、不随公开包分发”；建议公开截图仅用自制素材重拍 | ✅ 已整改 |
| R2 | **许可声明不完整/个别信息不准确**：① `THIRD_PARTY_NOTICES.md` 未覆盖 `MaskSelection.cs` 的 PhotoCraft 参考，且未列完整 MIT/BSD 文本；② 子代理通知把 psd-tools 版权写成“2014–2024 Mikhail Korobov”（1.28 LICENSE 实为 2019 Kota Yamaguchi）；③ PsdPlugin 只写 MIT，漏 BSD-3 归属（Jonas Beckeman）；④ PhotoCraft 写成“MIT / storytold”，实际 **MIT OR Apache-2.0**、版权 2026 ArtCraft Team；⑤ 未说明 Unity `psdimporter` 参考属 Unity Companion License | **中（许可义务/准确性）** | 重写 `THIRD_PARTY_NOTICES.md`：逐项准确版权/许可证 + 完整 MIT 文本（psd-tools/ag-psd/PsdPlugin/PhotoCraft）+ BSD-3 全文 + ag-psd/pdf.js 附注 + Unity Companion 说明 + 开发工具/样例声明 + 商标；新增 `NOTICE` | ✅ 已整改 |
| R3 | **unitypackage 未随附 LICENSE/第三方声明**（MIT 要求副本包含版权与许可声明；包内代码注释引用了 `THIRD_PARTY_NOTICES.md` 但包内无该文件） | **中（MIT 合规）** | 将 `LICENSE.md`、`THIRD_PARTY_NOTICES.md` 加入 `Assets/Editor/RealTimeMaskPainter/` 并重新导出 unitypackage；包内自包含许可与声明 | ✅ 已整改 |
| R4 | **文档含本机绝对路径/内部证据**：`VALIDATION_REPORT.md`（`<user-project-path>`、`<internal-workspace>/...`）、`PSD_CODEC_FINAL_MANIFEST.md`（`<local-unity-path>`、`用户已打开文档`、PS 夹具脚本绝对路径）、`archive/` 旧验证（`<user-project-path>`、`Kipfel` 等） | **中（隐私/内部信息）** | 公开文档脱敏（`<local-unity-project>`/`<internal-work>`/`用户已打开文档`）；`PSD_CODEC_FINAL_MANIFEST.md` 与 `archive/` 移出公开包（保留内部）；README 文档索引更新 | ✅ 已整改 |
| R5 | **工作区含参考源码副本与第三方/用户素材**（`work/research/`：psd-tools/numpy/scipy/Pillow、Unity PsdImporter（Unity Companion License）、ag-psd 文档；`work/psd_codec/psd_samples/` 真实样例、PS 夹具；`work/tmp_ps/hc_src.psd`；`work/v012_test/` 测试图与导出；用户工程 `Assets` 贴图/PSD） | **高（若误提交到 GitHub）**：可能把 GPL/Unity/第三方素材/用户资产带入公开仓库 | ① 审核确认 dist/zip/unitypackage **不含**任何上述内容；② 新增 `PUBLISHING_CHECKLIST.md` + `.gitignore` 模板，明确只发布 `Editor/` + 文档/许可；③ 内部证据统一保留在 `work/` 不发布 | ✅ 已整改（发布时按清单执行） |
| R6 | **文档/指标中出现真实样例文件名**（Nemu、kipfel、qigai、hc_src、SIf、paizi、sw12 等） | **低（元信息；无内容分发）** | 在 `THIRD_PARTY_NOTICES.md`、`README.md`、`VALIDATION_REPORT.md`、`PSD_CODEC_REPORT.md` 增加声明：样例版权归原作者、未分发内容、名称仅用于说明验证覆盖；未使用其商标背书 | ✅ 已缓解 |
| R7 | **GPL/AGPL 风险**：是否出现/引入 GPL 代码或依赖（如 ImageMagick/GIMP/GPL PSD 库） | **低** | 源码扫描无 GPL/AGPL 标识；无 GPL 依赖；未引入 ImageMagick/GIMP；PSD 编解码原创；`THIRD_PARTY_NOTICES.md` 明确无 GPL | ✅ 通过 |
| R8 | **代码相似性/衍生风险**：PSD 模块参考 MIT 项目，是否逐行复制？ | **低–中（若被认定衍生，需 MIT/BSD 归属）** | 见 §4 证据：与 PsdPlugin 无共享字符串字面量；与 psd-tools 仅 19 个 PSD 格式键（公开格式事实）；无第三方版权头；仅少量归属注释；已有完整 MIT/BSD 归属与文本；建议保留开发记录与 NOTICE | ✅ 通过（残余风险低） |
| R9 | **商标/背书风险**：文档使用 Photoshop/PSD/Unity/Paint.NET/PhotoCraft 名称 | **低** | 新增商标与免责声明（非关联、未获背书）；不使用其 Logo/图标/素材 | ✅ 已整改 |
| R10 | **旧归档文档含本机路径/素材名** | **低–中** | `archive/` 移出公开包（仅内部归档）；README 注明历史文档不随公开包分发 | ✅ 已整改 |
| R11 | **示例/测试夹具许可不明**（PS 生成夹具、真实 PSD） | **中（若分发）** | 全部保留在 `work/` 内部，不随包分发；公开包只含自制/自写内容 | ✅ 已整改 |

---

## 4. 源码原创性/相似性核查证据

- **交付源码**：43 个代码文件（41 `.cs` + 1 `.shader` + 1 `.asmdef`）；无 `.dll/.so/.py/.psd/图片/字体`；无第三方版权头/许可头；无本地路径（`[A-Za-z]:\`、用户名、邮箱、URL 命中 0）。
- **第三方名称命中**（人工复核）：仅归属注释——`MaskSelection.cs`（PhotoCraft 抗锯齿思路）、`PsdAdjustments/PsdBlend/PsdEffects/PsdReader/PsdWriter`（psd-tools 参考/约定）；无 `PsdPlugin/ag-psd/PhotoshopFile` 代码引用。
- **字符串字面量精确匹配扫描**（`Psd/*.cs` + `MaskBlend.cs`；单行 ≥8 字符）：
  - 对比 `PsdPlugin`（46 个 C# 文件）：共享 **0** 条；
  - 对比 `psd-tools`（60 个 Python 文件）：共享 **19** 条，均为 PSD 公开格式键/字段名（如 `gradientFillMulti`、`innerShadowMulti`、`dropShadowMulti`、`solidFillMulti`、`masterFXSwitch`、`layerConceals`、`frameFXMulti`、`patternFill`、`difference`、`saturation`、`greenFloat`、`luminosity`、`tintColor`、`blueFloat`、`useLegacy`、`exclusion`、`redFloat`、`vibrance`、`multiply`）——属格式事实，非创作性代码；
  - 宽泛多行正则曾命中 29 条 C# `public const string` 声明片段（混合模式常量名如 `Multiply/Screen/Overlay/...`、`PassThrough/Dissolve`），为 Photoshop/PSD 标准混合模式名与 C# 常规写法，不构成受保护的表达；未发现复制的方法体/注释/错误消息。
- **人工抽查**：`PsdBlend.cs` 为公开 PDF/W3C 混合公式的独立 C# 实现；`PsdBinary/PsdReader/PsdWriter` 使用自定义 `ByteReader/ByteWriter` 与自有结构；`PsdAdjustments/PsdEffects/PsdRasterizer` 为 C# 独立实现并带归属注释；`MaskSelection.ApplyWandAntialias` 为简单的 1px 外侧覆盖度逻辑（参考思路，非复制）；`HardwareSampler.cs` 为原创 P/Invoke 实现（无外部代码/URL）。
- **结论**：未发现复制 GPL 或未声明第三方代码；若任何算法被认定为受 MIT/BSD 参考启发的衍生，当前已履行版权声明+许可文本随附（含包内）；无 copyleft 扩散。**残余风险低**；无法保证与参考项目“绝对零相似”（算法/格式本身趋同），但已保留来源、归属与审核记录。

---

## 5. 交付包内容审计（整改后）

| 交付物 | 内容 | 第三方代码/素材/二进制 | 许可/声明 | 结果 |
|---|---|---|---|---|
| `RealTimeMaskPainter_v0.12.2.unitypackage` | `Assets/Editor/RealTimeMaskPainter/`：43 代码文件 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`（共 45 文件 + `.meta`；包内 48 个 pathname 条目 = 45 文件 + 3 目录） | **无**（无 PSD/图片/字体/DLL/参考源码） | 包内自包含 | ✅ |
| `RealTimeMaskPainter_v0.12.2.zip` | `Editor/`（45 文件）、公开文档（README/CHANGELOG/VALIDATION/OPTIMIZATION/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST/.gitignore）、unitypackage、SHA256SUMS | **无**（无截图/归档/内部 manifest/样例） | 根目录 + 包内 | ✅ |
| `<plugin-repo>` | 同步源码（`Editor/` 45 文件）+ 公开文档 + `.gitignore`；历史归档/内部证据清单已移至内部 | 无样例/参考源码 | 根目录 + 包内 | 可直接作为公开仓库 |
| `<internal-workspace>` | 开发期参考副本、真实样例、PS 夹具、用户工程截图、内部日志/探针、历史归档、截图、内部证据清单 | **有**（不发布） | 不适用 | 禁止提交到公开仓库（见 `PUBLISHING_CHECKLIST.md`） |

---

## 6. GitHub 开源发布建议（重点）

1. **只发布插件源码与文档**，不要发布整个 Unity 工程或 `work/` 目录：
   - 推荐仓库结构：`LICENSE`、`NOTICE`、`THIRD_PARTY_NOTICES.md`、`LICENSE_AUDIT.md`、`PUBLISHING_CHECKLIST.md`、`README.md`、`CHANGELOG.md`、`VALIDATION_REPORT.md`、`PSD_CODEC_REPORT.md`、`Editor/`（含 `Psd/`、`Shaders/`、`LICENSE.md`、`THIRD_PARTY_NOTICES.md`、`.meta` 可选）、`Tests/`（仅自制/自写、无第三方素材）、可选自制截图。
   - **不要提交**：`work/`、`psd_samples/`、`v012_test/`、真实 PSD/贴图/模型、用户工程 `Assets/`、含第三方/用户美术的截图、`MaskPainterProjects/`、`Library/`、`Temp/`、`research/`（含 psd-tools/Unity PsdImporter 等参考源码）、PS 夹具与生成文件。使用仓库根 `.gitignore` 模板（见 `PUBLISHING_CHECKLIST.md`）并核对 `git status`/`git ls-files`。
2. **GitHub 许可证识别**：根 `LICENSE` 使用标准 MIT 全文（已提供）；`THIRD_PARTY_NOTICES.md`/`NOTICE` 放根目录；GitHub 将识别为 MIT。不要把 `THIRD_PARTY_NOTICES` 误当作主许可证；不要在仓库中混入 GPL 文件（否则 GitHub 可能显示冲突/未知许可）。
3. **发布包/Release**：Release 附件（unitypackage/zip）应包含 `LICENSE`/`NOTICE`/`THIRD_PARTY_NOTICES.md`（已内置到 unitypackage 与 zip）；保持 `SHA256SUMS`。
4. **第三方引用**：保留 `THIRD_PARTY_NOTICES.md` 的完整版权/许可文本；若未来复制任何 MIT/BSD/Apache 代码，必须在文件头/通知中补充具体来源、版权与变更声明（Apache-2.0 还需 NOTICE）；不要从 GPL/AGPL 项目（ImageMagick/GIMP 等）复制代码。
5. **素材与商标**：测试样例（Nemu/Kipfel/paizi 等）与用户工程素材**不要**进仓库/Release/截图；公开截图请用自制测试素材；保留商标声明（Adobe/Photoshop/PSD、Unity、Paint.NET、PhotoCraft 等）。
6. **贡献与流程**：可加 `CONTRIBUTING.md`（要求原创/兼容 MIT，不接受 GPL 代码）、Issue/PR 模板、`SECURITY.md`；可选 DCO (`Signed-off-by`) 或 CLA；CI 可加许可证扫描（`reuse`/`licensee`/`scancode`，可选）与构建自检。
7. **本机环境**：不要提交 `<user-home>`、`<internal-path>`、`<user-project-path>`、用户文档名 等本机/个人信息（本次公开文档已脱敏；发布前再 grep 一遍）。
8. **若使用 GitHub 托管 unitypackage 二进制**：Git LFS 可选；二进制内已含许可文本；Release 同时附源码 zip 与 SHA256。

---

## 7. 残余风险与限制

- **PSD 算法参考关系**：PSD 编解码为原创 C#，但格式/行为参考了 MIT/BSD/双许可项目；已保留归属与许可文本。若权利人认为某些实现构成衍生，MIT/BSD 义务已履行（版权+许可文本+NOTICE）；无 GPL 扩散风险。**建议保留开发期设计/参考记录**以备说明。
- **PhotoCraft 双许可**：仅参考思路/字段布局、未复制代码；按 MIT 选项归属。若未来复制其代码，需遵守 MIT 或 Apache-2.0（Apache 需 NOTICE/变更说明）。
- **ag-psd/pdf.js**：未使用其代码/图片/笔刷；若未来引入其 CMYK 系数（Apache-2.0），需补充 Apache-2.0 许可与 NOTICE。
- **测试样例名称**：公开文档保留样例文件名用于说明验证覆盖（无内容分发）；如希望更保守可改为匿名代号（Sample A–G），并在内部保留映射。
- **截图**：公开包已移除；若后续补充截图，务必使用自制测试素材并检查无本机路径/第三方美术/用户名。
- **法律意见**：本审核为工程侧合规检查，不构成法律意见；商业发布/高风险场景建议由律师复核。许可证文本以官方仓库/本机包原文为准（日期 2026-12-19）。
- **参考副本未随包**：`work/` 中的 psd-tools/PsdPlugin/ag-psd/Unity PsdImporter/真实样例/PS 夹具仍保留在本机；只要不提交到公开仓库/不分发即无再分发义务。发布前按 `PUBLISHING_CHECKLIST.md` 执行并复查。

---

## 8. 审核结论

- **通过**：无 GPL/AGPL、无未声明第三方代码/二进制/素材随包；参考项目均为 MIT / BSD-3 / MIT OR Apache-2.0；归属与许可文本已完整、准确并随包分发；公开包不含第三方/用户素材、参考源码、本机路径或内部证据。
- **已完成整改**：R1 截图移除、R2 声明重写与完整许可文本、R3 unitypackage 内置许可、R4 文档脱敏与内部证据移出、R5 发布清单+.gitignore、R6/R9 声明与商标、R10/R11 归档/夹具内部化。
- **发布前动作**：按 `PUBLISHING_CHECKLIST.md` 核对仓库文件；最终校验值以 `<delivery-root>/SHA256SUMS.txt` 为准（v0.12.0 见 §9，v0.12.1 见 §10，v0.12.2 见 §11）；如未来新增参考/依赖/素材，先更新本报告与 `THIRD_PARTY_NOTICES.md`。

---

## 9. v0.12.0 整改后交付校验（2026-12-19，最终）

- **源码零改动**：`Editor/Psd/*.cs` 11 文件 SHA-256 与冻结清单一致（`work/psd_codec` 内部清单，不发布）；除新增包内许可文件外，43 个代码/Shader/asmdef 文件未改。
- **unitypackage**：276,820 bytes；SHA-256 `05CB1E8BB60228DC370D27AA8B5C15547E5C703D3ADA1414994806F322D2145A`；48 个 pathname 条目 = 43 代码 + `LICENSE.md` + 最终脱敏版 `THIRD_PARTY_NOTICES.md` + 3 目录；无 `.psd/.png/.dll/.py`。
- **公开 zip**：仅含 `Editor/`（45 文件）、公开文档（10 个 `.md` + `.gitignore`）、unitypackage、`SHA256SUMS.txt`；**不含**截图/归档/内部证据清单/真实样例/参考源码；zip SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`。
- **文档扫描**：公开文档无本机绝对路径/用户名/邮箱/`用户文档名`；真实样例名称保留但已附“不随包分发/版权归原作者”声明；`PUBLISHING_CHECKLIST.md` 中的 grep 模式为检查指引，不含实际敏感值。
- **公开包内容检查**：无图片/PSD/字体/DLL/参考源码；无 GPL/AGPL 文本/代码；无未声明第三方二进制。
- **内部证据**：`archive/`、`PSD_CODEC_FINAL_MANIFEST.md`、旧 `THIRD_PARTY_NOTICES_PSD.md`、12 张验证截图、真实样例/PS 夹具/参考副本均位于 `<internal-workspace>/`（不发布）。
- **残余风险**：同 §7（PSD 算法参考关系、PhotoCraft 双许可、样例名、法律意见）；**低**。

*审核人：DeepSeek 工程审核（自动化扫描 + 人工复核）；日期：2026-12-19。*

---

## 10. v0.12.1 增量复核与交付校验（2026-12-19）

### 10.1 变更范围与许可结论

- **改动文件（12 个，全部为本项目原创）**：`RealTimeMaskPainterWindow.Transform.cs`、`RealTimeMaskPainterWindow.ColorLayers.cs`、`RealTimeMaskPainterWindow.RealtimePreview.cs`、`RealTimeMaskPainterWindow.ImageImport.cs`、`RealTimeMaskPainterWindow.Tools.cs`、`RealTimeMaskPainterWindow.Undo.cs`、`RealTimeMaskPainterWindow.cs`、`RealTimeMaskPainterWindow.ProjectIO.cs`、`MaskDocumentCore.cs`、`MaskGpuCompositor.cs`、`MaskGpuIntegration.cs`、`Shaders/MaskPainterCompose.shader`；另同步文档/版本号并重打包。`MaskPainterSelfTest.cs`/`MaskPainterV012SelfTest.cs` 未改（重跑 PASS）。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`Psd/` 内所有代码、`HardwareSampler.cs` 等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：变换感知合成、多图层变换、图片入选中层、钢笔命中/闭合手势均为本项目原创实现（W3C/PS 混合公式沿用既有 `MaskBlend`/shader 公式，无新参考来源）；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.1 新验证截图（`v0121_final_multi/image/pen.png`）使用本项目自绘合成测试图案（条纹/圆环/渐变/色带），**无用户/第三方美术、无本机路径/用户名/真实样例名**；按既定政策仍**不随公开包分发**（仅内部证据）。公开包仍不含任何截图/样例/参考源码。
- **文档脱敏**：`README.md`/`CHANGELOG.md`/`VALIDATION_REPORT.md`/`OPTIMIZATION_ROUNDS.md`/`LICENSE_AUDIT.md` 已按 v0.12.1 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 10.2 交付校验（2026-12-19 打包后）

- **unitypackage**：`RealTimeMaskPainter_v0.12.1.unitypackage` — **284,214 bytes**；SHA-256 `B33E5E81C90EA7E66A5AD20C8352409304F1BDAB819A7F3B37D0E171E89A367F`；解包检查：**48 个 pathname 条目 = 45 文件 + 3 目录**（43 代码 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/.txt/样例/截图`；45 个 asset 与 `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），包内许可与根许可文本一致。
- **公开 zip**：`RealTimeMaskPainter_v0.12.1.zip` — **57 条目**：`Editor/`（45 文件，无 `.meta`）+ 公开文档 10 个（README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST）+ `.gitignore` + `RealTimeMaskPainter_v0.12.1.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.1/`（`Editor/` 45 文件 + `.meta`、10 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理**：`Assets/Editor/MaskPainterDev/`、`Assets/MaskPainter/`、`MaskPainterProjects/`、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、`MaskPainter.v012.*` EditorPrefs（4 项含本机测试目录）已清理；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存；用户已打开的 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致。

### 10.3 GitHub 发布前脱敏补充（2026-12-19 20:00 +08:00，推送前）

- 上传前文件级敏感扫描发现 `PUBLISHING_CHECKLIST.md` 的“不要提交”清单与 grep 示例中含本机用户名、主机名前缀、个人工程文件名与工作区绝对路径字样（仅作为检查示例，**无凭证/密钥/邮箱**）。已将该 4 处替换为通用占位符与通用模式（`<本机用户名>`、`<本机主机名>`、`<个人工程文件名>`、`[A-Za-z]:[\\/]`），复扫后本机身份类命中为 0。
- 因该文件位于公开 zip：重新生成 `RealTimeMaskPainter_v0.12.1.zip`（仍 **57 条目**、结构不变；仅 `PUBLISHING_CHECKLIST.md` 与本 `LICENSE_AUDIT.md` 两文件变化）。`RealTimeMaskPainter_v0.12.1.unitypackage` 未变（SHA-256 仍 `B33E5E81C90EA7E66A5AD20C8352409304F1BDAB819A7F3B37D0E171E89A367F`）；新 zip 大小与 SHA-256 见 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，故不内嵌 zip 自身哈希）。
- 其余文档未改；真实样例代号/内部相对路径引用仍按前文声明处理（仅说明验证覆盖、不随包分发）；无凭证/私钥/本机绝对路径/用户名/邮箱进入公开包或 git 历史。

---

## 11. v0.12.2 增量复核与交付校验（2026-12-19）

### 11.1 变更范围与许可结论

- **改动文件（7 个，全部为本项目原创）**：`MaskPainterBrush.cs`、`RealTimeMaskPainterWindow.ColorLayers.cs`、`RealTimeMaskPainterWindow.cs`、`RealTimeMaskPainterWindow.RealtimePreview.cs`、`RealTimeMaskPainterWindow.Tools.cs`、`Shaders/MaskPainterCompose.shader`、`RealTimeMaskPainterWindow.ProjectIO.cs`（仅版本号 `0.12.2`）；另同步文档/版本注释并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskSelection.cs` 等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：画笔连续插值/查表/快路径、增量预览、GPU 整数像素映射、钢笔锚点拉手柄/路径段拖动、贴图底图强制重读均为本项目原创实现（source-over、W3C/PS 混合公式、贝塞尔公式沿用既有实现/公开数学）；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.2 真实窗口实拍（`v0122_brush_real_mouse.png`、`v0122_pen_real_*.png`、`v0122_base_ui.png`、`v0122_pen_before.png`）含用户工程贴图/UI 文字/本机界面；按既定政策**仅内部证据、不随公开包分发**；公开包仍不含任何截图/样例/参考源码。`v0122_pen_before/real_*` 画布内容为自绘路径，但窗口侧栏含用户贴图缩略图，同样不发布。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT 已按 v0.12.2 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 11.2 交付校验（打包后填写）

- **unitypackage**：`RealTimeMaskPainter_v0.12.2.unitypackage` — **290,814 bytes**；SHA-256 `324E34FEA64A5A01EE141EFC4D40DB77BC99FF83668BA40E89CE2841D2593C9B`；解包检查：**48 个 pathname 条目 = 45 文件 + 3 目录**（43 代码 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/.txt/样例/截图`；45 个 asset 与 `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），源码与 dist `Editor/` 0 差异。
- **公开 zip**：`RealTimeMaskPainter_v0.12.2.zip` — **57 条目**：`Editor/`（45 文件，无 `.meta`）+ 公开文档 10 个 + `.gitignore` + `RealTimeMaskPainter_v0.12.2.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.2/`（`Editor/` 45 文件 + `.meta`、10 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（全部 v0.12.2 探针/演示菜单）、`Assets/MaskPainter/`（旧自检残留）、测试产生的 autosave、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、`MaskPainter.v012.*` EditorPrefs 已清理；用户原有 `MaskPainterProjects/Autosave/autosave_9079566dd8f2_1.mpmask`（及 `.bak`）已从测试前备份恢复为原始 828,101 B（SHA-256 `9518A9DABBBAA5B571922D4B323BF961A2508BEC47C90806254AE7D4E710751E`）；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存（标题 `*`）；插件窗口已关闭；用户 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致。

---

## 12. AGENTS.md、v0.12.2 GitHub 发布与同步（2026-12-19 21:20 +08:00）

- **AGENTS.md**：仓库根目录与最新 Release zip 根目录加入 `AGENTS.md`（仓库/自动化代理规范）：要求每轮操作前验证远端状态（issue/PR/是否落后/ahead/tag/Release）、项目结构、技术约束、开发/验证流程、许可/隐私红线（真实样例/截图/凭证/本机路径禁令）、发布与校验流程；`README.md`/`PUBLISHING_CHECKLIST.md` 文档索引与本审核同步；AGENTS.md 内禁用示例改为不含具体盘符/用户目录字样的通用描述。
- **v0.12.2 交付复核**：`unitypackage` 未变（290,814 bytes；SHA-256 `324E34FEA64A5A01EE141EFC4D40DB77BC99FF83668BA40E89CE2841D2593C9B`）；公开 zip 因加入 `AGENTS.md` 由 57 条目变为 **58 条目**（其余结构不变：`Editor/` 45 文件无 `.meta` + 公开文档 10 个 + `AGENTS.md` + `.gitignore` + unitypackage），重新生成 zip 并更新 `SHA256SUMS.txt`；新 zip 大小与 SHA-256 见 `<delivery-root>/SHA256SUMS.txt`（本审核位于 zip 内，不内嵌 zip 自身哈希）。
- **GitHub 状态**：`VRChatCN-Kipfel/RealTimeMaskPainter` 仓库提交更新至 v0.12.2（含 AGENTS.md、v0.12.2 代码/文档与本审核）；`v0.12.2` tag/Release 指向该提交，附件为 `v0.12.2.unitypackage`、新 zip、`SHA256SUMS.txt`；`v0.12.1` 作为历史 Release 保留（其 zip 为 57 条目、不含 AGENTS.md；自 v0.12.2 起 AGENTS.md 随仓库与 Release zip）。GitHub 提交身份 `author.login=committer.login=TsumireNyaOfficial`；仓库本地 `origin/main` 跟踪、`origin/HEAD` 指向 `origin/main`、工作区干净；`git fetch --prune --tags` 后核对无 behind/ahead；open issue/PR 均为 0。
- **敏感扫描**：对仓库目录、git 历史、v0.12.2 zip（解包）、unitypackage（解包）、dist 重新扫描：凭证/私钥/密码/Token/邮箱/本机绝对路径/用户名/主机名/个人工程名等真实敏感命中 **0**；仅 GitHub noreply 提交邮箱、说明性样例文件名与相对内部工作区引用（按 §10.2/§10.3 声明处理）。历史为线性提交（v0.12.1 根提交 + v0.12.2 提交），无旧敏感历史需改写。

---

## 13. v0.12.3 增量复核与交付校验（2026-12-20）

### 13.1 变更范围与许可结论

- **改动文件（11 个，全部为本项目原创）**：`MaskDocumentCore.cs`、`MaskGpuIntegration.cs`、`MaskPainterPsdBridge.cs`、`RealTimeMaskPainterWindow.ColorLayers.cs`、`RealTimeMaskPainterWindow.cs`、`RealTimeMaskPainterWindow.ImageImport.cs`、`RealTimeMaskPainterWindow.ProjectIO.cs`、`RealTimeMaskPainterWindow.RealtimePreview.cs`、`RealTimeMaskPainterWindow.SelectionTools.cs`、`RealTimeMaskPainterWindow.Tools.cs`、`RealTimeMaskPainterWindow.UX.cs`；另同步文档/版本注释并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskSelection.cs`、`MaskPainterBrush.cs`、`Shaders/MaskPainterCompose.shader` 等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：默认底图层（`isBaseLayer`/`_baseIsLayer`）、旧工程迁移（`FinalizeLoadedBaseAndLayers`/`BaseMatchesTexture`）、参考像素（`ReferenceCanvasPixels`/`TryGetReferencePixel`）、底图去重合成、图片新建/替换、工程字段与缓存均为本项目原创实现（沿用既有 source-over/混合公式与公开数学）；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.3 真实窗口实拍（`v0123_ui_legacy_migrated.png`、`v0123_ui_painted_base_layer.png`、`v0123_ui_after_altz_undo.png`）含用户工程贴图/UI 文字/内部路径；按既定政策**仅内部证据、不随公开包分发**；公开包仍不含任何截图/样例/参考源码。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md 已按 v0.12.3 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 13.2 交付校验（打包后填写）

- **unitypackage**：`RealTimeMaskPainter_v0.12.3.unitypackage` — **296,887 bytes**；SHA-256 `6DF2501B816DF23F8E41592972622525C47168F2E6622C761824C981F2E77ED1`；解包检查：**48 个 pathname 条目 = 45 文件 + 3 目录**（43 代码 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；45 个 asset 与 dist `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），源码与 dist `Editor/` 0 差异。
- **公开 zip**：`RealTimeMaskPainter_v0.12.3.zip` — **58 条目**：`Editor/`（45 文件，无 `.meta`）+ 公开文档 11 个（README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md）+ `.gitignore` + `RealTimeMaskPainter_v0.12.3.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；zip 大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌 zip 自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.3/`（`Editor/` 45 文件 + `.meta`、11 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（全部 v0.12.3 探针/演示菜单）、`Assets/MaskPainter/Masks`（旧自检空目录）、测试产生的 autosave、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、探针临时 `EditorPrefs` 已清理；用户原有 `MaskPainterProjects/`（`autosave_e1d63fe39731_1_tuned_195219.mpmask` 724,798 B：底图 `1_tuned_195219` + 空白图层 3；`autosave_b1faca977c20_1_tuned_195219.mpmask` 724,798 B；`autosave_9079566dd8f2_1.mpmask` 828,101 B 及其 `.bak`）已从测试前备份整体恢复并逐文件哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存（标题无 `*`）；插件窗口与设置窗已关闭；用户 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致。

---

## 14. v0.12.4 增量复核与交付校验（2026-12-20）

### 14.1 变更范围与许可结论

- **改动文件（5 个，全部为本项目原创）**：`MaskSelection.cs`（新增 `UvTri`/`PointInTriangle`/`PointToTriangleDistancePx`/`RasterizeUvTriangles`）、`RealTimeMaskPainterWindow.SelectionTools.cs`（UV 岛构建/点击选择/减选硬移除/UI）、`RealTimeMaskPainterWindow.cs`（UV 缓存失效、UV 状态行、版本注释）、`RealTimeMaskPainterWindow.Tools.cs`（快速选择工具提示）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本号 `0.12.4`）；另同步文档/版本注释并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskSelection.cs` 既有算法、`MaskPainterBrush.cs`、`Shaders/MaskPainterCompose.shader` 等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：UV 岛连通聚类（网格顶点边并查集）、点击命中/3px 吸附、2×2 超采样三角形并集光栅化、UV 硬减选、缓存失效均为本项目原创实现（沿用既有 UV→像素坐标约定、选区覆盖度/并集/减选与叠加公式）；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.4 真实窗口实拍（`v0124_ui_before.png`、`v0124_ui_selected.png`、`v0124_ui_tuft.png`、`v0124_ui_filled.png`、`v0124_ui_undone.png`）与 UV 岛图（`v0124_island_map.png`）含用户工程贴图/UI 文字/内部路径；按既定政策**仅内部证据、不随公开包分发**；公开包仍不含任何截图/样例/参考源码。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md 已按 v0.12.4 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 14.2 交付校验（打包后填写）

- **unitypackage**：`RealTimeMaskPainter_v0.12.4.unitypackage` — **301,954 bytes**；SHA-256 `48E0A1B1B24ABCBFF0B11606D4349E82D96BE45A2AC4185A67FCB6F56C1E16FF`；解包检查：**48 个 pathname 条目 = 45 文件 + 3 目录**（43 代码 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；45 个 asset 与 dist `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），源码与 dist `Editor/` 0 差异。
- **公开 zip**：`RealTimeMaskPainter_v0.12.4.zip` — **58 条目**：`Editor/`（45 文件，无 `.meta`）+ 公开文档 11 个（README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md）+ `.gitignore` + `RealTimeMaskPainter_v0.12.4.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；zip 大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌 zip 自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.4/`（`Editor/` 45 文件 + `.meta`、11 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（全部 v0.12.4 探针/演示菜单）、`Assets/MaskPainter/Masks`（旧自检空目录）、测试产生的 autosave、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、探针临时 `EditorPrefs` 已清理；用户原有 `MaskPainterProjects/`（`autosave_e1d63fe39731_1_tuned_195219.mpmask` 724,798 B：底图 `1_tuned_195219` + 空白图层 3；`autosave_b1faca977c20_1_tuned_195219.mpmask` 724,798 B；`autosave_9079566dd8f2_1.mpmask` 828,101 B 及其 `.bak`）已从测试前备份整体恢复并逐文件哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存（标题无 `*`）；插件窗口已关闭；用户 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致。

---

## 15. v0.12.5 增量复核与交付校验（2026-12-20）

### 15.1 变更范围与许可结论

- **改动文件（7 个，全部为本项目原创）**：`MaskSelection.cs`（`ExpandSelection` 边缘拓补距离变换/抗锯齿外扩）、`RealTimeMaskPainterWindow.SelectionTools.cs`（拓补上下文/实时重算/`SetQuickExpandPx`/靶标光标绘制/选项 UI）、`RealTimeMaskPainterWindow.cs`（UV 靶标光标分支、图片说明缩短、移除载入蒙版 UI 与 `_loadMaskSource`、版本注释）、`RealTimeMaskPainterWindow.RealtimePreview.cs`（精简实时预览 UI、开关/模式标脏保存）、`RealTimeMaskPainterWindow.Tools.cs`（清理拓补上下文）、`RealTimeMaskPainterWindow.ColorLayers.cs`（移除 `_loadMaskSource` 赋值）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本号 `0.12.5`）；另同步文档并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskPainterBrush.cs`、`Shaders/MaskPainterCompose.shader`、`MaskSelection` 既有算法（仅新增 `ExpandSelection`）、`LoadMaskCopy`/拖入导入实现等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：3-4 chamfer 距离变换+覆盖度外扩、快速选择拓补上下文/实时重算、UV 靶标光标（EditorGUI.DrawRect 线条+标签）、实时预览精简 UI 与既有 `realtimeEnabled/realtimeMode` 持久化均为本项目原创实现；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.5 真实窗口实拍（`v0125_ui_top.png`、`v0125_ui_cursor.png`、`v0125_ui_selected.png`、`v0125_ui_expand2.png`、`v0125_ui_resized.png`、`v0125_ui_options_cursor.png`）含用户工程贴图/UI 文字/内部路径；按既定政策**仅内部证据、不随公开包分发**；公开包仍不含任何截图/样例/参考源码。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md 已按 v0.12.5 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 15.2 交付校验（打包后填写）

- **unitypackage**：`RealTimeMaskPainter_v0.12.5.unitypackage` — **305,133 bytes**；SHA-256 `FF27E9836F2D1DDFCFF454FDB24130B46942DD5B76F40ADE83FC5C8CAC7243F3`；解包检查：**48 个 pathname 条目 = 45 文件 + 3 目录**（43 代码 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；45 个 asset 与 dist `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），源码与 dist `Editor/` 0 差异。
- **公开 zip**：`RealTimeMaskPainter_v0.12.5.zip` — **58 条目**：`Editor/`（45 文件，无 `.meta`）+ 公开文档 11 个（README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md）+ `.gitignore` + `RealTimeMaskPainter_v0.12.5.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；zip 大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌 zip 自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.5/`（`Editor/` 45 文件 + `.meta`、11 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（全部 v0.12.5 探针/演示菜单）、`Assets/MaskPainter/Masks`（旧自检空目录）、测试产生的 autosave、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、探针临时 `EditorPrefs` 已清理；测试拖入产生的 `Assets/MaskPainter/Images` 副本已删除（用户图片保留）；用户原有 `MaskPainterProjects/`（`autosave_e1d63fe39731_1_tuned_195219.mpmask` 724,798 B：底图 `1_tuned_195219` + 空白图层 3；`autosave_b1faca977c20_1_tuned_195219.mpmask` 724,798 B；`autosave_9079566dd8f2_1.mpmask` 828,101 B 及其 `.bak`）已从测试前备份整体恢复并逐文件哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存（标题无 `*`）；插件窗口已关闭；用户 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致；按用户要求未创建 tag/Release。

---

## 16. v0.12.6 增量复核与交付校验（2026-12-20）

### 16.1 变更范围与许可结论

- **改动文件（5 个，全部为本项目原创）**：`MaskSelection.cs`（新增 `FillEnclosedHoles` 覆盖 bbox 泛洪/内部孔洞补实；`RasterizeUvTriangles` 记录覆盖 bbox 并调用）、`RealTimeMaskPainterWindow.SelectionTools.cs`（`SelectUvIslandAt` 最近岛填实掩码 fallback/“内部空隙已填实”提示）、`RealTimeMaskPainterWindow.Tools.cs`（`RebuildSelectionOverlay` 每次清空 + 引用/尺寸变化强制重算边；`DestroySelectionOverlay` 清来源）、`RealTimeMaskPainterWindow.cs`（版本注释）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本号 `0.12.6`）；另同步文档并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskPainterBrush.cs`、`Shaders/MaskPainterCompose.shader`、`MaskSelection` 既有算法（仅新增 `FillEnclosedHoles`）、v0.12.5 的靶标光标/左栏/实时预览/拖入路径等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：内部孔洞填充（4-连通外部泛洪/扫描线栈/位图 visited）、覆盖 bbox 优化、孔洞/最近岛 fallback、覆盖层彻底清空与来源检测均为本项目原创实现；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.6 真实窗口实拍（`v0126_ui_big.png`、`v0126_ui_big_expand2.png`）含用户工程贴图/UI 文字/内部路径；按既定政策**仅内部证据、不随公开包分发**；公开包仍不含任何截图/样例/参考源码。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md 已按 v0.12.6 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 16.2 交付校验（打包后填写）

- **unitypackage**：`RealTimeMaskPainter_v0.12.6.unitypackage` — **306,944 bytes**；SHA-256 `352475DD3678EA0C7D732B14902BFB0C6D7C8F2FE9B2AB9495C72589A7F6E16A`；解包检查：**48 个 pathname 条目 = 45 文件 + 3 目录**（43 代码 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；45 个 asset 与 dist `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），源码与 dist `Editor/` 0 差异。
- **公开 zip**：`RealTimeMaskPainter_v0.12.6.zip` — **58 条目**：`Editor/`（45 文件，无 `.meta`）+ 公开文档 11 个（README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md）+ `.gitignore` + `RealTimeMaskPainter_v0.12.6.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；zip 大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌 zip 自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.6/`（`Editor/` 45 文件 + `.meta`、11 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（全部 v0.12.6 探针/演示菜单）、`Assets/MaskPainter/Masks`（旧自检空目录）、测试产生的 autosave、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、探针临时 `EditorPrefs` 已清理；用户原有 `MaskPainterProjects/`（`autosave_e1d63fe39731_1_tuned_195219.mpmask` 724,798 B：底图 `1_tuned_195219` + 空白图层 3；`autosave_b1faca977c20_1_tuned_195219.mpmask` 724,798 B；`autosave_9079566dd8f2_1.mpmask` 828,101 B 及其 `.bak`）已从测试前备份整体恢复并逐文件哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存（标题无 `*`）；插件窗口已关闭；用户 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致；按用户要求未创建 tag/Release。

---

## 17. v0.12.7 增量复核与交付校验（2026-12-20）

### 17.1 变更范围与许可结论

- **新增文件（1 个，本项目原创）**：`MaskPainterColorPickerWindow.cs`（`MaskPainterColorUtil` HSL/RGB/Hex；`MaskPainterColorPalette` 默认/我的色号 + EditorPrefs；`MaskPainterColorPickerWindow` PS 式调色器）。
- **改动文件（8 个，本项目原创）**：`RealTimeMaskPainterWindow.ColorLayers.cs`（色块点击打开调色器/延迟打开/关闭清理/前景背景调色器目标/HSV 同步）、`RealTimeMaskPainterWindow.cs`（设置移至顶部工具栏、删除调试字段、版本注释）、`RealTimeMaskPainterWindow.LayerList.cs`（移除 ↑/↓ 按钮）、`RealTimeMaskPainterWindow.UX.cs`（保存栏移除设置、面板文案精简/修正）、`RealTimeMaskPainterWindow.SelectionTools.cs`（快速选择/套索/渐变文案精简）、`RealTimeMaskPainterWindow.Tools.cs`（调色器清理/delayCall 注销/面板文案）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本号 `0.12.7`）、`RealTimeMaskPainterWindow.ColorLayers.cs` 同前；另同步文档并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskPainterBrush.cs`、`Shaders/MaskPainterCompose.shader`、`MaskSelection.cs`、`MaskPainterSettings.cs` 等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：HSL/RGB 转换、Hex 解析、色板 EditorPrefs 持久化、PS 式调色器窗口（EditorWindow/IMGUI）、延迟开窗与关闭清理均为本项目原创实现；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.7 窗口实拍（`v0127_ui_prep.png`、`v0127_ui_settings.png`、`v0127_ui_picker.png`、`v0127_picker_real.png` 等）含用户工程贴图/UI 文字/内部路径；按既定政策**仅内部证据、不随公开包分发**；公开包仍不含任何截图/样例/参考源码。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md 已按 v0.12.7 更新；无本机绝对路径/用户名/邮箱；真实样例名保留说明性文字并附“不随包分发/版权归原作者”。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。**如实声明**：真实 OS 拖拽图层排序、真实键盘输入、真实点击“添加色号”未能在本机远程会话稳定自动化；已用同一处理函数/应用方法验证并记录于 VALIDATION_REPORT §0.3；真实点击设置与调色器显示有实拍/窗口枚举证据。

### 17.2 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.7.unitypackage` — **312,141 bytes**；SHA-256 `3C9EDC0D2F0554FB4AF216C6AD9FC4F1C9C1CEBCB9F3D03D4B6EFC4F6A6D6DCA`；解包检查：**49 个 pathname 条目 = 46 文件 + 3 目录**（42 `.cs` + shader + asmdef + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；46 个 asset 与 dist `Editor/` 源文件 SHA-256 逐一一致（0 mismatch），源码与 dist `Editor/` 0 差异。
- **公开 zip**：`RealTimeMaskPainter_v0.12.7.zip` — **59 条目**：`Editor/`（46 文件，无 `.meta`）+ 公开文档 11 个（README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/PSD_CODEC_REPORT/THIRD_PARTY_NOTICES/NOTICE/LICENSE/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md）+ `.gitignore` + `RealTimeMaskPainter_v0.12.7.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；zip 大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌 zip 自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.7/`（`Editor/` 46 文件 + `.meta`、11 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）；不含截图/内部证据/样例/unitypackage（包在 dist 根目录）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（全部 v0.12.7 探针/演示菜单）、`Assets/MaskPainter/Masks`（旧自检空目录）、测试产生的 autosave、临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）、探针临时 `EditorPrefs`（含 `MaskPainter.v012.ColorSwatches`）已清理；用户原有 `MaskPainterProjects/`（`autosave_e1d63fe39731_1_tuned_195219.mpmask` 724,798 B：底图 `1_tuned_195219` + 空白图层 3；`autosave_b1faca977c20_1_tuned_195219.mpmask` 724,798 B；`autosave_9079566dd8f2_1.mpmask` 828,101 B 及其 `.bak`）已从测试前备份整体恢复并逐文件哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；重新编译/刷新 0 error；生产自检两套重跑 PASS 后清除残留；控制台 0 error；场景未保存（标题无 `*`）；插件窗口已关闭；用户 PSD 未动；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致；按用户要求未创建 tag/Release。

---

## 18. v0.12.8 增量复核与交付校验（2026-12-21）

### 18.1 变更范围与许可结论

- **改动文件（12 个，全部本项目原创）**：`MaskPainterColorPickerWindow.cs`（PS 布局重写：色域/色相条/新的当前/HSL/RGB/Hex/色板/我的色号/添加移除；新增 `ApplyHsvValues`；旧 API 保留）、`RealTimeMaskPainterWindow.LayerList.cs`（按钮宽度+样式、不透明度/填充滑块、撤销合并）、`RealTimeMaskPainterWindow.ColorLayers.cs`（`MaskLayerNode.fill`、复制保留 fill）、`MaskDocumentCore.cs`（CPU 合成 op×fill）、`MaskGpuCompositor.cs`/`MaskGpuIntegration.cs`（GPU 层 fill）、`RealTimeMaskPainterWindow.Undo.cs`/`RealTimeMaskPainterWindow.Transform.cs`/`RealTimeMaskPainterWindow.cs`（撤销/变换/结构快照 fill）、`RealTimeMaskPainterWindow.UX.cs`（保存栏按钮宽度、结构快照 opacity/fill/blend）、`RealTimeMaskPainterWindow.ProjectIO.cs`（fill 持久化/旧文件兼容/版本号）、`MaskPainterPsdBridge.cs`（PSD 导出折算 fill）；另同步文档并重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希保持）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、`MaskPainterSelfTest.cs`、`MaskPainterV012SelfTest.cs`、`MaskPainterBrush.cs`、`Shaders/MaskPainterCompose.shader`、`MaskSelection.cs`、`MaskPainterSettings.cs` 等；未新增第三方库/代码/素材/二进制/字体/图片随包。
- **新代码合规**：PS 布局调色器（EditorWindow/IMGUI/Texture2D 运行时生成）、HSV 拾取、图层 fill 属性（CPU/GPU 合成、撤销、工程持久化、PSD 折算）均为本项目原创实现；未引入 GPL/AGPL 或未声明代码。
- **截图/素材**：v0.12.8 窗口实拍（`v0128_ui_main2.png`、`v0128_ui_final_after.png`、`v0128_picker3.png` 等）含用户工程贴图/UI 文字/内部路径；**仅内部证据、不随公开包分发**。
- **文档脱敏**：README/CHANGELOG/VALIDATION_REPORT/OPTIMIZATION_ROUNDS/LICENSE_AUDIT/PUBLISHING_CHECKLIST/AGENTS.md 已按 v0.12.8 更新；无本机绝对路径/用户名/邮箱。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。**如实声明**：真实 OS 拖拽图层排序、调色器真实键盘逐字输入、真实点击确定/取消未稳定自动化；以同一 `HandleLayerListMouse`/同一输入方法验证（VALIDATION_REPORT §0.3）；真实拖动不透明度滑块、点击色域/色块/添加色号已实拍与日志验证。

### 18.2 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.8.unitypackage` — **314,629 bytes**；SHA-256 `8AEDED27AEAEB11D4CFAB3F5D93B241E0E7533227B788BC1BC7D8925AEEE7690`；解包检查：**49 个 pathname 条目 = 46 文件 + 3 目录**（42 `.cs` + shader + asmdef + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；46 个 asset 与 dist `Editor/` 源文件 SHA-256 逐一一致（0 mismatch）。
- **公开 zip**：`RealTimeMaskPainter_v0.12.8.zip` — **59 条目**：`Editor/`（46 文件，无 `.meta`）+ 公开文档 11 个 + `.gitignore` + `RealTimeMaskPainter_v0.12.8.unitypackage`；**不含**截图/归档/内部证据清单/真实样例/参考源码/SHA256SUMS/`.meta`；zip 大小与 SHA-256 记录在 `<delivery-root>/SHA256SUMS.txt`（本审核文件位于 zip 内，不内嵌 zip 自身哈希）。
- **公开 dist 目录**：`RealTimeMaskPainter_v0.12.8/`（`Editor/` 46 文件 + `.meta`、11 个公开文档、许可、`.gitignore`、`SHA256SUMS.txt`）。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`、`Assets/MaskPainter/Masks`、测试 autosave、`MaskPainterPackageTmp.cs`、探针临时 `EditorPrefs`（含 `MaskPainter.v012.ColorSwatches`）已清理；用户 `MaskPainterProjects/` 6 文件已恢复并哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；编译/自检 0 error；场景未保存（标题无 `*`）；窗口关闭；`Editor/Psd` 11 文件哈希与 v0.12.0 冻结一致；按用户要求未创建 tag/Release。

---

## 19. v0.12.9 增量复核（棋盘格 / 混合模式 / 撤销+重做）与算法来源合规（2026-12-21）

### 19.1 变更范围

- **改动文件（9 个代码文件，均本项目原创）**：`MaskBlend.cs`（新增 `MenuKeys/MenuNames/MenuIndex`；既有混合公式未改）、`RealTimeMaskPainterWindow.LayerList.cs`（混合模式下拉 + `SetLayerBlendModeFromMenu`）、`RealTimeMaskPainterWindow.cs`（棋盘格纹理/绘制/清理、mode3 预览、重做栈字段、撤销/重做拆分、快捷键/菜单/工具栏/帮助、`PushUndoState` 清重做）、`RealTimeMaskPainterWindow.Undo.cs`（`ClearUndoRedoHistory`/`ClearRedoHistory`/`PushRedoState`/`CaptureOppositeState`/`UndoLast`/`RedoLast`/`RedoFromShortcut`）、`RealTimeMaskPainterWindow.Tools.cs`（`BuildPenUndoState`、画笔工具条重做按钮）、`RealTimeMaskPainterWindow.ColorLayers.cs`（mode3 预览 alpha、撤销清空替换）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本号 0.12.9、撤销清空替换）、`RealTimeMaskPainterWindow.ImageImport.cs`、`MaskPainterPsdBridge.cs`（仅 `_undoStack.Clear()`→`ClearUndoRedoHistory()`）；另同步文档与重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希）、`Shaders/MaskPainterCompose.shader`（未改，仍支持 20 分离模式）、`LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、根 `LICENSE`/`NOTICE`、`HardwareSampler.cs`、两套 `*SelfTest.cs`、`MaskPainterBrush.cs`、`MaskSelection.cs`、`MaskPainterSettings.cs`、调色器/保存栏/滑块 UI；未新增第三方库/代码/素材/二进制/字体/图片随包。

### 19.2 算法来源与合规结论

- **分离型混合模式**（normal/multiply/screen/overlay/darken/lighten/color-dodge/color-burn/hard-light/soft-light/difference/exclusion 及 linear dodge/burn/light、vivid/pin/hard mix、subtract/divide）：公式依据 **W3C *Compositing and Blending Level 1***（Candidate Recommendation Draft, 2024-03-21）§5（simple alpha compositing）、§9（Porter-Duff source-over）、§10.1（separable blend modes）以及 **Adobe *PDF Reference 1.7* / ISO 32000-1** 的混合模式定义；扩展线性/减除/划分等沿用本项目 v0.12.0 已审核的自写实现（`MaskBlend.cs`、`MaskPainterCompose.shader`）。链接：https://www.w3.org/TR/compositing-1/ ；https://opensource.adobe.com/dc-acrobat-sdk-docs/pdfstandards/pdfreference1.7old.pdf 。
- **非分离型**（hue/saturation/color/luminosity；较暗/较亮颜色）：依据 Adobe *PDF Reference 1.7* / ISO 32000-1 §11.3.4 的公式，本项目在 `MaskBlend.BlendNonSeparable` 中自行实现（既有）。链接同上。
- **未复制源码**：仅参考公开标准中的数学公式，由本项目自行编写 C# 与既有 shader；未复制任何 GitHub 仓库、博客、论坛或第三方库代码；未引入第三方依赖、素材或二进制。W3C 文档按 W3C Document License（宽松文档许可）发布，本项目仅参考公式、未复制文档文本；Adobe PDF 规范为公开标准；不产生新的署名或源代码披露义务。
- **本项目许可证**：维持 **MIT**；无需修改 `LICENSE`/`NOTICE`/`THIRD_PARTY_NOTICES.md` 的许可主体（仅版本标注同步）。GitHub 许可证/合规风险：**低 / 无新增义务**；未发现 GPL/AGPL 或未声明代码。
- **棋盘格与撤销/重做**：棋盘格纹理/绘制/裁剪、逆状态捕获与重做栈均为本项目原创实现，无第三方代码。
- **截图/素材**：v0.12.9 窗口实拍（`v0129_checker.png`、`v0129_checker_zoom.png`、`v0129_checker_mode3.png`、`v0129_blend_normal.png`、`v0129_blend_multiply.png`）含用户工程/自绘测试内容/UI 路径；**仅内部证据、不随公开包分发**。
- **结论**：维持 **可开源发布（低残余风险）**；无新增合规义务。

### 19.3 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.9.unitypackage` — **317,623 bytes**；SHA-256 `AB282C3F44171DEE08788FBBDDE169A837373DD64A7E899B33A1BAE7AF6F58EA`；解包：**49 pathname = 46 文件 + 3 目录**（42 `.cs` + shader + asmdef + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）；无 `.psd/.png/.dll/.py/样例/截图`；46 asset 与 dist `Editor/` 逐一一致（0 mismatch）。
- **公开 zip**：`RealTimeMaskPainter_v0.12.9.zip` — **59 条目**（`Editor/` 46 文件无 `.meta` + 公开文档 11 个 + `.gitignore` + `RealTimeMaskPainter_v0.12.9.unitypackage`）；不含截图/内部证据/样例/参考源码/SHA256SUMS/`.meta`；大小与 SHA-256 记录在 `SHA256SUMS.txt`。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（`DEBUG/V0129/*`）、`Assets/MaskPainter/Masks`、测试 autosave、`MaskPainterPackageTmp.cs`、探针临时 EditorPrefs 已清理；用户 `MaskPainterProjects/` 6 文件恢复且哈希一致；`Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 未动；编译/刷新/自检 0 error；场景未保存（标题无 `*`）；窗口关闭；`Editor/Psd` 11 文件冻结哈希一致；按用户要求未创建 tag/Release。
- **如实声明**：真实鼠标点选 `EditorGUI.Popup` 混合菜单项未自动化（同一 `SetLayerBlendModeFromMenu` 由探针验证；真实键盘 Alt+Z/Ctrl+Shift+Z/Ctrl+Y 验证）；棋盘格缩放/平移以 `_zoom/_pan` 状态实拍；v0.12.8 的调色器/保存栏/滑块真实交互证据仍有效（未改）。

---

## 20. v0.12.10 增量复核（拖入独立图层 / WIC 多格式）与 WIC 合规（2026-12-21）

### 20.1 变更范围

- **改动文件（4 个代码文件，均本项目原创）**：`MaskImageIo.cs`（扩展名白名单/魔数识别、`TryDecode` 路由、`IsSupportedImageFile`/`IsDirectCopyImageExtension`/`HasSupportedImageSignature`、Windows WIC COM 解码 `TryDecodeWithWic` 与最小 COM 接口定义）、`RealTimeMaskPainterWindow.ImageImport.cs`（`forceNewLayer`/拖入顶层独立图层、`rootTop`、`CopyDecodedImageAsPng`/`CopyProjectAssetBytes`、拖入接受与明确提示、对话框过滤/覆盖层文案）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本 0.12.10）、`RealTimeMaskPainterWindow.cs`（类注释/版本）；另同步文档与重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件（冻结哈希）、`Shaders/MaskPainterCompose.shader`、`LICENSE.md`、根 `LICENSE`/`NOTICE`、`MaskBlend.cs`、`MaskPainterColorPickerWindow.cs`、撤销/混合/棋盘格实现、两套 `*SelfTest.cs`、`MaskSelection.cs`、`MaskPainterSettings.cs`。
- **未新增文件/第三方依赖**：仍为 42 个 `.cs` + shader + asmdef + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`（46 文件；49 pathname；zip 59 条目）。

### 20.2 Windows WIC 的来源、许可与合规结论

- **WIC 是 Windows 操作系统组件**：`MaskImageIo.TryDecodeWithWic` 通过 `ole32.dll`（`CoCreateInstance`/`CoInitializeEx`/`CoUninitialize`）、`shlwapi.dll`（`SHCreateMemStream`）调用系统 `CLSID_WICImagingFactory`，再由系统 WIC 编解码器（WebP/TIFF/PNG/GIF/ICO/HEIF/AVIF/JXL 等，取决于 Windows 版本与已安装“图像扩展”）解码；**不随包分发任何 WIC DLL、第三方二进制、源码或字体/图片**，运行时仅动态链接操作系统 API。WIC 的使用受 Windows 许可约束（随系统），不产生开源署名/源码披露义务。
- **接口定义来源**：WIC 的 IID/CLSID/方法顺序/像素格式 GUID 依据 Microsoft 公开文档与 Windows SDK `wincodec.idl`（例如 IWICImagingFactory `ec5ec8a9-c395-4314-9c77-54d7a935ff70`、CLSID_WICImagingFactory `cacaf262-9370-4615-a13b-9f5539da4c0a`、IWICBitmapDecoder `9edde9e7-8dee-47ea-99df-e6faf2ed44bf`、IWICBitmapSource `00000120-a8f2-4877-ba0a-fd2b6645fb94`、IWICFormatConverter `00000301-a8f2-4877-ba0a-fd2b6645fb94`、GUID_WICPixelFormat32bppBGRA `6fddc324-4e03-4bfe-b185-3d77768dc90f`）。仅使用接口标识/调用约定等互操作必需事实，**未复制** Windows SDK 代码或任何 GitHub/博客实现的源码；`TryDecodeWithWic`、行序翻转、格式路由/回退/错误提示、PNG 转存等均为本项目自行编写。参考：Microsoft Learn Windows Imaging Component（https://learn.microsoft.com/windows/win32/wic/-wic-about-windows-imaging-codec ）与 Windows SDK `wincodec.idl`。
- **格式解码**：PNG/JPG/TGA/BMP 仍保留既有解码（PNG/JPG/BMP 回退；TGA 纯 C#），WIC 仅作为优先/扩展路径；无第三方库（如 libwebp/stb_image）被引入或链接。
- **GitHub 许可证风险**：未从 GitHub 复制代码/素材，未新增依赖；本项目 MIT 许可与 `LICENSE`/`NOTICE`/`THIRD_PARTY_NOTICES.md` 主体不变；**风险低 / 无新增义务**。
- **兼容性风险**：WIC 仅 Windows 编辑器（`#if UNITY_EDITOR_WIN`）；WEBP/HEIC/AVIF/JXL 依赖系统对应 WIC 解码器（缺失时返回明确错误）；非 Windows 平台 WIC-only 格式明确报错；已在文档/验证报告如实说明。

### 20.3 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.10.unitypackage` — **323,101 bytes**；SHA-256 `035DF3A1DF046CEDD317C024CBC3D899E5F72E3602DCDD2F3ED5C508087976E8`；解包 **49 pathname = 46 文件 + 3 目录**；46 asset 与 dist `Editor/` 逐一致（0 mismatch）；无测试图片/样例/二进制。
- **公开 zip**：`RealTimeMaskPainter_v0.12.10.zip` — **59 条目**（Editor 46 文件 + 11 文档 + `.gitignore` + unitypackage）；不含截图/内部证据/测试文件/`.meta`/SHA256SUMS；大小与 SHA-256 记于 `SHA256SUMS.txt`。
- **清理与用户数据**：`Assets/Editor/MaskPainterDev/`（`DEBUG/V0130/*`）、测试复制的 `full_*` 图片、`Assets/MaskPainter/Masks`、测试 autosave、`MaskPainterPackageTmp.cs`、探针临时 EditorPrefs 已清；用户 `MaskPainterProjects/` 6 文件哈希一致；`Assets/MaskPainter/Images/` 仅余用户 jpg（819,488 B）；编译/自检 0 error；场景未保存（标题无 `*`）；窗口关闭；`Editor/Psd` 冻结哈希不变；未创建 tag/Release。
- **如实声明**：OS 级资源管理器拖拽手势未自动化（走同一 `ProcessDroppedFiles` 入口与 UI 实拍）；APNG/HEIC/AVIF/JXL 无实际样本；PNG 8/16-bit/调色板、WEBP 有损/无损、TIFF raw/LZW/Deflate、GIF、ICO 已用真实文件验证；`V0130` 20 项 PASS；菜单“添加图片…”保留原合并语义（拖入改为新独立图层）。

---

## 21. v0.12.11 增量复核（PSD 入口分流 / 多状态烘焙 / 扁平化兜底）（2026-12-21）

### 21.1 变更范围

- **改动文件（4 个代码文件，均本项目原创）**：`RealTimeMaskPainterWindow.ProjectIO.cs`（`OpenProjectDialog` 过滤/分流、`OpenOrImportSelectedFile`、失败原因保留、版本 0.12.11）、`MaskPainterPsdBridge.cs`（`ImportPsdFileCore` 清旧反馈、内容可用性检查、扁平化/无像素叶 `MergedCompositeRgba` 兜底、`basePolicy` 传入、`LayerCount`/状态）、`RealTimeMaskPainterWindow.cs`（类注释/帮助文案）、`RealTimeMaskPainterWindow.UX.cs`（保存栏“打开…”提示）；另同步文档与重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件冻结 codec、`Shaders/MaskPainterCompose.shader`、`MaskImageIo.cs`（WIC 解码）、`LICENSE.md`、根 `LICENSE`/`NOTICE`、两套 `*SelfTest.cs`、普通图片/拖入独立图层逻辑、调色器/滑块/棋盘格/混合模式/撤销重做实现；未新增文件/第三方依赖（仍 46 文件 / 49 pathname / zip 59 条目）。
- **测试素材**：使用用户 `Pictures/12345.psd`（截图样本）、`60.psd`、`fs1.psd`、`123.psd`、`23456.psd`、`4.psd` 做导入验证（仅读取原件；PSD 副本复制到 `Assets/MaskPainter/PSD/` 的测试文件已清理：`fs1/123/23456/4/flat.psd`；用户 `12345.psd`/`60.psd`/`表情参考.psd` 保留）；另生成内部测试用 `flat.psd`（扁平化，0 层记录）与 `cmyk.psd`（CMYK 不支持样本），仅在内部工作区/测试后删除副本，不随包分发。

### 21.2 合规结论

- 本轮无新增第三方代码/库/二进制/素材/字体/图片；PSD codec 11 文件与所有许可文件未改；仍为 MIT、Editor-only、运行时零第三方依赖。
- `OpenOrImportSelectedFile`（文件入口分流）、`MergedCompositeRgba` 兜底（使用本插件 codec 已解析的合并合成图）、内容可用性检查均为本项目原创实现；无参考/复制 GitHub 源码。
- 截图/样本：用户 `12345.psd` 等仅作验证输入，不进入公开包；`Pictures` 原文件未修改；`Assets/MaskPainter/PSD` 中测试复制文件已清。
- **GitHub 许可证/合规风险**：低/无新增义务；维持“可开源发布（低残余风险）”。

### 21.3 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.11.unitypackage` — **324,792 bytes**；SHA-256 `3B6B2F603A971CDFE3668FF9C56FD0A57D925EEA5CBD16197D74E7ABA42E8C50`；解包 49 pathname = 46 文件 + 3 目录；46 asset 与 dist `Editor/` 逐一致（0 mismatch）。
- **公开 zip**：`RealTimeMaskPainter_v0.12.11.zip` — 59 条目（Editor 46 文件 + 11 文档 + `.gitignore` + unitypackage）；不含用户 PSD/测试图/截图/内部证据/SHA256SUMS；大小与 SHA-256 记于 `SHA256SUMS.txt`。
- **清理/用户数据**：探针 `Assets/Editor/MaskPainterDev/`、测试复制的 PSD/图片、`Assets/MaskPainter/Masks`、打包脚本、临时 EditorPrefs 已清；`MaskPainterProjects/Autosave` 原 6 文件内容与备份一致，保留用户新增 `autosave_f124...未命名`；用户资产 `Assets/MaskPainter/PSD/{12345,60,表情参考}.psd`、`Images/{11.png,300.jpg,用户jpg}` 保留；编译/自检 0 error；场景未保存；窗口关闭；`Editor/Psd` 冻结哈希不变；未创建 tag/Release。
- **如实声明**：OS 级 `打开…` 文件框输入未自动化（同分流 `OpenOrImportSelectedFile` + 确认窗 `DoImport` 验证）；真实 PSD 确认窗截图未新增；样本 `12345.psd` 等仅通过 PSD 导入入口测试（`打开…` 新路由与直接 PSD 入口），根因取证见 `VALIDATION_REPORT.md §0`。

---

## 22. v0.12.12 增量复核（PSD 清晰度：自适应预览 / GPU 负原点采样）（2026-12-21）

### 22.1 变更范围

- **改动文件（5 个，均本项目原创）**：`RealTimeMaskPainterWindow.cs`（`PreviewMaxDim`/自适应预览字段与调度、`ComputePreviewTargetScale`/`SchedulePreviewViewRefresh`/`FlushPreviewViewRefresh`/`PreviewQualitySuffix`、DrawCanvas 检测与缩放标签）、`RealTimeMaskPainterWindow.ColorLayers.cs`（`UpdateMaskPreviewFromLayers` 自适应 tw/th 与 `_previewScale`）、`RealTimeMaskPainterWindow.RealtimePreview.cs`（`RealtimePreviewMaxDim 1024→4096`）、`Shaders/MaskPainterCompose.shader`（Pass 0/1 负 bbox 原点 `floor(origin+0.5)`）、`RealTimeMaskPainterWindow.ProjectIO.cs`（版本 0.12.12）；另同步文档与重打包。
- **未改动**：`Editor/Psd/*.cs` 11 文件冻结 codec、`MaskImageIo.cs`（WIC）、PSD 导入/扁平化兜底、图层/显隐/混合/撤销、`LICENSE.md`、根 `LICENSE`/`NOTICE`、两套 `*SelfTest.cs`、调色器/滑块/棋盘格；未新增文件/第三方依赖（仍 46 文件 / 49 pathname / zip 59 条目）。
- **测试素材**：用户 `Pictures/表情参考.psd`（1865×2052，60 records，仅读取；PSD 副本为既有用户资产保留）、`60.psd`、`12345.psd`、`1_tuned_195219` 贴图；内部生成高频 `sharp.psd`（1600×900，1px/2px 条纹/棋盘，插件自身 `PsdCodec.Export` 生成）用于量化；测试复制到 `Assets/MaskPainter/PSD/sharp.psd` 与 `Images/full_rgba.png` 已清理；测试产生的 autosave（`表情参考`/`1_tuned` 新文件）已清理。

### 22.2 合规结论

- 本轮无新增第三方代码/库/二进制/素材/字体/图片；PSD codec 与许可文件未改；仍为 MIT、Editor-only、运行时零第三方依赖。
- 预览分辨率自适应（`ComputePreviewTargetScale`/防抖刷新/降采样提示）与 shader 的 `floor` 修正均为本项目原创实现；shader 仍为自写 `Hidden/MaskPainterCompose`（W3C/PS 合成公式），无外部源码复制。
- 用户 `表情参考.psd` 等仅作验证输入，不随包分发；截图 `v0132_ui_sharp.png` 仅内部证据。
- **GitHub 许可证/合规风险**：低/无新增义务；维持“可开源发布（低残余风险）”。

### 22.3 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.12.unitypackage` — **326,248 bytes**；SHA-256 `FD16166E9B0152B0932BEAB4E10CB2D7B80EEF80D2346FA9F04AAB438BBF4BFD`；解包 49 pathname = 46 文件 + 3 目录；46 asset 与 dist `Editor/` 逐一致（0 mismatch）；shader 哈希随修复更新。
- **公开 zip**：`RealTimeMaskPainter_v0.12.12.zip` — 59 条目（Editor 46 文件 + 11 文档 + `.gitignore` + unitypackage）；不含用户 PSD/测试图/截图/内部证据/SHA256SUMS；大小与 SHA-256 记于 `SHA256SUMS.txt`。
- **清理/用户数据**：探针 `Assets/Editor/MaskPainterDev/`、测试复制的 `sharp.psd`/`full_rgba.png`、测试 autosave（`autosave_4495...表情参考`、`autosave_b3bb...1_tuned`）、`Assets/MaskPainter/Masks`、打包脚本、临时 EditorPrefs 已清；用户 PSD `12345/60/表情参考`、图片 `11.png/300.jpg/用户jpg`、原 6 个 autosave 与用户 `autosave_f124...未命名` 保留；编译/自检 0 error；场景未保存；窗口关闭；`Editor/Psd` 冻结哈希不变；未创建 tag/Release。
- **如实声明**：实时预览（场景材质）上限提升未在场景模型上实拍（样本无 target 贴图）；8192 画布/超 4096 降采样提示用字段模拟验证；>100% 缩放为源像素双线性放大（同 PS，不增细节）；PSD 烘焙近似（样本 PSNR 57.91/maxDiff 30）不属于预览模糊。

---

## 23. v0.12.13 增量复核（PSD 16/32-bit / 快捷键焦点与滚动 / 向下剪贴 / 移动工具 / 选框 / 设置排版）（2026-12-21）

### 23.1 变更范围与来源/许可

| 变更 | 来源 | 许可证/结论 |
|---|---|---|
| PSD `Lr16`/`Lr32`、16/32-bit 通道/合并图、ZIP 预测、RLE 行计数、灰度 | Adobe Photoshop File Formats Specification（公开格式规范）；本项目原创实现；ZIP 使用 .NET `DeflateStream`；PackBits/预测/深度转换为自写 | 格式规范为公开互操作信息；未复制第三方源码/素材；MIT 项目内原创；无新增许可义务 |
| 16/32-bit → 8-bit 转换规则 | 本项目定义并文档化（16-bit `(v+128)/257`；32-bit clamp×255） | 原创；已在确认窗/状态/警告明示精度损失 |
| 剪贴蒙版（clipping） | Photoshop 剪贴蒙版语义；沿用本项目既有 W3C Compositing/Blending 合成公式 | 行为参考；实现原创；无代码复制 |
| 移动工具/移动组、Shift 等边选框、设置排版 | Photoshop 交互惯例 + 本项目既有结构；原创 | 无第三方代码/素材 |
| 快捷键焦点修复、滚轮方向修复 | Unity IMGUI 公开 API；原创 | 无第三方代码 |
| 测试样本 | 真实 `成品海报.psd`/`60.psd` 等为用户素材（仅读取，不随包分发）；16/32-bit 与灰度样本由作者自写 `gen_depth_psd.py` 生成（原创） | 测试素材不随包分发；生成脚本原创 |

- 改动文件 17 个（`Psd/` 5 个 + 12 个窗口/合成/设置/导出文件），均本项目原创；未新增文件/第三方库/二进制/素材；PSB/CMYK 等仍拒绝（无外部解码器）。
- 算法来源合规：PSD 规范仅作格式依据；未复制 GPL/AGPL/其他项目源码；无字体/图片/模型素材引入。

### 23.2 合规结论

- 无新增第三方依赖；MIT 许可不变；GitHub 许可证/合规风险：低/无新增义务；维持“可开源发布（低残余风险）”。
- 用户 16-bit `成品海报.psd` 仅本地验证，不随公开包分发；截图仅内部证据；测试生成 PSD 样本/脚本不随包分发。

### 23.3 交付校验

- **unitypackage**：`RealTimeMaskPainter_v0.12.13.unitypackage` — **334,550 bytes**；SHA-256 `34AFFBB56250D86CE83E1AB29C95CBDF27F1A5CF1A607F172FABE9C88F1A9FD9`；49 pathname（46 文件+3 目录）；与 dist Editor 逐一致。
- **公开 zip**：`RealTimeMaskPainter_v0.12.13.zip` — 59 条目；大小/SHA-256 见根与 dist `SHA256SUMS.txt`。
- **清理/用户数据**：探针、合成 PSD（depth16/32/gray16）、图片测试副本、测试 autosave、打包脚本/临时文件已清；用户 `12345/60/表情参考.psd`、`11.png/300.jpg/用户jpg`、原 6 autosave + `f124...未命名`（恢复 9080 B）保留；prefs 恢复原 2 项；控制台 0 error；窗口关闭；场景未保存；未创建 tag/Release。
- **如实声明**：16/32-bit → 8-bit 精度损失；32-bit 无 HDR 映射；16/32 RLE 无真实 PS 样本；32-bit RLE 行计数启发式为未验证路径；16/32 Grayscale 仅合成样本；剪贴分组/GPU 不支持；真实自动化拖拽采样稀疏；未测 16/32 导出/8192 性能/场景实时预览。
