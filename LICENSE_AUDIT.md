# 开源许可证审核报告 — RealTimeMaskPainter v0.12.2

- 审核日期：2026-12-19（v0.12.0 交付前/后复核；v0.12.1 增量复核见 §10；v0.12.2 增量复核见 §11）
- 审核对象：`<plugin-repo>`（源码+文档）、`<delivery-package>/`、`RealTimeMaskPainter_v0.12.2.unitypackage`、`RealTimeMaskPainter_v0.12.2.zip`、开发期参考素材/工作区（`<internal-workspace>/`，不随包分发）
- 审核范围：第三方代码/算法/文档参考的许可证与归属；交付包中第三方代码/素材/二进制；GPL/AGPL 等 copyleft 风险；文档/截图/测试样例的版权与隐私；MIT/BSD/Apache 义务履行（版权声明、许可文本随附、NOTICE、商标）。
- 结论：**可开源发布（低残余风险）**。未发现 GPL/AGPL 或未声明第三方代码；审核发现并已整改：交付包截图含第三方/用户美术、许可声明不完整/个别版权信息不准确、文档含本机绝对路径与内部证据、unitypackage 未随附 MIT 许可文本。整改后公开包仅含原创代码 + 文档 + 许可声明（无样例/截图/参考源码）。**v0.12.1 增量复核（§10）与 v0.12.2 增量复核（§11）：仅修改本项目原创代码与文档，未新增第三方代码/素材/依赖；PSD codec 11 文件与许可文件未改；验证截图不随公开包分发（v0.12.1 为自绘图案，v0.12.2 为真实窗口实拍，仅内部证据）；结论维持“可开源发布（低残余风险）”。** 本报告为工程合规审核，不构成法律意见；商业/高风险发布建议由律师复核。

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

## 13. 发布授权与 AGENTS.md 规则补充（2026-12-19 21:45 +08:00）

> **后续（21:57）**：主已确认 **删除 v0.12.1 + v0.12.2 的 tag 与 Release**，并选择 **暂不更新 Release、仅保留仓库更新**；执行结果与营销 README 重写见 §14。§13 中“待确认/未删除”的描述已被 §14 取代。

- **授权边界**：按后续要求，`AGENTS.md` 明确：每轮须验证 git 变更（`git status --porcelain`、`git diff --stat`、`git diff --cached --stat`）与远端状态（issue/PR/落后/ahead/tag/Release）；**`commit`/`push` 可按需进行**；**打 tag、移动/删除 tag、创建或更新 Release（含替换 Release 附件）必须先取得仓库主人明确确认**，未确认时只提交/推送代码。
- **既有 tag/Release 说明**：`v0.12.1`（20:52）与 `v0.12.2`（21:29）两个 tag 及对应 Release 是在该授权规则加入前由本会话创建的；按新规则须向主人说明并请其确认保留/撤销，**未获确认前不删除、不移动、不替换附件**。`v0.12.2` 仍为当前最新 Release（含 AGENTS.md 上一版）；仓库 main 的 AGENTS.md/README/PUBLISHING_CHECKLIST/本审核为更新版（含“打 tag 需主确认”规则）。
- **文档/包状态**：本轮仅更新仓库文档并提交/推送（`docs:` 提交），**未打新 tag、未更新 Release 附件、未重建 Release zip**（因此 Release zip 仍为 21:24 版 AGENTS；待主人确认是否以新 tag 发布、替换 v0.12.2 附件，或仅保留仓库更新）。如主人确认更新 Release，再按 §6/§12 流程重建 zip/更新 SHA 并发布/替换，同时记录新校验值。
- **合规**：文档改动不涉及第三方代码/素材/许可证；仓库/历史/包敏感扫描继续为真实命中 0；本轮提交身份仍为 `TsumireNyaOfficial`。

---

## 14. 主确认执行（删除 tag/Release、仓库更新）与营销 README 重写（2026-12-19 22:00 +08:00）

### 14.1 主确认与 tag/Release 执行结果

- 主答复（2026-12-19 21:57）：
  1. 既有 tag/Release → **“删除 v0.12.1 + v0.12.2 的 tag/Release”**；
  2. Release 包更新 → **“暂不更新 Release，仅保留仓库更新”**。
- 已按确认执行：`gh release delete v0.12.1 --repo VRChatCN-Kipfel/RealTimeMaskPainter --yes --cleanup-tag`；`gh release delete v0.12.2 … --yes --cleanup-tag`；本地 `git tag -d v0.12.1 v0.12.2`；`git push origin :refs/tags/v0.12.1 :refs/tags/v0.12.2`（输出 `[deleted]`）；`git fetch --prune --tags`。
- 执行后验证：`gh release list` = 空；`repos/.../releases` = 0 条；`repos/.../tags` = `[]`；`git ls-remote --tags origin` = 空；本地 `git tag -l` = 空。
- **当前仓库无 tag、无 Release**；`main` 为文档提交链（`e49cecd` v0.12.1 → `b49718d` v0.12.2 → `87cb5d6` 授权规则 → 本次 README 提交）；仓库内容仍为完整 v0.12.2 代码 + 最新文档/AGENTS。
- **本地产物**：`dist/RealTimeMaskPainter_v0.12.2*` 与 `dist/SHA256SUMS.txt` 保留在作者工作区，**未发布**；其文档为旧版（旧 README、不含 `USER_GUIDE.md`/`docs/assets/`；与仓库最新文档不同），仅作本地历史包，不作为 GitHub Release。
- **后续发布**：重新打 tag / 发布 Release / 更新附件必须再次取得主确认；未确认前不创建任何 tag/Release。

### 14.2 营销性 README 重写（主追加要求）

- 新 `README.md`：营销落地页式——顶部自绘 `banner.svg`、状态徽章（license/Unity/platform/Editor-only/零运行时依赖/版本）、一句话定位、痛点与价值（“像在 PS 里画蒙版，像在 Unity 里看结果”）、核心能力表（图层/PSD/图片/变换/钢笔/GPU/撤销/保存/HUD/质量）、3 张界面截图、3 步开始、快捷键、质量与验证（含“不吹不黑”限制）、适合谁、技术一览、贡献/仓库规范、许可与致谢、English short。
- 原 README 的完整使用/格式/限制/合规说明**完整保留**为 `USER_GUIDE.md`（标题改为“详细使用指南”，顶部加 README/AGENTS/CHANGELOG 指引）；README 中的详细操作链接指向 `USER_GUIDE.md`。
- 安装说明以**源码安装**（克隆/下载 ZIP → 复制 `Editor/` 到 `Assets/Editor/RealTimeMaskPainter/`）为准；不提供失效的 Release 链接；如后续主确认发布 Release，再补充链接（当前无 Release）。
- 新增文档素材（全部本项目自绘/自制，MIT，无用户/第三方素材）：
  - `docs/assets/banner.svg`（6,124 B；手写 SVG：渐变/文字/装饰层叠；无外链图片/字体/Logo）；
  - `docs/assets/transform-preview.png`（v0.12.1 窗口实拍，自绘橙条纹/紫圆环/青条纹；413,381 B；SHA-256 `9BD11426…`）；
  - `docs/assets/image-layer.png`（自绘渐变/条纹；461,973 B；SHA-256 `A87A3D25…`）；
  - `docs/assets/pen-curve.png`（自绘贝塞尔曲线；310,622 B；SHA-256 `0E7601D9…`）；
  - `docs/assets/README.md`（来源/权利/SHA/替换规则）。
- 素材权利与隐私核验（逐张目视 + 文件检查）：3 张截图均显示 `贴图 (0)`、无用户工程贴图/第三方美术、无本机路径/用户名/主机名/真实样例名；PNG 仅含 `IHDR/sRGB/gAMA/pHYs/IDAT/IEND`，**无 tEXt/iTXt/zTXt/eXIf**；原始 PNG 扫描无本机盘符路径、本机用户名/主机名前缀、个人工程文件名、内部工作区名等字符串；`banner.svg` 仅含 SVG 命名空间声明，无外链图片/字体/超链接。
- 配置/规范同步：`.gitignore` 在 `*.png` 之后仅放行 `!docs/assets/*.png`；`AGENTS.md` 结构加入 `README.md`/`USER_GUIDE.md`/`docs/assets/`，§5 明确“仅自绘/自制、逐张核验的素材可公开（当前 docs/assets）”；`PUBLISHING_CHECKLIST.md` 结构与检查项同步；本审核 §14 记录。
- 本轮无代码/功能/依赖变更；无新增第三方代码/素材；未创建/移动 tag/Release；未重建/上传 Release zip；未改动 `dist/` 本地产物（保持旧文档版历史包）。

### 14.3 验证

- 相对链接检查：README 48 个链接、USER_GUIDE 19 个链接均有效（`local_bad=[]`）；`docs/assets/README.md` 无外链；`.gitignore` 仅放行 `docs/assets/*.png`（3 张 PNG 均被显式放行，banner.svg/docs README 未忽略）。
- 图片/素材检查：3 张 PNG 仅含 `IHDR/sRGB/gAMA/pHYs/IDAT/IEND`，无 tEXt/iTXt/zTXt/eXIf；原始 PNG/SVG 字符串扫描无本机路径/用户名/真实样例等；`banner.svg`（6,124 B）仅含 SVG xmlns，无外链资源。
- 敏感扫描（全仓库含 `docs/assets/`）：真实敏感命中 **0**（仅良性样例名/内部相对路径）；无代码/功能/依赖/新第三方素材；无 tag/Release 变更。
- 提交后核对：author/committer=`TsumireNyaOfficial`；`git push` 后 `git status -sb`=`## main...origin/main`、behind/ahead=0、open issue/PR=0、无 tag/Release、工作区干净；提交信息 `docs: marketing README rewrite (USER_GUIDE + self-made assets)`。
- 本轮结束后仓库状态：main 含 v0.12.2 全部代码 + 最新 README/USER_GUIDE/AGENTS/docs/assets；**无 tag、无 Release、无已发布包**（按主确认）；后续发布需主确认。

---

## 15. 多语言 README（English / 日本語）与互跳转（2026-12-19 23:30 +08:00）

- **内容**：按主追加要求，新增 `README_EN.md` 与 `README_JP.md`（完整营销版 README，与 `README.md` 同结构：banner、徽章、为什么、核心能力表、3 张截图、3 步开始、快捷键、质量/验证与“不吹不黑”限制、适合谁、技术一览、贡献/仓库规范、许可与致谢；各语言按其自然表达重写，非机械逐字翻译）。
- **互跳转入口**：`README.md`、`README_EN.md`、`README_JP.md` 顶部 H1 下与页面底部均有语言切换（简体中文 ↔ English ↔ 日本語）；`USER_GUIDE.md` 顶部加入三语主页链接；`docs/assets/README.md` 注明三语共用素材。全部使用相对路径（`README.md`/`README_EN.md`/`README_JP.md`），不依赖外链即可互跳。
- **页内锚点修正**：`README.md` 原 `[已知限制](#-已知限制与边界)` 指向不存在的标题锚点；在“未验证 / 有边界”前加入 `<a id="limitations"></a>`，三语 README 统一使用 `#limitations`，链接有效。
- **内容一致性**：三语版本均覆盖 v0.12.2、相同功能/验证数字（23+6 自检、7 实 PSD 样例 mean 0.00–1.10/255、GPU max≤1、22–138× 等）、相同限制与许可/商标/社区声明、相同安装方式（源码安装；无失效 Release 链接）、相同贡献规则（每轮验证 git 变更+远端状态；提交可按需；打 tag/Release 需主确认）。English/Japanese README 说明 `USER_GUIDE.md` 及编辑器 UI 当前为中文，菜单路径保留中文原文并附译文。
- **素材**：复用 `docs/assets/banner.svg` 与 3 张自绘合成测试图（无新增图片/SVG、无第三方/用户素材、无真实样例/本机路径）；仅修改 README/文档，无代码/依赖/功能变更。
- **规范同步**：`AGENTS.md` 结构加入 `README_EN.md`/`README_JP.md` 并在 §4.5 要求三语互跳与内容同步；`PUBLISHING_CHECKLIST.md` 结构 + 检查项同步；`docs/assets/README.md`/`USER_GUIDE.md` 更新。
- **验证（提交推送后）**：本地相对链接/显式锚点/三语互跳检查全部通过；全仓库（含三语 README）敏感扫描真实命中 **0**；无 tag/Release 变更（当前仍为空，按主确认）；提交 author/committer=`TsumireNyaOfficial`；`git status -sb`=`## main...origin/main`、behind/ahead=0、open issue/PR=0、工作区干净；仓库仍 public/main/MIT。
- **待主确认**：发布含三语 README 的 Release / 新 tag 仍需仓库主人确认（当前无 Release）；`v0.12.2` 代码未变。
