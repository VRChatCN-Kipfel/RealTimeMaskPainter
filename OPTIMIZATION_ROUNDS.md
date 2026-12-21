# 优化与迭代记录 — v0.12.13

> v0.12.11 / v0.12.10 / v0.12.9 / v0.12.8 / v0.12.7 / v0.12.6 / v0.12.5 / v0.12.4 / v0.12.3 / v0.12.2 / v0.12.1 / v0.12.0 的完整实施轮次见下方保留章节；v0.11.2 及更早的轮次记录见内部归档 `archive/OPTIMIZATION_ROUNDS_v0.11.2.md`（不随公开包分发）。本文件顶部新增 v0.12.12 轮次，下方保留 v0.12.11 / v0.12.10 / v0.12.9 / v0.12.8 / v0.12.7 / v0.12.6 / v0.12.5 / v0.12.4 / v0.12.3 / v0.12.2 / v0.12.1 / v0.12.0 记录。
>
> 公开版说明：`archive/` 与含用户/第三方素材的截图、真实样例、PS 夹具仅保留在作者内部工作区，不随公开包分发；文中真实样例名仅用于说明验证覆盖（版权归原作者）。开源合规审核见 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)。

## v0.12.13 轮次（PSD 16/32-bit / 快捷键焦点与滚动 / 向下剪贴 / 移动工具 / 选框等边 / 设置排版）

### A. 第 1 轮：功能落地与自审
- 实现：PSD Lr16/Lr32 + 16/32-bit 通道/合并图（raw/RLE/ZIP+预测、灰度）；快捷键焦点清理与文档级组合键放行；滚轮方向修复；`clipping` 数据/CPU 合成/GPU 回退/快照/工程/PSD/UI；移动工具 V（移动图层/移动组、Shift 轴锁、结构撤销含 x/y）；选框 Shift 等边（不再加选）；设置卡片排版。
- 自审发现并落实：剪贴基底 alpha=0 提前 `continue` 导致 clipBase 未登记 → 调整顺序；footer 46px 折 3 行裁切 → 62px + 文案；默认自动保存被测试预置 0 → 清理恢复；添加 V、Ctrl+Alt+G。

### B. 第 2 轮：PSD 位深实测
- 真实 16-bit `成品海报.psd`（3435×2160；49 记录/9 根/20 叶）：确认窗 depth=16；主机 27.3s 导入、24 强制、警告 3、合并图采样与 Python 一致（156,216,250,255）；真实 ZIP+预测层参考核对。
- 合成样本：16/32-bit raw、16/32 ZIP+预测、16 Gray；全部逐像素匹配；32-bit RLE 计数启发式与 RLE 未真实样本明示；CMYK/depth7/PSB 明确失败；PSD 原生剪贴导出→重导入只裁一次。
- 审计发现：16-bit 样本合并图 raw 与层 ZIP 需分别验证；灰度/32-bit 需覆盖；测试截图默认值误显示 → 恢复 EditorPrefs 默认并重拍。

### C. 第 3 轮：真实输入/回归/交付
- 真实键盘 Ctrl+T/Ctrl+Enter/V/Ctrl+Alt+G/Ctrl+Alt+U；真实滚轮 0→733.6、行点击；真实窗口截图（剪贴+移动工具、设置、PSD16 确认窗）；合成 Handler 回归滚动条/行拖动/全快捷键；自检 23+6；60.psd/图片/显隐/保存读取回归。
- 审计发现：自动化真实拖拽采样稀疏（只证明目标层，位移由合成路径验证）；剪贴 GPU 未实现→CPU 回退；分组剪贴/PSB/CMYK/16·32 内部管线未支持→明确拒绝/限制；未测 16/32 导出、16/32 RLE 真实样本、8192 大图、设置逐控件真实点击。
- 清理：探针/临时 PSD/图片/测试 autosave；用户 PSD/图片/autosave（含 f124 原 9080 B）保留；prefs 恢复 2 项；控制台 0 error。
## v0.12.12 轮次（PSD 清晰度：自适应预览 / GPU 负原点采样）

### A. 量化根因
- 样本 `表情参考.psd`：1865×2052，60 layer records / 59 Roots + 底图 `背景` / 57 强制栅格化；Base/Merged 均 15,307,920 B 全分辨率；导入 base 逐字节一致；全分辨率合成 vs 合并图 PSNR 57.91（maxDiff 30）→ 解析/生成无降采样。
- 预览固定 `PreviewSize=768`：bounds 2450×2052 → 预览 768×643（scale 0.3135，12.9% 像素）；预览上采样 vs 全分辨率 PSNR 24.57、梯度 0.582。
- GPU shader 负 bbox 原点 `(int)(-160+0.5)` 截断 → 1px 偏移：GPU vs CPU 503,247 px 差>2、239,808 差>10、max 255、RMSE 12.03；CPU 预览 vs 全分辨率 PSNR 91.60；原点 0 的 60/12345 GPU=CPU max≤1。
- 实时预览上限 1024（仅 target 贴图文档）。

### B. 实施
- `RealTimeMaskPainterWindow.cs`/`.ColorLayers.cs`：`PreviewSize=768` 仅下限、`PreviewMaxDim=4096`；`ComputePreviewTargetScale`；`UpdateMaskPreviewFromLayers` 自适应 tw/th + `_previewScale`；`DrawCanvas` 检测 displayScale → `Schedule/FlushPreviewViewRefresh`（100ms 防抖）；`PreviewQualitySuffix` 工具栏降采样提示；tooltip。
- `Shaders/MaskPainterCompose.shader` Pass 0/1：`(int)floor(_BBoxOrigin.x + 0.5)`（y 同）。
- `RealtimePreview.cs`：`RealtimePreviewMaxDim 1024→4096`；tooltip/提示。
- 版本 0.12.12；PSD codec/导入/图层/保存/图片导入未改。

### C. 验证
- `V0132V` 13 项 PASS：A 打开…无底图（base 哈希一致、59 roots、合并图 PSNR 57.91、预览 2450×2052/PSNR 99/梯度 1.0、GPU=CPU max1）；B 底图（Roots 61）、C 底图+新层（Roots 62、新层保留）；D 添加 PSD… + sharp.psd；E 拖入 + 新层 + sharp.psd；F/F2 打开…新文档 sharp（1px 条纹保留）；G 60.psd；H 图片拖入/显隐/保存读取；I 降采样提示。
- 前后：预览 768×643→2450×2052；PSNR 24.57→99.00；梯度 0.582→1.000；GPU/CPU max 255→1；合并图 57.91 不变。
- 231% 实拍 `v0132_ui_sharp.png`（预览 2450×2052、scale 1.0、suffix 空）；自检 23+6 PASS；控制台 0 error。

## v0.12.11 轮次（PSD 入口分流 / 多状态烘焙 / 扁平化兜底）

### A. 根因取证
- 复现截图错误 `打开工程失败：<PSD 路径>` 对应 `OpenProjectDialog`（旧仅 `.mpmask`）→ `LoadProjectFile` 的 `ReadManifestFromBytes` 失败；PSD 从未进入 `ImportPsdFileCore`。
- `V0131`：直接 PSD 导入（`ImportPsdFileCore` + 确认窗 `DoImport`）对 `12345.psd` 在 newDoc(auto)/无底图空白/选中底图/底图+新建图层全部成功；`V0131P2`：`fs1/123/23456/4.psd` 在 newDoc/空白/底图+新建图层全部成功。PSD 追加路径 `ApplyPsdAppendToCurrent` 与底图无关；新文档 `ApplyPsdAsNewDocument` 自动准备画布/底图。
- 结构对比：`12345.psd` 4096×4096 RGB8/RLE、4 个全画布普通像素层（3 隐藏 flags 0x0A、1 可见 0x08 作自动底图），无组/文字/调整；`60/fs1` 1024 含文字/组/调整层；`123/23456/4` 4096 混合结构。真正缺口：扁平化（0 层记录）或仅空组/调整层无像素叶 PSD。

### B. 实施
- `ProjectIO`：`OpenProjectDialog` 过滤 `mpmask,psd,psb`；新增 `OpenOrImportSelectedFile`（PSD/PSB 扩展名或 8BPS 头 → `ImportPsdFromFile`；`.mpmask` → 保存确认 + `LoadProjectFile`；失败保留具体原因 `打开工程失败：path（原因）`）；菜单/按钮/帮助文案。
- `MaskPainterPsdBridge`：`ImportPsdFileCore` 清旧 feedback；`ApplyPsdImport` 内容可用性检查（BaseRgba / 像素叶 / MergedComposite）否则明确失败；`ApplyPsdAsNewDocument`/`ApplyPsdAppendToCurrent` 带 `basePolicy`，扁平化/无像素叶用 `MergedCompositeRgba` 兜底（自动/最底层作底图→base；全部作为图层/追加→`PSD 合成` 像素层；LayerCount/状态同步）；文档失效回落新文档。
- 版本 0.12.11；未改 PSD codec/正常 PSD 逻辑/图片导入。

### C. 验证
- `V0131V` 17 项 PASS：`打开…` 选 12345.psd 无文档→4096+自动底图拷贝3+roots3；无底图空白→追加 4（roots5）；选中底图→追加 4（roots5，内容签名与无底图一致）；底图+新建图层→追加 4（roots6，新图层保留，签名一致）；直接 PSD 入口一致；60.psd 9 层+文字栅格化；扁平化→底图/`PSD 合成` 层+显隐恢复；CMYK/假 PSD/坏 mpmask 明确失败；图片拖入/显隐/合成/保存读取逐字节一致。
- 自检 23+6 PASS；控制台 0 error；清理测试资产；保留用户资产（12345/60/表情参考.psd、11.png、300.jpg、用户 jpg、用户 autosave 未命名）。

## v0.12.10 轮次（拖入独立图层 / WIC 多格式）

### A. 实施
- **拖入独立层**：`ImportImageFromFile`/`ImportDecodedImage` 增 `forceNewLayer`；`ProcessDroppedFiles` 传 true → 已有工程 `AddImageLayer(..., rootTop:true)` 顶层独立图层（跳过 `BeginTransformImportIntoLayer`）；空工程仍 `CreateDocumentFromImageBase`；菜单 `AddImageDialog` 保持 `forceNewLayer=false`（v0.12.1 合并语义）；`AddImageLayer` 增 `rootTop` 参数。
- **多格式**：`MaskImageIo` 扩展 `IsSupportedImageExtension`（PNG/APNG/JPG/JPEG/JPE/JFIF/TGA/TARGA/BMP/GIF/WEBP/TIF/TIFF/ICO/HEIC/HEIF/AVIF/JXL）、`IsSupportedImageFile`（扩展名或文件头魔数）、`IsDirectCopyImageExtension`、`HasSupportedImageSignature`；`TryDecode` WIC 优先（PNG/JPG/BMP 回退 Unity/纯 C#；TGA 纯 C#）；新增 `TryDecodeWithWic`（ole32 `CoCreateInstance`/`SHCreateMemStream` + WIC COM：`CreateDecoderFromStream`/`GetFrame`/`IWICFormatConverter`→BGRA32/CopyPixels，行序翻转；`#if UNITY_EDITOR_WIN`；失败消息含格式/HRESULT/系统解码器提示）；`WicFormatLabel`。
- **资源/提示**：`CopyImportedFile` 拆 `CopyProjectAssetBytes`（按 ext 去重、`.jpe→.jpg`、`.targa→.tga`）；`CopyDecodedImageAsPng`（`Texture2D.EncodeToPNG`，PNG 去重）；WIC-only 格式转存 PNG；`CopyImportedFile` 拒绝非原生字节直写；`DropHasSupportedFiles`→`DropHasAnyImportCandidate`（接受任何候选，松开后校验）；`ProcessDroppedFiles` 逐文件校验，输出 `未导入 N 个文件…格式不支持…`/解码错误并 `Debug.LogWarning`；空候选也提示；对话框过滤/拖拽提示/覆盖层更新；版本 0.12.10。

### B. 验证
- `V0130` 20 项 PASS：PNG 8-bit/16-bit/调色板；WEBP 有损/无损；TIFF raw/LZW/Deflate；GIF；ICO；坏 WEBP/未知格式明确报错；选中 `1_tuned_195219` 后拖入 PNG→层 1→2、原层签名/像素不变；隐藏顶层=原合成、改不透明度生效；连续拖入 WEBP/PNG/TIFF→层 2→5、旧层不变；PNG 转存资源；SVG/坏 WEBP 提示且层数不变；空工程拖入→新工程；菜单合并回归；4 层保存/读取签名与导出合成逐字节一致。
- UI 实拍 `v0130_ui_layers.png`（4 层：`full_rgba`/`full_lzw`/`full_lossy`/`1_tuned_195219`）；自检 23+6 PASS；编译/控制台 0 error。
- 合规：WIC 为 Windows 系统 API；COM 接口/GUID/方法顺序按 Microsoft Windows SDK `wincodec.idl` 公开定义最小自写，无第三方源码/二进制；LICENSE_AUDIT §20。

## v0.12.9 轮次（棋盘格 / 混合模式 / 撤销+重做）

### A. 实施
- **棋盘格**：`EnsureCheckerTexture`（32²、16px 单元 #FFF/#CCC、Repeat/Point）、`DrawTransparencyCheckerboard`（`GUI.BeginClip(localCanvas)` + `DrawTextureWithTexCoords` UV 宽高/16 → 8 屏幕像素格，锚定文档左上）；`DrawCanvas` 在预览前调用；`OnDisable` 销毁；mode 3 GPU/CPU 预览保留 alpha（不再烘焙暗色棋盘）。
- **混合模式**：`MaskBlend.MenuKeys/MenuNames/MenuIndex`（26 项）；LayerList `混合` 下拉 + `SetLayerBlendModeFromMenu`（`PushLayerStructureUndo` + MarkEdited；一次选择一条撤销）；CPU/GPU 已支持（前 20 GPU、后 6 CPU 回退）；复用既有 blend 字段贯通结构快照/UndoState/Transform/复制/工程/PSD。
- **重做**：`_redoStack/_redoMemoryBytes`；`CaptureOppositeState`（结构/像素/变换/钢笔逆向）；`ApplyUndoState` 从原 `UndoLast` 拆出；`UndoLast`/`RedoLast` 互推；`PushRedoState` 预算裁剪；`PushUndoState` 清重做；`ClearUndoRedoHistory` 替换所有 `_undoStack.Clear()`；`RedoFromShortcut` 50ms 防抖；`Ctrl+Shift+Z`/`Ctrl+Y`；菜单/工具栏/画笔工具条/帮助；图层底部提示。

### B. 验证
- `V0129` 13 项 PASS：棋盘格导出逐字节不变/预览 alpha；26 模式与必需 6 模式数值；全 26 模式 CPU/GPU 0 失配；UI helper 混合+撤销/重做；不透明度/填充撤销/重做；新操作清重做；快捷键；复制；工程保存/读取+旧默认；拖动排序撤销/重做；像素撤销/重做；新文档清栈。
- 真实 UI：棋盘格实拍（含 220% 缩放/平移、mode3）；正片叠底实拍；真实键盘 `Alt+Z`/`Ctrl+Shift+Z`/`Ctrl+Y` 日志确认。
- 自检 23+6 PASS（含 blend 20 sep+6 nonsep、GPU/CPU ±2）；编译/控制台 0 error。
- 合规：W3C Compositing and Blending Level 1（§5/§9/§10.1）与 Adobe PDF Reference 1.7/ISO 32000-1；独立实现、无代码复制、无新依赖；LICENSE_AUDIT §19。

## v0.12.8 轮次（拾色器 PS 化 / 图层滑块 / 按钮尺寸）

### A. 实施
- **拾色器重写**（`MaskPainterColorPickerWindow.cs`）：固定 780×630；左侧 HSV 色域 128² 纹理 + 竖向色相条（PS 方向）；鼠标拖动更新 `_pickH/_pickS/_pickV`（`ApplyHsvValues` 与公开方法同路径）；右侧新的/当前、确定/取消、HSL/RGB/Hex 输入（`IntField`/`TextField` + 输入按钮）；底部默认 12 色 + 我的色号（3×20）、添加/移除；保留旧 API；纹理/资源 OnDisable 销毁；添加/移除按钮用默认样式。
- **图层按钮尺寸**：统一 `EditorStyles.miniButton`；58/58/44/44/44（间距 2）；`CalcSize` 实测 50.8/50.8/38/38/38 vs 58/58/44/44/44；保存 `打开…` 58、`新建` 48（48.4/38.0）。
- **图层不透明度/填充**：`MaskLayerNode.fill`；名称下方两行 `IntSlider` 0–100 + `%`；单选像素图层可调；`_propOpacityUndoPushed/_propFillUndoPushed` 一次拖动一条结构撤销；`MarkEdited()` 实时更新画布/场景预览。
- **属性贯通**：CPU `MaskDocumentCore` op×fill；GPU `MaskGpuLayer.fill` + `MaskGpuIntegration` + `MaskGpuCompositor`；`LayerNodeState`/`UndoState`/`TransformLayerSnapshot` 增 fill（结构快照同时补 opacity/blend）；`CloneNodeForDuplicate` fill；`.mpmask` `ProjectLayerRec.fill` + manifest `layerFillVersion`；PSD 导出折算 opacity、导入 fill=255。

### B. 验证
- `V0128` 11 项 PASS（合成 alpha 255/128/64/0、结构撤销、工程 180/90、HSV 红绿蓝灰、HSL/RGB/Hex、色号、取消、按钮宽度、取色画笔 208px、图层拖动+撤销）。
- 真实鼠标：拖动 opacity 255→71（28%，画布实拍变暗）、204→126（49%）；fill 153→72（28%）；点击色域→#95413F；点红块→#E53935；添加色号→custom 1/prefs/新色显示；实拍 `v0128_ui_main2.png`、`v0128_ui_final_after.png`、`v0128_picker3.png`。
- 自检 23+6 PASS（GPU/CPU 对比 max=1）；编译/控制台 0 error。

## v0.12.7 轮次（界面优化 / PS 式调色器 / 质量加固）

### A. 需求与实现
- **设置入口**：底部保存栏移除 `设置`；顶部画布工具栏 `GUILayout.FlexibleSpace()` 后加 `设置`（44×22，tooltip 保留）；实点验证打开设置窗、关闭后主窗状态保持。
- **移除图层上下移**：删除 `↑/↓` 按钮及死方法 `MoveSelected`；拖动排序（`HandleLayerListMouse`/`ComputeLayerDropTarget`/`ApplyLayerDrop`）未改；合成鼠标事件验证 3 层排序+撤销，复制/删除/撤销。
- **PS 式调色器**（`MaskPainterColorPickerWindow.cs` 新文件）：点击色块/hex → `OpenColorPickerForSwatch` → 延迟 `EditorApplication.delayCall` → `Open`；HSL/RGB/Hex 输入（`ApplyHslValues`/`ApplyRgbValues`/`ApplyHexValue` 与输入框同一路径）、原色/新色、默认 12 色+我的色号（`MaskPainterColorPalette`，EditorPrefs）、添加/移除、确定/取消、实时应用/恢复；背景目标独立；前景/背景实际画笔命中验证；主面板 HSV/色块/按钮 tooltip 更新；清理时取消 delayCall + 关窗。
- **自动优化**：精简吸管/钢笔/选框/套索/渐变/快速选择/UV 状态长文案；修正“调色板/载入/调色器”提示；删除 `MoveSelected`、底部设置按钮；保持 `载入` 入口移除（`LoadMaskCopy` 保留）；清理测试用 `_settingsButtonRect` 调试字段。
- **修复**：OnGUI MouseDown 中直接开调色器窗口会破坏 GUI 状态（窗口异常隐藏/重建）→ delayCall；窗口生成后设置 500×640 位置/尺寸。

### B. 验证
- `V0127ColorLayers` 16 项 + `V0127Selection` 8 项 PASS（细节见 VALIDATION_REPORT §0）；自检 23+6 PASS；`compile_check`/控制台 0 error。
- 真实界面：设置实点 + 实拍；调色器 UI 实拍（直接 `Open` 路径；此前真实点击亦曾打开）；图层面板无箭头实拍；远程会话中 Unity 浮动窗口多次重建导致真实 OS 拖拽/键盘输入未稳定自动化（如实记录；用同一处理函数/应用方法验证）。

## v0.12.6 轮次（UV 选区补洞 + 覆盖层旧线修复）

### A. 定位
- 旧诊断 `V0126Diag`：选 `1_tuned_195219` 最大岛（Hair_Back `#19`，5,194 三角形，880,381 覆盖度/884,794 非零）→ 找到 **6 个封闭孔洞**（5 个 4–6px + 1 个 103px/33×11px）；孔洞中心 (0.3306,0.5103) 无任何岛覆盖、离最近 UV 边 2.2px → 纯网格 UV 空隙，不是独立/重叠岛；光栅化漏空并在图层面板/画布产生内圈蚂蚁线。点击孔中心旧版靠 3px 吸附（可选中但>3px 会死角）。
- 覆盖层：`RebuildSelectionOverlay` 原只在 `recomputeEdges=true` 清空像素；10Hz ants tick 传 `false` 只重画旧边索引；未检测选区数组/尺寸变化；`DestroySelectionOverlay` 未清来源。

### B. 实施
- `MaskSelection`：`FillEnclosedHoles`（bbox 4-连通外部泛洪 + 扫描线栈 + 1bit visited；只把未达 128 且不可达边界的内部像素填 255；按覆盖 bbox 泛洪）；`RasterizeUvTriangles` 记录覆盖 bbox 并调用；`selectedCount=CountSelected`。
- `SelectUvIslandAt`：直接命中 → 3px 吸附 → 最近岛（≤64px）填实掩码 fallback（`cachedMask` 复用；提示“内部空隙已填实”）；外部空白仍不选；独立/重叠岛仍直接命中（重叠取最小）。
- `Tools.RebuildSelectionOverlay`：`_selectionOverlaySource/_selectionOverlayMaskW/H`；引用/尺寸变化强制 recompute；**每次重建 `Array.Clear`**；`DestroySelectionOverlay` 清来源；`_selectionEdgeIndices` 仅在 recompute 时重建。
- 版本 `0.12.6`；文档/许可/测试同步。

### C. 验证与结果
- `V0126Probe` **15 项 PASS**：大岛 884,917 非零/880,548 覆盖度/0 孔洞/177ms；旧孔中心点击=大岛；空白不选；覆盖层 5 状态+快速 1..8+ants tick(false) 全部 exact（stale=0/missing=0）；归零=raw；相邻小岛相交=0；+2 填充只选区内（917,940 in/0 out）→Undo 恢复；合成环形深孔 fallback（167,529）；孔内独立岛 #101（1,681）；重叠岛 #102（1,681，取最小）。
- 真实鼠标：大岛 880,548 像素仅外轮廓（无内圈）；+2 → 908,920 单轮廓；截图 `v0126_ui_big.png`、`v0126_ui_big_expand2.png`（内部）。
- 生产自检 23+6 PASS；`compile_check` 0 error；控制台 0 error；用户数据恢复。

## v0.12.5 轮次（靶标光标 / 界面精简 / 边缘拓补）

### A. 需求与取舍
- ① 快速选择圆圈不适合“点击 UV 区域” → 改靶标光标（四角括号+中空十字准星+中心点+`UV` 标签；黑底描边/亮青内线；固定屏幕尺寸；颜色模式保留圆圈）。UV 模式工具选项隐藏颜色笔刷/容差控件。
- ② 图片/PSD 说明过长 → 缩为两行；保留拖入/空文档/已有文档/哈希去重关键提示。
- ③ 移除“载入已有蒙版/图片”分区（对象框+载入按钮+`_loadMaskSource`）→ 保留底层 `LoadMaskCopy`；拖入图片路径 `HandleFileDragAndDrop`/`ProcessDroppedFiles`/`ImportImageFromFile` 不动。
- ④ 实时预览二选一：评估方案二（默认开启+开关收进设置）需改设置窗、默认开启会覆盖场景材质、per-document 状态需迁移；**选方案一**：保留开关/模式/刷新，但压成 3 行（开关+刷新 / 内容 / 紧凑状态），说明收进 tooltip；切换标脏并随 `.mpmask` 持久化（`realtimeEnabled`/`realtimeMode`）。
- ⑤ 边缘拓补：快速选择选项“新建/加选/减选”下方加滑杆 0–32（默认 0）+归零；仅对快速选择生效；扩展现有选区而不改其它工具选择语义。

### B. 实施
- `MaskSelection.ExpandSelection`：3-4 chamfer 距离变换（两遍 O(N)）+ 外缘 AA 覆盖度；原选区覆盖保留；r0 返回副本；1 字节/像素；上限 32px。
- `SelectionTools`：`_quickExpandPx` + `ApplyQuickSelectionResult`（先对未拓补基合并加选/减选得到 `_quickExpandRawFinal`，再统一 Expand；`_quickBaseUnExpanded`/`_quickExpandApplied` 跟踪）；`RecomputeQuickExpandedSelection` 走 `ApplySelectionResult`（重写选区、count、蚂蚁线 overlay、Repaint）；`SetQuickExpandPx` 仅当选区仍为最近快速选择结果时实时重算；`CurrentSelectionAsRawBase` 衔接加选/减选；`ClearQuickExpandContext` 在取消选区/重置；`DeselectSelection`/`ResetSelectionAndPen` 清理；颜色快速选择同样走拓补；UV/颜色模式提示与选项条件显示；`DrawUvQuickCursor`（EditorGUI.DrawRect 双描边线条+`UV` 标签）+ `IsUvQuickPointerMode`。
- `RealTimeMaskPainterWindow.cs`：`DrawCanvas` 在 UV 模式绘制靶标光标、否则原圆圈；`DrawLeftPanel` 图片/PSD 说明缩短、删除载入分区；移除 `_loadMaskSource` 字段（ColorLayers/main/clear 引用同步）。
- `RealtimePreview.cs`：`DrawRealtimePreviewOptions` 精简为 3 行；`SetRealtimePreviewEnabled/Mode` 置 `_dirty=true`（持久化）。
- `_quickExpandPx` 上下文失效：选区引用不等于 `_quickExpandApplied` 时不改当前选区，只作用下次；`归零` 精确恢复未拓补选区。

### C. 验证与结果
- `V0125Probe` **8 项 PASS**：Expand r0/r1/r2/保留；UV 拓补 0→1→3→0 选区==Expand/覆盖层 hash 变/统计同步；+2px 填充仅选区内（1,119 新像素）→Undo 逐字节恢复；加选/减选统一外扩（union→+2；Alt 减 A 后 +2/+4/归零）；颜色模式拓补；上下文失效；实时预览 mode/开关持久化；移除载入 UI + `ProcessDroppedFiles` 32×24 PNG 成默认底图层（`LoadMaskCopy` 保留）。
- 真实鼠标/界面：靶标光标、点击高发撮（97,125）→+2px 100,766（+3,641）蚂蚁线外扩、顶部/左栏统计同步；左栏精简/实时预览 3 行；1818×1000 布局；截图 5 张（内部）。
- 生产自检 23+6 PASS；`compile_check` 0 error；控制台 0 error；用户数据恢复。

## v0.12.4 轮次（快速选择：UV 区域/发撮一键选蒙版）

### A. 问题
- 头发贴图由很多撮组成；用画笔/钢笔逐笔描一撮效率低。用户要求：贴图带 UV 网格时，快速选择单击某撮即按 UV 边缘选中该位置所在 UV 区域，生成可继续编辑的蒙版选区，能区分相邻发撮，现有绘制/图层/撤销正常。
- 现状：快速选择只有颜色种子聚类（`MaskSelection.QuickSelect` + 按住涂抹），无法利用 UV 网格；UV 线框仅用于显示（`BuildUvWireframe` 只存 1024² 线纹理，未保留三角形/岛结构）。

### B. 设计取舍
- 方案 1（屏幕/线框图像泛洪）：依赖 1024² 线框颜色，线细易漏、抗锯齿/重采样会糊边，且无法区分共享 UV 边界的相邻岛 → 不采用。
- 方案 2（网格 UV 岛）：直接读 `_uvRefs` 的 mesh/submesh UV+三角形，按**网格顶点索引边**连通聚类为 UV 岛；点击三角形命中→所属岛；重新在画布分辨率光栅化 → 与 UV 边缘一致、可抗锯齿、内部共享边不产生缝。选方案 2。
- 方案 3（颜色/纹理分割）：不是用户要的“UV 边缘”；保留原颜色快速选择作为无 UV 回退/显式模式。
- 取舍：按 UV 岛（连通 UV 区域）而非单三角形；同网格内相连且无 UV 缝合的多股发丝属于同一岛（Hair_Back 5,194 三角形大岛），这是 UV 数据能给出的最细“UV 区域”，已在限制中如实说明。

### C. 实施
- `MaskSelection.cs`：新增 `UvTri`、`PointInTriangle`、`PointToTriangleDistancePx`、`RasterizeUvTriangles`（2×2 超采样并集；覆盖率 0/64/128/191/255；内部边不漏缝；超出画布裁剪；退化/NaN/Inf 跳过）。
- `SelectionTools.cs`：`_quickUvMode`（自动/UV区域/颜色）默认自动；`UvIsland`/`UvIslandSet` + `EnsureUvIslandSet`（按 ref 读 `mesh.uv`+`GetTriangles`；边连通；上限 300k 三角形；缓存）；`SelectUvIslandAt`（点击命中/多岛取最小/3px 吸附/空白提示）；`HandleQuickSelectionMouseDown` 在 UV 模式拦截（不启动拖动）；`ApplySelectionResult` 增加 `detail` 与 `hardSubtract`；工具选项 UI 与操作说明。
- 缓存失效：`BuildUvWireframe`（贴图切换/重新扫描）与 `ClearMask` 调用 `InvalidateUvIslandSet`。
- UI：工具提示、UV 状态行、快速选择选项说明更新。
- 兼容：颜色模式/无 UV 回退保持原路径；选区走现有覆盖度/加选/减选/蚂蚁线；填充/画笔等撤销不变。

### D. 验证与结果
- `V0124Probe` **16 项 PASS**：50 岛构建 47–50ms；岛点击 17–19ms；最大岛 160ms；选区逐字节等于岛光栅化；相邻岛相交=0；空白不选；0.71px 外吸附；Shift 加选；Alt 硬减选（被减岛相交=0）；UV 选区填充只改选区内、Undo 恢复；颜色拖动/无 UV 回退；512² 贴图 60 岛。
- 真实鼠标：小发撮 → 岛 #7/128 三角形/7,059 像素；高发撮 → 岛 #43/964 三角形/97,125 像素；蚂蚁线贴合 UV 边缘；填充前景生成白色蒙版；真实 Alt+Z 撤销；截图 5 张+岛图（内部）。
- 生产自检 23+6 PASS；`compile_check` 0 error；控制台 0 error；用户数据恢复。

## v0.12.3 轮次（所选贴图/图片=默认底图层，可编辑）

### A. 问题与用户确认
- 用户截图：贴图列表选中 `1_tuned_195219`，图层面板却是空白 `图层 3`；用户要求“选中的图片应在图层面板作为默认底图”。确认方案：**直接把默认图层内容设为所选贴图**（图层面板缩略图=贴图、可直接画/擦/变换；不再有独立底图；黑白蒙版/仅黑白预览包含贴图内容）。
- 复现：v0.12.2 中选贴图=独立底图 + 空白图层（图层面板不显示底图）；`设为底图/空文档图片`也是独立底图或透明层；旧 autosave 为“底图 `1_tuned_195219` + 空白图层 3（2048²）”。

### B. 设计取舍
- 方案 1（仅显示只读“底图”行 + 转层按钮）：不改变蒙版/预览语义，但不能直接编辑贴图，与用户确认的方案不符。
- 方案 2（默认图层内容=所选贴图）：符合“图层面板中显示贴图、直接编辑”；代价是默认底图层进入图层合成，黑白蒙版/仅黑白预览包含贴图内容（用户确认接受）。
- 方案 3（底图行可选中直接改底图像素）：导出/预览/撤销路径复杂，且底图不算图层，不符合“默认图层”。
- 选方案 2：新增 `MaskLayerNode.isBaseLayer` + `_baseIsLayer`；默认底图层是普通像素层；`_basePixels` 降为“原图参考”（吸管/魔棒/快速选择优先读取默认底图层当前像素）；合成/导出/实时预览/PSD 在 `_baseIsLayer` 时不再叠独立底图。

### C. 实施
- 选贴图/同贴图/缓存恢复：`EnsureSelectedTextureAsDefaultLayer` 复用空白默认层（如“图层 1/图层 3”，替换为贴图内容）或新增最底默认层；已有默认层不覆盖用户编辑；旧版丢失 `isBaseLayer` 标记时按贴图像素匹配认领。
- 旧工程/自动保存：`FinalizeLoadedBaseAndLayers` 在目标贴图重连后判定——底图≈关联贴图 → 迁为默认底图层（复用空白层/新增最底），其它层保留；底图=导入图片/PSD/无关联贴图 → 保持独立底图。旧 v0.12.1/v0.12.2 副本验证迁移成功。
- 图片路径：`CreateDocumentFromImageBase` 默认层=图片；`ApplyImageAsBase` 拆出 `ApplyImageAsBaseReplaceCurrent`（弹窗“替换”分支与探针共用，避免探针弹窗）替换默认底图层；`设为底图…`/拖入空文档=默认底图层；已有文档 `添加图片…` 保持 v0.12.1 语义。
- 合成去重（关键正确性）：GPU `TryComposeVisibleGpu` 强制 `includeBase=false`；CPU `TryGetBasePixel` 在 `_baseIsLayer` 返回透明；`BuildVisibleCompositePixels`（可见合成）与 `BuildExportPixels(true)`（仅图层）在 GPU/CPU 上逐像素一致（max=0）；实时预览 GPU/CPU 一致（mode 1/2 在 `_baseIsLayer` 下不额外缩放/压暗）；PSD `IncludeBase=false`。
- 参考像素：`ReferenceCanvasPixels`/`TryGetReferencePixel`；`MagicWandSelectAt`/`QuickSelect`/吸管原图与合成回退改用参考；`_basePixels` 仅作 fallback。
- 持久化/缓存：`ProjectManifest.baseIsLayer`、`ProjectLayerRec.isBaseLayer`、`CachedDocument.baseIsLayer`；`_baseIsLayer` 时 `hasBase=false`（不写独立底图段），加载按 `targetGuid/targetPath` 重建参考底图；旧版本打开新工程可正常显示/导出（无底图 + 贴图层）。
- UI：选贴图/添加图片/设为底图/拖入提示、实时预览说明、对话框文案更新；旧 autosave 迁移后图层面板显示 `1_tuned_195219`（原“图层 3”位置）。

### D. 验证与结果
- `V0123Probe` **20/20 PASS**（新贴图默认层/名称/选中、合成不重复 GPU/CPU max=0、底图层绘制+撤销、参考/魔棒、保存/加载往返、A/B/A 缓存、场景实时预览 GPU==CPU max=0、旧 v0.12.2/v0.12.1 工程迁移、图片新建/`ApplyImageAsBaseReplaceCurrent`、PSD 导出）。
- 真实鼠标：旧 autosave 迁移后图层面板显示贴图层；在默认底图层绘制（undo=1、dirty、像素和 479,752,946→475,506,378）；真实 `Alt+Z`（undo=0、像素和恢复）；截图 3 张（内部）。
- 生产自检 23+6 项 PASS；`compile_check` 0 error；Unity 刷新 0 error；PSD codec 11 文件未改。
- 用户数据：测试前备份 `MaskPainterProjects` + `Assets/MaskPainter`；交付前恢复（`autosave_e1d63` 恢复原始 724,798 B：底图 1_tuned_195219 + 空白图层 3）。测试期间曾因自动保存 tick 覆盖 autosave，后续探针关闭自动保存并已还原。

## v0.12.2 轮次（画笔卡顿/间断 + 钢笔拖拽调曲线 + 选贴图底图）

### A. 画笔快速滑动卡顿/间断
- 复现/量化：读取用户 2048² 文档副本（2 图层，选区 14643 像素，实时预览开）做基线：单事件 `PaintAt` **48.4ms**（p95 65.1ms），其中画布全量预览（GPU 合成 + 2048² 层贴图上传）约 56.8ms；无选区/关实时仍 47.5ms。连续性：一次跳跃 > `radius*6`（r=24 → 144px）时 `PaintUV` 直接单点落笔 → 200px 跳跃仅 5/40 采样有像素、内段 25/25 空白；真实鼠标 6 步快速横滑只画出 2 个孤立点、中间 1517px 空白。
- 根因：① `PaintUV` 的 `dist > radius*6` 截断；② 每个鼠标事件同步做整张 768² GPU 合成 + 整层 2048² 贴图上传 + 回读；③ 绘制内核逐像素 `sqrt + smoothstep` + 通用 source-over；④ 拖动期间 `OnEditorUpdate` 仍以 10Hz 重建选区蚂蚁线并重绘。
- 方案取舍（预览）：
  - 方案 1：降低重算分辨率/跳帧（会牺牲清晰度/跟手性）；方案 2：每次拖动只做 GPU 局部合成（仍需上传整层贴图，根治不了 2048² 上传）；方案 3：拖动期间脏区增量 CPU 重算预览像素 + 小区域上传，松手后全量 GPU 精确刷新。选 3：GPU 合成/上传只在松手后做一次，拖动期间每事件只重算笔段 bbox 映射到的预览像素（约 20×20~60×60），并对预览贴图用 `SetPixels32(x,y,w,h)` 局部上传；CPU 合成公式与全量 CPU/GPU 已验证 max≤1；松手 40ms 后全量 GPU 刷新，最终画面与旧版精确一致。
  - 增量实现：`UpdateStrokePreviewIncremental(prevUv, uv, hasPrev)` 由 `PaintAt` 在 `_strokeActive` 时调用；画布：脏区→预览像素范围（`px0..` 保守 ±1）→`RecomputePreviewPixelsRange`（复用抽取的 `ComputePreviewPixelCpu`）→`SetPixels32(rect)`；实时预览：`UpdateRealtimeIncremental` 累积画布脏区（`_realtimeDirty*`），50ms 节流 `ApplyRealtimeIncrementalDirty`（`ComputeRealtimePixelCpu`，小区域上传 + `SceneView.RepaintAll`）；`OnStrokeEnded` 在 MouseUp 时落地脏区并安排 40ms 后全量刷新；`OnEditorUpdatePreviewTick` 驱动；`FlushRealtimePreviewPending` 在拖动中只落地增量、不触发全量。
  - 验证：`V0122VerifyProbe` 4 显示模式 + 选区：增量 vs 全量 CPU max=1、增量 vs 全量 GPU max=1；实时预览增量 vs 全量 CPU/GPU max=1、changedPx=21095；松手延迟刷新标志正确。
- 方案（连续性）：`PaintUV` 删除 `dist > maxInterp` 的单点分支；任意 `dist > 0.01` 都按 `steps = ceil(dist / (radius*0.2))`（clamp 1..4096）插值；小跳跃行为与原版相同；大跳跃一次性插值步数适增（r=24、跳 1600px ≈ 333 步，实测 47ms；常规 100–400px 3–12ms）。为了把单步成本压低，`MaskPainterBrush.StampAt` 改为：按 (radius,hardness,strength) 缓存径向 alpha LUT（`d²` 整数索引）；透明底直接写色/透明→color；满覆盖直写；同色不透明跳过；橡皮擦满擦直写透明；其余内联 source-over（与 `SourceOver` 同公式/同取整）。自检 `BrushSelectionClip` 边界 a=128 精确通过。
- 顺带修复（GPU 映射）：在对比 CPU/GPU 预览时发现 2048→768 预览有 ~80,320 像素差 1 格、最大 141；定位为 shader `floor(uv*out)`→浮点除法在整数边界少 1 像素。BASE/LAYER/TRANSFORM 统一改为整数精确映射 `min + (2*px+1)*bw/(2*out)`（与 CPU 预览/实时预览映射一致）；修复后 `Direct GPU base vs base nearest diffPx=0`，预览 CPU vs GPU max=1。
- 最终实测：1a avg **3.7ms**（旧 48.4ms，≈13×）、1b 4.5ms（旧 49.0）、1e 6.3ms（旧 38.4）；6 档跳跃连续性 40/40；真实鼠标快速横滑 1570px 连续 0 断点（旧版 2 点/1517px 空洞）。

### B. 钢笔：拖动锚点/重合点拉手柄调曲线 + 拖段弯曲线
- 复现：闭合后 `HitTestPen` 能命中最后锚点/手柄（v0.12.1 已修），但拖动已有锚点只是移动位置，不能像 PS 钢笔那样拉出方向手柄来弯曲最后一段；点击/拖动闭合路径的最后一段会被当成“开始新路径”新增锚点（`NewAnchor`）；首尾重合且无手柄时无任何手段拖动调曲线。
- 方案：① 普通拖动锚点/重合点 = `PenDragKind.AnchorCurve`：`handle = uv - anchor.pos`，对称写 `outHandle=handle, inHandle=-handle, smooth=true`（Alt 单侧则反向手柄归零）；`Ctrl+拖动` 保留 `Anchor` 移动；点击起点闭合且末锚与起点重合时按 Ctrl 状态 arm `AnchorCurve`/`Anchor`。② 新增 `PenDragKind.Segment` + `HitTestPenSegment`（仅已闭合路径、且 `_penCurrent.Count==0`）：鼠标到段折线（16 采样）距离 ≤6px 且未命中锚点/手柄；后画/最后段优先；拖动时 `delta=uv-startUv`；直线段先取 1/3 共线控制点再整体 `4/3*delta`（中点精确跟随），平滑锚点保持对称；`CancelPenEdit` 恢复两端手柄/平滑标志并弹出本次 undo；拖动不改变锚点位置、不新增锚点。③ 工具提示/闭合状态文案更新。
- 验证：`V0122Pen2Probe` 13/13 PASS（拖最后锚点拉手柄、Ctrl 移动、拖 A 入手柄、拖最后段、段取消恢复、直线段拖段/拖锚点、重合点拖/ Ctrl 拖/拖手柄、Alt 收手柄）；真实鼠标三场景（锚点/最后段/重合点）均验证并截图；undo 计数与状态正确。

### C. 选贴图底图修复
- 复现：`SetTargetTexture` 开头 `if (texture == _targetTexture) return;`；当底图被 `设为底图…`/工程内嵌/PSD 替换成其它图片（`_baseSource=ImportedImage`）后，再点贴图列表的同一贴图无任何反应，底图不变；另 `EnsureBasePixels` 只按长度判缓存，未校验 `_basePixelsFor` 是否当前贴图。
- 实现：① 同贴图分支：若 `_baseSource != TargetTexture` 或 `_basePixels` 长度/`_basePixelsFor` 与当前贴图不一致 → 强制 `_baseSource=TargetTexture`、`InvalidateBasePixels`、`UpdateMaskPreview`、`ApplyRealtimePreviewIfNeeded`，底图变化时 `_dirty=true`；② 切换贴图：`_targetTexture` 更新后立即 `_baseSource=TargetTexture`；缓存恢复/新建文档后调用 `ForceBaseFromSelectedTexture()`（重建底图并刷新画布/实时预览）；③ `EnsureBasePixels`：`ImportedImage`/`None` 保持，`TargetTexture` 必须 `_basePixelsFor == _targetTexture`，否则重读。
- 验证：`V0122Pen2Probe` BASE 3/3（A→B→A diff=0；导入底图后重选当前贴图恢复 diff=0；A 编辑→B→A 图层保留且底图=A）；真实鼠标点击贴图列表切图 diff=0；未破坏 v0.12.1 的“添加图片作为选中图层底图”与 `设为底图` 行为。

### D. 回归与工具
- 生产自检 23+6 项重跑 PASS；`compile_check` 0 error；Unity 刷新 0 error；v0.12.2 探针全 PASS；真实鼠标画笔/钢笔/贴图三类交互验证；截图与日志存内部证据（不发布）。
- 版本：`AppVersionLabel=0.12.2`、窗口标题/注释/文档/包名同步；`.mpmask`/PSD 格式与 `MaskPainter.v012.` 设置键不变；PSD codec 11 文件未改；`Editor/` 仍 45 文件。

## v0.12.1 轮次（四项交互/渲染修复）

### A. 变换过程实时渲染
- 现状：变换中画布只叠加源纹理（`DrawTransformLayerAndHandles` 用 `_transformSourceTex`），未参与图层混合/透明度/其它层/底图；场景实时预览只在 `UpdateMaskPreview()` 触发，拖动事件不调用；确认后才重采样写回。→ 用户看到“贴图不实时渲染”。
- 方案取舍：① 每次拖动重新 GPU 重采样整层到临时 RT；② 在合成 LAYER pass 内做逆变换采样。选 ②：零额外纹理分配、零层贴图重传（缓存/显存预算不变）、与现有混合/不透明度/底图公式天然组合，拖拽只更新 uniform（目标中心/尺寸/角度）。
- 实现：`MaskGpuCompositor`/shader LAYER pass 增 `_UseTransform/_TfCenter/_TfSize/_TfAngle/_SrcSize`；4-tap 预乘 alpha 双线性（与 `ResampleTransform` 的 TRANSFORM pass/CPU `SampleFlatBilinear` 同公式）；`MaskGpuLayer` DTO 增 useTransform/tf*；`GetVisibleLayersBottomToTop(bool includeTransforming)` 使预览/实时预览包含变换层而导出/可见合成默认排除；CPU 回退将 `CompositeLayersAt/CompositeOverBaseAt` 的取像素改为 `TryGetCompositingPixel`→`TryGetTransformSample`；预览 bbox 用 `TryGetTransformedLayerBounds` 纳入实时目标范围；变换框不再画未合成贴图，只画边框/手柄/中心点。
- 刷新：`UpdateTransformLivePreview(force)` 约 30ms 节流（`_transformPreviewLastUpdate`）；拖动分支每次调用；鼠标松开/确认/取消强制刷新；`UpdateMaskPreview()` 同时刷新画布与 `_realtimePreviewTexture` + `SceneView.RepaintAll`。
- 实测：变换中画布/场景 realtime 预览 GPU vs CPU **max=0**（589,824 px / 1024²）；场景 realtime 贴图 changedPx=13,222；确认后结果与预览一致（移动整数像素 bounds 精确一致）。CPU 回退（`ForceCpuForTest`）同结果。

### B. 图片作为选中图层底图 & 多图层同时变换（统一模型）
- 先建立 `TransformLayerSnapshot`（层/像素/bounds/opacity/blend）与统一变换模型：
  - `_transformLayers/_transformSnapshots`（变换起点状态）、`_transformCancelSnapshots`（取消恢复目标）、`_transformUndoSnapshots`（确认时推入的一次性撤销快照）；
  - `_transformUnionOrigCX/CY/W/H` 记录原始并集框；每层目标中心/尺寸由统一框缩放/旋转推导（`GetLayerTransformTarget`）；`ComputeLayerTargetBounds` 得各层目标 bbox；`ResampleTransformLayerPixels` 用快照像素独立重采样（GPU 优先，CPU 回退）。
- 多选/分组：`CollectTransformableLayers` 取顶层选中（`GetTopLevelSelectionInDisplayOrder`），分组递归展开像素子层，跳过空层/全透明层（`IsLayerEffectivelyEmpty`：新建层是画布大小全透明缓冲，必须识别，否则空层变换框会是整张布）；`ToggleTransform`/`BeginTransformForSelection`；确认后保留原选择（分组可连续整组变换），active 指向首像素目标；单层走同一路径（再次 `Ctrl+T` 确认）。
- 撤销：`UndoState.pixelSnapshots`（含层/像素/bounds/opacity/blend）；`UndoLast` 恢复全部层；`EstimateUndoBytes` 计入内存预算；确认前校验单层 1.2 亿/合计 1.6 亿像素上限；取消恢复全部快照；新层导入路径保留原结构撤销/移除层行为。
- 图片入选中层：`ImportDecodedImage` 优先目标 = 当前活动选中像素层（`_activeLayer`，须在选中集合内）→ 选中节点；空层直接设 bounds=居中图片尺寸 + 像素=图片；非空层与居中图片矩形取并集，逐像素“原内容 over 图片”（保留原内容在上层，图片作底图）；`BeginTransformImportIntoLayer` 以 postImport 为变换起点、preImport 为取消/撤销快照 → `Esc` 恢复导入前、确认后 `Alt+Z` 一步回导入前（取消不产生多余撤销）；多选只作用 active 层并 `SelectOnly(target)`；无可用像素层回退 `AddImageLayer`。`LoadMaskCopy` 增加目标选择（活动像素层/选中节点，分组提示）与其它层不动。
- 保存交互：`EnsureTransformCommittedForIO` 接在 `SaveCurrent/OpenSaveAsDialog/OpenExportDialog`（变换中保存先提交，失败中止）；`ClearMask/CreateMask` 清理变换态；`_transformSourceTex` 不再创建/绘制（兼容字段保留 null）。
- 测试：`V0121Probe` 多图层/分组/旋转缩放/撤销/取消/保存/图片入层/多选/`LoadMaskCopy` 全部 PASS；修正若干探针自身预期/口径错误（0.5×+30° 的 bbox 应为 47×47 而非 >60；多选时“当前层”应以 active 为准，故把应用目标规则改为优先 active 而非最后选中节点；`LoadMaskCopy` 撤销恢复是克隆数组，测试应以像素内容而非引用比较）。
- 边界回归：`CollectTransformableLayers` 最终只保留“无选择时回退 active”；已有选择但选中项全为空层/空分组时返回空并提示，避免把未选中的 active 卷入变换。`V0121EdgeProbe` 3/3 PASS（空分组→0 目标/不启动变换；active 与选中不同→只变换选中层）。

### C. 钢笔闭合后最后/重合锚点可拖动
- 根因分析：直接 API 测试显示闭合后非重合最后锚点本来可拖（拖拽/撤销正常）；用户痛点集中在“重合/闭合手势”——① 首尾锚点重合时 `HitTestPen` 按最近且先遍历索引取胜，命中的是首锚点而非最后锚点；② 点击起点闭合时 `HandlePenMouseDown` 立即 `CloseCurrentPenContour(); return;`，若保持按下继续拖（PS 式闭合手势），拖动被忽略；③ 手柄与锚点同半径时手柄可能抢命中。
- 修复：`ConsiderPenHit` 统一命中评分：当前未闭合路径（c=-1）> 后画闭合路径（更高 c）；锚点 > 手柄；距离差 ≤0.75px 视为重合按“更高索引/最后锚点”优先；锚点/手柄半径不变。闭合时若最后锚点与起点距离 ≤ `PenSnapPixels`：闭合后 arm `_penDragKind=Anchor` 到最后锚点（带 offset/起始值），同一手势继续拖动即可移动最后锚点；不移动则无改动；非重合闭合保持原行为。`CloseCurrentPenContour` 提示更新；工具选项文案压缩为两段（避免左栏过长）。
- 真实鼠标验证：窗口 125% DPI 下 GUI 坐标×1.25 映射到屏幕后，拖动闭合路径最后锚点 `(0.330,0.500)→(0.380,0.580)`，undo 8→9；首次坐标未映射时落空新增当前路径锚点（符合未命中=加锚点），确认命中后正确。

### D. 回归与工具
- 生产自检两套重跑 PASS；`compile_check` 0 error；Unity 刷新 0 error；开发探针 26/26 PASS；实拍 3 张自绘合成图（内部证据）。
- 版本：`AppVersionLabel=0.12.1`、窗口标题/注释/文档/包名同步；`.mpmask`/PSD 格式与 `MaskPainter.v012.` 设置键不变；PSD codec 11 文件未改（冻结哈希保持）。

## 0. 调研 → 规格（开工前）
- 调研现成方案/格式：psd-tools（MIT）、ag-psd（MIT）、Paint.NET PSD Plugin/PhotoshopFile（MIT）、Adobe PSD 规范；Unity 无内置 PSD 读写；避免 GPL（GIMP/ImageMagick 等仅作行为参考，不引入）。
- 真实 PSD 样例只读调研：paizi1（ColorOverlay 单层）、paizi 文本+隐藏、qigai（智能对象+剪贴+效果）、hc_src（文字效果+调整+蒙版）、Nemu（39 层/调整/效果/组）、kipfel（124 层/54 调整）、SIf（19 组）、bridge.psd（840 MB 极端）。
- 确认规格：默认撤销 512 MB / 100 步；HUD 画布右下角直显、无点击详情；自动保存默认 10 分钟；GPU 优先级 GPU 优先（默认）/自动/CPU 优先；PS 式保留画布外像素；PS 仅开发期验证/夹具（运行时不调用）；只使用开源成熟技术、不侵权。

## 1. 核心/图层/合成/显示
- 图层从“单画布像素数组”改为 `MaskLayerNode.{x,y,w,h,pixels}`（左下原点、行 0=底部；可超画布）；`CompositeLayersAt/CompositeOverBaseAt` 支持可变 bounds；`BuildVisibleCompositePixels` 覆盖 `画布 ∪ 可见层 bounds`；预览画布外压暗。
- 缩放 2%–6400%、Ctrl+0/Ctrl+1、空格/中键平移、bbox 预览；`PreviewSize=768`、`MaxMaskSize=8192`。
- `MaskBlend`：W3C/PS 公式，premultiplied float 累加，PSD 4 字符键（`div `/`idiv`/`smud`/`lddg`/`lbrn`/`fsub`/`fdiv`/`hue `/`sat `/`colr`/`lum `/`dkCl`/`lgCl`），20 分离 + 6 非分离；`pass/diss` 不支持。
- 修复 SoftLight 公式（cs≤0.5 直接返回 d，之前错误地再叠加）——CPU/GPU 同步修正。
- 自检/探针：CoreProbe 19 项、ImageProbe 22 项、UndoProbe 16 项全 PASS。

## 2. 工程 IO / 保存 / 导出 / 自动保存 / 设置 / 场景锁
- `.mpmask`（MPK1）：JSON manifest + Deflate 分段（base→层先序→选区）+ SHA-256；原子写 + `.bak`；支持画布外、组、opacity/blend、选区、设置、target GUID。
- 保存规则：`Ctrl+S` 覆盖当前/无当前按默认格式；`Ctrl+Alt+S`/`Ctrl+Shift+S` 另存为；`导出…` 导出副本；`导出到电脑…` Downloads；`ExportWithRequest` 统一入口；另存工程/PSD 成为当前、PNG/JPEG 不改当前。
- 自动保存：`.mpmask` 原子更新 + `.bak`、清脏、底部 `自动保存 HH:mm:ss`（修复被清空）；PSD/未保存只写恢复点、PSD 不变；空闲触发；恢复扫描排除当前；底部恢复条改为 3 行（信息/说明/右对齐 `恢复` `忽略`）——修复按钮被文本挤出。
- 场景锁：第一版直接 `RebindShortcut(…, empty)` 在默认只读配置上抛 `Cannot rebind shortcut on read-only profile`；改为临时可写配置；固定名 `MaskPainterSceneLock` 删除后 `IsProfileIdValid` 仍 true 导致 `Profile not available`；再改为每次唯一短名（`MPLock<HHmmss><rand4>`，字母数字；下划线/长名触发 `Invalid profile id`）；临时配置继承当前快捷键；解锁切回 + 删除 + 下次按前缀兜底；启动/重载/退出清理；失败如实提示。真实 `Ctrl+S` 锁下验证。
- 空状态保存残留：`ClearMask`/`SetTargetTexture` 重置当前文件/保存时间/反馈/恢复路径。
- 设置窗：场景锁标签截断 → 短标签 + 说明行；GPU 说明改为实际覆盖范围（PSD 调整/烘焙 CPU）。
- ProjectProbe 15 项、FlowProbe 16 项全 PASS；真实 Ctrl+S/Alt+S/Shift+S 验证。

## 3. 图片 / 拖放 / 变换
- PNG/JPG（Unity ImageConversion）+ TGA（未压缩/RLE 真彩/灰度）+ BMP（24/32 未压缩）纯 C#；输出 RGBA 左下原点。
- 复制/去重：SHA-256 内容去重、同名不同内容 `_1`；导入规则（空文档→底图新工程；已有→新层居中+变换；设为底图→新工程/替换底图）；缩略图按层内容 fit 含画布外。
- 变换：四角/边缩放、框外旋转、框内移动、顶栏/Enter/Esc/Ctrl+T；确认时半浮点 GPU 或 CPU 双线性（premul alpha）；可负/超画布；撤销新层/已确认层；变换中预览跳过原层，绘制矩阵预览 + pasteboard。
- ImageProbe 22 项 PASS；实拍变换 demo/confirmed。

## 4. 撤销预算
- 64×64 分块写时复制（tile）；选区操作只捕获选区 bbox；整层/结构/变换轻量或整层快照；预算裁剪（步数/内存双上限，淘汰最旧）；`TrimOldUndoHalf` 清理保留较新一半；警告条 ≥75%/≥95% + `清理旧撤销`；工具栏 `撤销 ×N/max`；`Alt+Z`（菜单 + 窗口）撤销，无重做（避免与 Unity Ctrl+Z 冲突）。
- UndoProbe：105 笔触→100 步/2.48 MB（整层约 400 MB）；64 MB→15 步/63.8 MB；清理→7 步/29.8 MB；选区填充 36 tiles/579 KB；警告/淘汰/整层撤销 PASS。实拍警告条。

## 5. PSD 模块（子代理 `psd-codec` + 集成迭代）
- 纯 C# 11 文件约 7.1k 行；Reader/Writer/Rasterizer/Adjustments/Effects/Descriptor/Json/Blend/Binary/Types/Codec；无第三方运行时依赖。
- 迭代发现与修复（集成侧 + 子代理）：
  1. `0x4D50` 标记：`ParseImageResources` 未赋 `BaseMarkerResource` → 回导 `HadBaseMarker=false`；修复后 marker/base/回导全通。
  2. `ExistingDocumentHasBase=true` 仍抽底图 → 语义改为不抽（Base=null，全层保留）；前端 `FoldBaseBackIntoRoots` 幂等兜底。
  3. Nemu 未剪贴调整“已烘焙到下方 0 个图层”：`ProcessContainer` 后未把像素链加入 `processed`；修复后 Nemu mean 28.99→**1.10**。
  4. 合成图比较方法：RGBA 透明区 RGB 无意义 → 预乘+alpha 比较；RGB 合并图背景可能非白（248）→ 只比宿主有内容像素；paizi1 181→0、paizi 文本 62.9→0。
  5. 导出/回导：`ClippingAlphaApplied` 防剪贴二次裁切（kipfel changedPixels 5728→0）；合并图白底 matte 反算/写出；PS 重存丢标记已知。
  6. 效果/调整：剪贴链在基底效果前、效果 knockout/描边顺序、线性渐变几何投影、形状 SoCo/GdFl 覆盖、全局光角度 `0x040D`、组效果扁平化；hc_src 0.525、sw12 0.223、Nemu 1.10、kipfel 0.349（codec 独立）/0.259（集成）。
- 集成探针：PsdProbe 13 项、PsdExtProbe 14 项 PASS；PS 2023 打开我们的 Nemu/paizi 导出；子代理 PS 夹具/PS 生成调整层证据。
- 性能：kipfel 导入约 15.4 s（含界面预览/缩略图）、导出 2.1 s；SIf 56 层导出 14.1 s（超 GPU 贴图预算回退 CPU）；qigai 3.3 s/1.9 s；Nemu 0.9 s/0.5 s；子代理 codec 独立 kipfel 2.72 s/526 MB。

## 6. GPU 加速
- 第 1 轮：8-bit ARGB32 中间 RT；10 层极端混合对照 max 9；preview 因缩放采样差异 max 237 → 失败。
  - 修正：`ARGBHalf` 中间 RT + 最终 `ARGB32` COPY 单次量化；`float4` 全精度；每帧像素中心采样；`_OutRes` 整数像素映射对齐 CPU 最近邻；SoftLight 公式修正。
  - 结果：直接合成 max 9→3（仅 3/196608 像素 >2）；preview 237→1；可见/导出/灰度 max=2→**1**；基准无 >2 像素。
- 第 2 轮：变换重采样 Pass（TRANSFORM）：手动 4-tap 预乘双线性；对照 max=1、515×463 2.5 ms。
- 第 3 轮：显存预算（图层贴图 >2 GB 回退 CPU）；大文档 SIf/kipfel 自动走 CPU；GPU 连续失败 3 次禁用；优先级 Auto 阈值（≥3 层或 ≥256²）。
- 基准：1024²×1–8 层 7–14 ms（CPU 260–1905 ms，22–138×）；2048²×1–4 层 37–65 ms（CPU 1.05–3.8 s）；4096²×1–4 层 161–169 ms（CPU 4.2–15.1 s）；冷启动 27–759 ms。
- 说明：PSD 调整/效果烘焙仍 CPU（精度/回退/复用 codec）；实时预览 GPU 合成后回读贴图（非 RT 直挂）；URP/HDRP/非 Windows 未测。

## 7. HUD 硬件采样
- 子代理独立实现/实测 `HardwareSampler.cs`（81 KB，纯 C# + P/Invoke，无第三方）：
  - 坑：Unity Mono 6.13 上 `Process.WorkingSet64/PrivateMemorySize64` 返回 0/旧值 → 主路径用 `K32GetProcessMemoryInfo`；`.NET` 的 `Process.Refresh()` 3.38 ms/102 KB 不可用；GPU 用 PDH 英文计数器（3D+HP3D 求和、显存按适配器去重求和）、后台线程 + 超时（25 ms）+ 缓存（3 s）+ 降级；DXGI 仅显示显卡名。
  - 实测：GPU vs typeperf 平均偏差 0.52 pp/最大 1.29 pp；显存 0.4 MB/3.8 MB；CPU 0.34 pp；工作集 0.03%；Sample 触发 1.58 ms/p95 1.85 ms；缓存 0.011–0.035 ms；主线程 80 B/次；句柄/线程 20 次创建/释放无泄漏；Framework 160 PASS / Mono 155 PASS。
- 集成：`MaskPainterHud.cs` 1 Hz 采样、画布右下角半透明条、不点击、暖色阈值、设置可关、OnDisable Dispose；窗口/探针实拍 `CPU 2% · 内存 10.9 GB · GPU 5% / 显存 5.7 GB`。

## 8. UI/布局迭代
- 导出弹窗/设置窗/PSD 导入确认窗/另存为实拍；发现并修：设置场景锁标签截断；恢复条按钮裁切；空状态旧路径残留；HUD 位置/字号；`保存/导出` footer 172→198 容纳恢复三行；左栏滚动区相应缩短。
- 导出/PSD 弹窗底部留白偏多（保留更大高度以兼容 PSD 选项/滚动列表）。恢复条/状态行紧凑可读。
- 变换时 UV 线框仍叠加显示（旧版行为）；保留（不影响操作，避免改变既有习惯）。

## 9. 清理/交付
- 删除 dev 探针/测试资产/恢复点；清 `MaskPainter.v012.*` 测试设置；清理后重编 0 error；两套生产自检 PASS；干净态实拍空白文档画笔/Alt+Z/HUD。
- 打包：43 源文件（含 `Psd/`、`Shaders/`）+ 文档 + 归档 + 截图；unitypackage + zip + SHA256；移除旧 v0.11.2 dist。
- 未验证项/限制见 `VALIDATION_REPORT.md` §7（真实外部拖入、真实变换手柄、utility 弹窗鼠标自动化、部分 PSD 效果逐项 PS 验证、URP/HDRP/NVIDIA/Intel、RT 直挂等）。

## 10. 开源许可证审核与整改（2026-12-19 后置）
- 交付后追加审核：扫描交付包/源码/文档/截图；核验 psd-tools、ag-psd、PsdPlugin、PhotoCraft、Unity PsdImporter 许可；与参考 C#/Python 源码做字符串字面量相似性抽查（PsdPlugin 共享 0；psd-tools 仅 19 个 PSD 格式键）。
- 发现并整改：① 公开包截图含用户/第三方美术与本机路径 → 移出公开包；② 第三方声明遗漏 PhotoCraft/BSD-3、psd-tools 版权年份、PhotoCraft 双许可表述有误 → 重写并附完整 MIT/BSD 文本 + NOTICE；③ unitypackage 未内置许可 → 加入 `LICENSE.md`/`THIRD_PARTY_NOTICES.md` 重新导出；④ 文档含本机路径/用户文档名/内部清单 → 脱敏，归档/清单/旧通知移入内部；⑤ 新增 `LICENSE_AUDIT.md`、`PUBLISHING_CHECKLIST.md`、`.gitignore` 模板；⑥ 明确商标/测试素材/开发工具声明。
- 代码零改动（仅注释/文档/许可文件与打包）；无 GPL/AGPL；残余风险低；发布前按清单排除 `work/` 与参考副本。
