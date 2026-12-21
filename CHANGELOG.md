# 更新日志（CHANGELOG）

## v0.12.13 — PSD 16/32-bit / 快捷键焦点与滚动 / 向下剪贴 / 移动工具 / 选框等边 / 设置排版（2026-12-21）

> 3 轮“实现→审计→实测→再修”；`V0133V` 20 项 PASS、`V0133P` 13 项 PASS；真实 16-bit `成品海报.psd` 实测；自检 23+6 PASS；未创建 tag/Release。

### 1. 改动
- **PSD 16/32-bit 与更多结构**：`PsdReader/PsdBinary/PsdRasterizer/PsdTypes/PsdCodec/PsdBridge/PsdImportWindow`。支持 `Lr16`/`Lr32` 图层记录、16/32-bit RGB 与 Grayscale、层/蒙版/合并图 raw/RLE/ZIP/ZIP+预测（16-bit 2 字节、32-bit 4 字节预测）；16-bit `(v+128)/257`、32-bit `clamp(0..1)×255` 转 8-bit，确认窗/状态/警告明确标注“位深 → 8-bit，高精度不可恢复”；CMYK / 非法位深 / PSB 明确失败（错误原文见 VALIDATION_REPORT）。PSD 导出为剪贴层写原生 `Clipping` 标记（不预裁），重导入只裁一次。8-bit 行为不变。
- **快捷键焦点**：根因是点击画布未释放图层名称 TextField 的键盘焦点 → `EditorGUIUtility.editingTextField` 持续 true，`ProcessWindowHotkeys` 顶部 return 挡掉所有快捷键。修复：OnGUI 左键 MouseDown 时 `BlurTextFocus()`；文本编辑时普通键/Ctrl+A/C/V/X/Z/Y 仍归文本框，Ctrl+T/Ctrl+Enter/Ctrl+Alt+G/Ctrl+0/1/Ctrl+S/O/Ctrl+Shift+I/Ctrl+D 等文档级组合键先结束编辑并生效。新增 V（移动）、Ctrl+Alt+G（向下剪切）。
- **图层面板滚动**：修正滚轮方向（`_layerScroll += delta.y*RowHeight*2`；旧 `-=` 使顶部向下滚被 clamp 0 → 看似不能滚）；滚动条拖动/行拖动排序回归；自审发现底部提示折 3 行裁切 → footerH 46→62、文案缩短。
- **向下剪贴（剪贴蒙版）**：`MaskLayerNode.clipping`；结构快照 + x/y、工程 `clipping`/`layerClipVersion`、复制/读入/清理；CPU 合成按下方最近非剪贴层像素 alpha 裁剪（基底隐藏→剪贴层隐藏；无基底按普通层）；GPU 自动回退 CPU；按钮/快捷键/行内 `↳`/提示；最底层/分组明确拒绝；撤销/重做、工程、PSD 原生标记。
- **移动工具/变换**：`MaskTool.Move=9`（V）；“移动图层 / 移动组”工具选项；组模式移动所属分组全部非空像素叶；Shift 轴锁；结构撤销恢复 x/y；空层跳过；变换保持组→组内叶、单层→单层，不动其他层。
- **选框**：Shift 拖拽=等像素宽高正方形（按像素 dx/dy 大者，边界裁剪）；不按 Shift 自由；Shift 不再加选（模式用新建/加选/减选，Alt 减选）；提示更新。
- **设置面板**：四组卡片（保存与自动保存/导出与导入/性能·撤销·显示/视图与变换）、`labelWidth=176`、统一间距/提示、精简文案；窗口 560×620~760×1000；所有设置项、默认值、行为不变。
- 版本 0.12.13；共 17 个生产文件改动（含 Psd 5 个）；无新增文件/第三方依赖；仍 46 文件。

### 2. 验证
- `V0133V` 20 PASS：剪贴（裁剪像素/隐藏基底/撤销重做/工程/底层与分组拒绝/GPU 回退）、移动图层/组/撤销/重做、变换组/单层目标、Shift 等边/自由/不加选、快捷键全表 + 编辑焦点、滚轮双向、滚动条拖动、行拖动排序、设置默认值。
- `V0133P` 13 PASS：合成 16/32-bit（raw/ZIP 预测）与 16-bit 灰度像素；真实 16-bit `成品海报.psd`（预览 depth 16、3435×2160、9 根/20 叶、24 强制、警告 3 条、合成采样）；CMYK/位深 7/PSB 明确失败；60.psd 8-bit；图片拖入/显隐/工程保存读取逐字节；PSD 原生剪贴导出→重导入。
- 真实输入：Ctrl+T、Ctrl+Enter、V、Ctrl+Alt+G、Ctrl+Alt+U、真实滚轮（scroll 0→733.6，选行 图层31→图层8）、层点击、剪贴+移动工具截图、设置截图、PSD 16-bit 确认窗截图。
- 自检 23+6 PASS；控制台 0 error；用户 PSD/图片/autosave 保留；prefs 恢复 2 项；探针/测试文件/测试 autosave 清理。

### 3. 限制（明确）
- 16/32-bit → 8-bit 精度损失；32-bit 无 HDR 色调映射；16/32-bit RLE 无真实 PS 样本；32-bit RLE 行计数启发式；16-bit Grayscale 仅合成样本；PSB/CMYK/Lab/索引色/其他位深继续明确拒绝。
- 剪贴：分组/组 alpha 不支持；GPU 回退 CPU；仅基底像素 alpha（不含基底 opacity/fill）；PSD 导入仍烘焙剪贴。
- 移动工具无自动选择、跳过空层；选框 Shift 不再加选；真实自动化拖拽采样稀疏、真实 Shift 鼠标拖拽未测（合成 Event.shift 验证）；未测 16/32-bit PSD 导出；设置控件未逐项真实点击；未重跑 v0.12.12 预览 PSNR（未改预览路径）。
## v0.12.12 — PSD 清晰度修复：预览按缩放 1:1 / GPU 负 bbox 原点偏移 / 实时预览上限（2026-12-21）

> 样本 `表情参考.psd`（1865×2052）实测：PSD 解析/图层/画布像素全分辨率且正确（base 与 PSD BaseRgba 逐字节一致；全分辨率合成 vs PSD 合并图 PSNR 57.91）；模糊来自预览渲染环节：① 画布预览纹理固定上限 768（bounds 2450×2052 → 768×643，scale 0.3135，仅 12.9% 像素）；② GPU 合成负 bbox 原点 `(int)(origin+0.5)` 截断导致整图 1px 偏移（GPU vs CPU max 255/RMSE 12.03）。已修复；`V0132V` 13 项 PASS；自检 23+6 PASS；未创建 tag/Release。

### 1. 根因（量化）
- **PSD 解析/生成无降采样**：`表情参考.psd` 60 layer records、59 Roots + 自动底图 `背景`、57 项强制栅格化；`BaseRgba`/`MergedCompositeRgba` 均 15,307,920 B = 1865×2052×4；`maxLeaf=2019×2052`；导入后 `_basePixels` 3,826,980 px 与 BaseRgba 逐字节一致（maxDiff=0）；全分辨率可见合成 vs PSD 合并图 PSNR 57.91（maxDiff 30，烘焙近似）。
- **预览 768 上限（主因）**：`PreviewSize=768` 固定；样本可见 bounds 2450×2052（图层超画布 minX=-160）→ 预览 768×643、scale 0.3135；预览上采样 vs 全分辨率 PSNR 24.57、梯度比 0.582；231% 视图 screenRatio≈0.31（约 3.2× 放大）。
- **GPU 负 bbox 原点 1px 偏移**：shader `CanvasPixelCenter` 用 `(int)(_BBoxOrigin.x + 0.5)`，负数向零截断（-160→-159）；GPU vs CPU 画布 503,247/3,826,980 像素差>2、239,808 差>10、maxDiff 255、RMSE 12.03；CPU 预览 vs 全分辨率 PSNR 91.60；`60.psd`/`12345.psd`（原点 0）maxDiff≤1。这是文字边缘偏软/与 PS 不一致的第二来源。
- **实时预览上限**：`RealtimePreviewMaxDim=1024`（仅目标贴图文档启用；PSD 新文档无 target）。

### 2. 修改
- **画布预览自适应分辨率**（`RealTimeMaskPainterWindow.cs`/`.ColorLayers.cs`）：
  * `PreviewSize=768` 改为最小长边，新增 `PreviewMaxDim=4096`；`ComputePreviewTargetScale` = clamp(`_viewDisplayScale × pixelsPerPoint`, 768/长边, 1) 且 ≤4096/长边 → 1 预览像素≈1 物理屏幕像素，100%+ 1:1 源像素。
  * `UpdateMaskPreviewFromLayers` 按该比例生成；`_previewScale` 记录实际比例；样本 231% 视图预览 2450×2052。
  * `DrawCanvas` 检测 displayScale 变化 → `SchedulePreviewViewRefresh`/`FlushPreviewViewRefresh`（100ms 防抖后重建并重绘）；窗口尺寸/缩放/平移适配。
  * `PreviewQualitySuffix()`：超 4096 上限时工具栏显示 `· 预览降采样 0.50×（上限 4096）`（不静默）及实时预览超限提示；缩放标签 tooltip 更新。
- **GPU shader 负原点修复**（`Shaders/MaskPainterCompose.shader` Pass 0/1）：`(int)floor(_BBoxOrigin.x + 0.5)`（y 同）；修复后 GPU vs CPU maxDiff=1、RMSE=0.01、0 像素差>2。
- **实时预览上限**：`RealtimePreviewMaxDim 1024 → 4096`；tooltip/降采样后缀。
- **未改动**：PSD codec 11 文件、PSD 导入入口/多状态/扁平化兜底、图层结构/显隐/混合/撤销、工程保存读取、图片/WIC 导入、调色器/滑块/棋盘格。

### 3. 验证（V0132V 13 项 PASS）
- A `打开…` 无底图：base 哈希一致、59 roots、全分辨率 vs 合并图 PSNR 57.91、预览 2450×2052/scale 1.0/PSNR 99.00/梯度 1.000、GPU=CPU max 1；
- B `打开…` 已有底图（`1_tuned_195219`）+ 追加 60 层（Roots 61，底=背景）；C 底图+新建图层（Roots 62，新层保留）；PSD 内容签名一致；预览 1:1 PSNR 99.00；
- D `添加 PSD…` + 底图 + 高频 `sharp.psd`；E `拖入` + 底图 + 新建图层 + 高频 PSD；F/F2 `打开…` 无底图 + 高频 PSD（1600×900，1px 条纹在 1:1 预览保留 255/0）；预览 PSNR 99.00/梯度 1.000；
- G `60.psd` 9 层/文字；H 图片拖入独立层、显隐合成恢复、工程保存/读取逐字节一致；I 4096 上限降采样提示；UI 231% 实拍 `v0132_ui_sharp.png`（preview 2450×2052、scale 1.0、suffix 空）。
- 前后指标：预览 768×643→2450×2052；PSNR 24.57→99.00；梯度 0.582→1.000；GPU/CPU max 255→1；全分辨率 vs PSD 合并图保持 57.91。

### 4. 仍会模糊/限制（明确）
- 预览 bounds 长边 >4096（8192 画布/大量画布外像素）→ 4096 降采样并显示倍率（不静默）；4096 及以下正常视图 1:1。
- 缩放 >100%：源像素 1:1 上限，双线性放大（同 PS，不增细节）；预览不因 >100% 重复降采样。
- PSD 智能对象/文字缓存像素若低清无法补；烘焙近似（样本 PSNR 57.91/maxDiff 30）。
- HiDPI 按 `pixelsPerPoint` 采样；实时预览上限 4096，目标贴图过滤/压缩影响模型观感；样本无 target 未做场景实拍。
- 性能/内存：100% 预览可达数 MP（样本 ~5.0M，约 20MB 纹理+20MB 像素数组）；缩放 100ms 防抖；CPU/非分离合成更慢；未验证 8192²+多层 100% 性能。
- 图层缩略图 96px 仅面板用；导出/保存始终全分辨率。

## v0.12.11 — PSD 导入修复：“打开…”支持 PSD / 无底图与新建图层均可烘焙 / 扁平化 PSD 兜底（2026-12-21）

> 截图 `打开工程失败：C:/Users/.../Pictures/12345.psd` 的根因是 **`打开…`/Ctrl+O 只接受 `.mpmask`**，选 PSD 在 `LoadProjectFile` 头部校验即失败（先于 PSD 解析/底图/烘焙）；PSD 导入入口本身不依赖预选底图（12345.psd 无文档/无底图/选中底图/新建图层均实测成功）。本轮修复入口分流、补齐扁平化/无像素叶 PSD 的合并图兜底与空 PSD 明确失败。`V0131V` **17 项 PASS**；自检 23+6 PASS；未创建 tag/Release。

### 1. 根因（失败阶段与结构差异）
- **失败阶段 = 文件入口/工程打开**：`OpenProjectDialog` 旧实现 `OpenFilePanel("打开工程 (.mpmask)", dir, "mpmask")` + `LoadProjectFile(path)`；`LoadProjectFile` 先 `ReadManifestFromBytes` 校验 MPK1，PSD 的 8BPS 内容从未进入 PSD 导入。`打开工程失败：<PSD 路径>` 即此处输出，**与底图/画布/烘焙无关**，任何 PSD 走该按钮都会失败。
- **成功路径**：`添加 PSD…`/拖入 PSD/`添加图片…` 选 PSD → `ImportPsdFileCore → MaskPainterPsdImportWindow → ApplyPsdImport`。已有文档（无底图/选中底图/新建图层）走同一 `ApplyPsdAppendToCurrent`（全部图层追加；不依赖底图）；无有效文档走 `ApplyPsdAsNewDocument`（自动底图+PSD 画布）。因此无底图/新建图层不需要额外准备画布或底图。
- **“部分 PSD”结构**：`12345.psd` = 4096×4096 RGB8/RLE，4 个全画布普通像素层（3 隐藏 flags 0x0A、1 可见 0x08 作为自动底图），无组/文字/调整；`60.psd`/`fs1.psd` = 1024，含文字/组/调整层/偏移层；`123/23456/4.psd` = 4096 混合结构。通过 PSD 导入入口在无文档/无底图/底图+新建图层**全部成功**（V0131/V0131P2）。真正的结构缺口是**扁平化 PSD（0 图层记录，仅合并合成图）或仅有空组/调整层无像素叶**：旧逻辑新文档自动底图会变透明底（合并图被忽略）、已有文档追加会 0 层却报成功；本轮用 `MergedCompositeRgba` 兜底修复。

### 2. 改动
- **`ProjectIO`**：`OpenProjectDialog` 文件框改为 `打开工程 / 导入 PSD`，过滤 `mpmask,psd,psb`；新增 `OpenOrImportSelectedFile(path)`：`.psd/.psb` 或 8BPS 文件头 → `ImportPsdFromFile`（不要求预选底图；不先弹保存确认）；`.mpmask` → `ConfirmSaveBeforeLeave` + `LoadProjectFile`；`.mpmask` 失败保留具体原因：`打开工程失败：<path>（<原因>）`。菜单/保存栏提示/帮助同步。
- **`MaskPainterPsdBridge`**：
  * `ImportPsdFileCore` 开始时清空旧 `_saveFeedback`，避免旧的“打开工程失败”残留。
  * `ApplyPsdImport` 增加内容可用性检查（BaseRgba / 像素叶 / MergedCompositeRgba 至少其一）；否则明确失败 `PSD 中没有可导入的像素内容（空 PSD，或仅含空图层/不支持的结构且无合并合成图）。`
  * 扁平化/无像素叶 PSD 兜底：新文档自动/最底层作底图 → 合并合成图作 `_basePixels`（状态 `底图=PSD 合并合成图`）；全部作为图层 → 生成 `PSD 合成` 像素层；已有文档/底图/新建图层追加 → 根列表顶部追加 `PSD 合成` 像素层（结构撤销可撤销）；`LayerCount`/状态同步；`basePolicy` 传入两个 apply 方法；`ApplyPsdAppendToCurrent` 文档失效时按同策略回落新文档。
- **未改**：PSD 编解码 11 文件、正常 PSD 底图/烘焙逻辑、图片/PSD 资源复制、普通图片导入、图层显隐/合成/保存读取。

### 3. 验证
- `V0131V` **17 项 PASS**：`打开…` 选 12345.psd：无文档→4096 新文档、自动底图 `图层 1 拷贝 3`、3 roots；无底图空白→追加 4 层（roots 5）；选中贴图底图→追加 4 层（roots 5，PSD 内容签名与无底图一致）；底图+新建图层→追加 4 层（roots 6，新图层保留，签名一致）；直接 PSD 入口回归；60.psd 9 层+文字栅格化；扁平化 PSD→合并图底图/`PSD 合成` 层+显隐恢复；CMYK→明确 `PSD 解析失败…8-bit`；假 PSD→`不是有效的 PSD 文件`；无效 mpmask→具体原因；图片拖入独立层、隐藏/显示、工程保存读取逐字节一致。
- `V0131`/`V0131P2`：直接 PSD 导入读取 12345/60/fs1/123/23456/4 在无文档/无底图/底图+新建图层均成功；结构对比见上。
- 自检 23+6 PASS；控制台 0 error；用户 PSD/图片资产保留（12345.psd、60.psd、表情参考.psd、11.png、300.jpg、用户 jpg）；测试复制的 fs1/123/23456/4/flat 与 full_rgba 已清；旧 v0.12.10 已移除。

### 4. 仍不支持/限制
- PSD 仅 8-bit RGB/灰度；CMYK/Lab/索引色/16-bit/32-bit/PSB v2 明确 `PSD 解析失败`。
- 空 PSD 或既无像素层也无合并合成图 → 明确失败；仅空组/调整层且无合并图 → 失败；有合并图 → 兜底。
- 超大（>8192 或内存不足）明确错误；调整/文字/形状/智能对象按缓存像素烘焙、组效果近似（旧限制）。
- `打开…` 支持 `.mpmask/.psd/.psb`；普通图片仍走拖入/`添加图片…`/`设为底图…`。
- OS 级文件对话框点击未自动化（`OpenOrImportSelectedFile` + 确认窗 `DoImport` 同路径验证）。

## v0.12.10 — 拖入图片新增独立图层 / WEBP·PNG·TIFF 等多格式导入（2026-12-21）

> 修复两个拖拽导入问题：① 已选中工程图片时拖入外部图片被合并进当前图层；② WEBP/TIFF 等被扩展名白名单拒绝且静默失败（PNG 16-bit/调色板等变体亦可能失败）。`V0130` **20 项 PASS**；真实窗口 4 图层实拍；自检 23+6 PASS；未创建 tag/Release。

### 1. 问题一：拖入图片与选中图层合并（根因与修复）
- **根因**：`ImportDecodedImage` 在已有文档且存在选中像素层时走 `BeginTransformImportIntoLayer(targetLayer,…)`（v0.12.1“图片作为选中层底图”）；`ProcessDroppedFiles` 复用同一路径，导致拖入也合并/覆盖当前层。v0.12.1 原设计仅针对菜单“添加图片…”，拖入被一并影响。
- **修复**：`ImportImageFromFile`/`ImportDecodedImage` 新增 `forceNewLayer`；拖入路径 `ProcessDroppedFiles` 传 `true` → 已有工程/已选图片时 `AddImageLayer(..., rootTop:true)` 在**根列表顶部新增独立图层**（跳过合并分支，不进入 `BeginTransformImportIntoLayer`），默认自由变换（Enter 确认 / Esc 取消）；空工程/无有效文档仍走 `CreateDocumentFromImageBase`（原行为）；菜单“添加图片…”/“设为底图…”/PSD 保持既有语义。
- 新层可独立显隐/不透明度/填充/混合/排序/删除/撤销；原层像素、位置、属性、名称完全不变；拖拽提示/覆盖层/状态文案更新。

### 2. 问题二：多格式导入（WIC + 明确提示 + 资源转存）
- **根因**：`MaskImageIo.IsSupportedImageExtension`/`TryDecode` 仅 PNG/JPG/TGA/BMP；WEBP/TIFF/GIF 被拖拽白名单/导入器拒绝，`ProcessDroppedFiles` 对不支持项静默跳过（混合拖入无提示）；PNG/JPG 只靠 Unity `LoadImage`（16-bit/调色板等变体失败）；无 TIFF/WebP 解码；`CopyImportedFile` 对白名单外原字节改 `.png` 会产坏文件。
- **修复**：
  * `MaskImageIo` 新增 Windows WIC 解码（`TryDecodeWithWic`，`#if UNITY_EDITOR_WIN`）：`CoCreateInstance(CLSID_WICImagingFactory)` + `SHCreateMemStream` 内存流 + `CreateDecoderFromStream` + `GetFrame(0)` + `IWICFormatConverter`→`32bppBGRA` + `CopyPixels`（行序翻转）；COM 接口/GUID 按 Windows SDK `wincodec.idl` 公开定义自行编写最小互操作，不复制第三方源码、不随包二进制。
  * 扩展名白名单扩展：`PNG/APNG、JPG/JPEG/JPE/JFIF、TGA/TARGA、BMP、GIF（首帧）、WEBP（有损/无损）、TIFF、ICO、HEIC/HEIF、AVIF、JXL`；魔数识别（改名/无扩展名文件）；PNG/JPG 优先 WIC 再 Unity 回退；BMP 优先 WIC 再纯 C#；TGA 仍纯 C#；PSD/PSB 分层导入不变。
  * `MaskImageIo.IsSupportedImageFile`（扩展名或文件头魔数）、`IsDirectCopyImageExtension`（原生复制 PNG/JPG/TGA/BMP；`.jpe/.jfif→.jpg`、`.targa→.tga` 规范化）。
  * `CopyDecodedImageAsPng`：WIC-only 格式解码后经 `Texture2D.EncodeToPNG` 转存 PNG 至 `Assets/MaskPainter/Images`（按 PNG 字节去重），修复错误扩展名/坏文件；`CopyProjectAssetBytes` 共享去重/Importer 配置；PSD 走 `.psd` 原字节。
  * 拖拽：`DropHasSupportedFiles`→`DropHasAnyImportCandidate`（任何文件/资产拖入都接受，松开后逐个校验）；`HandleFileDragAndDrop` 取消静默拒绝；`ProcessDroppedFiles` 对不支持文件输出 `未导入 N 个文件：…；格式不支持。支持 …`（日志+反馈）、空/无候选也有提示；损坏/缺解码器由 `ImportImageFromFile` 输出 `添加图片失败：文件名：WEBP 解码失败：…HRESULT 0x…` 等明确原因。
  * 对话框过滤/拖拽覆盖层/提示同步；`AddImageDialog` 仍保留原合并语义（`forceNewLayer=false`）。
- **验证（V0130 20 项 PASS）**：PNG 8-bit/16-bit/调色板、WEBP 有损/无损、TIFF raw/LZW/Deflate、GIF、ICO 解码（含方向/alpha/像素值）；损坏 WEBP、未知扩展名明确报错；选中 `1_tuned_195219` 后拖入 PNG：1→2 层、顶层 `full_rgba` 像素正确、原层签名/像素不变、隐藏顶层=原合成逐字节一致、改不透明度生效；依次拖入 WEBP/PNG/TIFF：2→5 层且旧层全部不变；`full_lossy.png`/`full_lzw.png`（PNG 魔数）/`full_rgba.png` 落盘；拖入 SVG/坏 WEBP 提示且层数不变；空工程拖入→新工程（1 个 base 层）；菜单导入仍合并（1 层）；4 层保存/读取签名与导出合成逐字节一致；真实窗口 4 层实拍。

### 3. 仍不支持 / 限制
- 仍不支持：SVG、EXR/HDR、相机 RAW（除非系统 WIC RAW 解码器且扩展名列入）、非 Windows 平台 WIC-only 格式、色彩表 TGA；拖入会明确提示。
- GIF/APNG/TIFF 多帧取首帧；HEIC/AVIF/JXL/WEBP 依赖 Windows 对应 WIC 解码器（缺则明确报错）；16-bit→8-bit；不自动应用 EXIF Orientation；>160M 像素拒绝。
- OS 级外部拖拽手势未自动化（走同一 `ProcessDroppedFiles` 入口 + UI 实拍）；管理员权限不一致时 UIPI 阻止外部拖放（旧限制）。

## v0.12.9 — 画布棋盘格背景 / 图层混合模式 / 撤销+重做（2026-12-21）

> 两项指定改动：① 画布白/浅灰透明棋盘格（仅观察；不参与合成/蒙版/选区/导出/保存）；② 图层混合模式下拉（26 种，至少含正常/正片叠底/滤色/叠加/变暗/变亮；真实参与 CPU/GPU 合成、撤销/重做、工程保存、复制；旧工程默认正常）。自动补齐通用“重做”。`V0129` **13 项 PASS**；真实按键撤销/重做实测；自检 23+6 PASS；未创建 tag/Release。

### 1. 画布透明棋盘格（仅显示）
- `EnsureCheckerTexture`：32×32 RGBA 纹理（16px 单元，#FFFFFF/#CCCCCC；Wrap Repeat、Point、HideAndDontSave）；`DrawTransparencyCheckerboard(localCanvas)` 在 `DrawCanvas` 的 `GUI.BeginClip(rect)` 内、预览纹理**之前**，用 `GUI.BeginClip(localCanvas)` 裁剪到文档范围并 `GUI.DrawTextureWithTexCoords`（UV = 宽高/16 → 每格 8 屏幕像素）平铺；锚定文档左上角，平移随文档、缩放保持屏幕格；pasteboard 仍暗色；不接触 `_previewPixels/_maskPreview`、图层、选区、导出、工程。
- “仅彩色图层”（mode 3）不再烘焙暗色棋盘（GPU/CPU 两条预览路径均保留 alpha），透明处统一显示棋盘格；mode 2 黑白蒙版保持不透明灰度。
- `OnDisable` 销毁 `_checkerTex`；资源不写入工程/资产。
- 证据：`V0129` 导出像素（alpha=128 红层）在开启棋盘格/重绘前后逐字节相同；预览/mode3 中心 alpha=128；实拍 `v0129_checker.png`（半透明红圆+棋盘格）、`v0129_checker_zoom.png`（220% 缩放/平移，裁剪正确）、`v0129_checker_mode3.png`。

### 2. 图层混合模式（真实合成）
- `MaskBlend.MenuKeys/MenuNames/MenuIndex`：26 项（前 6 必需：正常/正片叠底/滤色/叠加/变暗/变亮；其余 14 分离 + 6 非分离：色相/饱和度/颜色/明度/较暗/较亮颜色）。
- 图层面板“混合”下拉（`EditorGUI.Popup`，位于不透明度/填充下方；单选像素层可调，分组/多选禁用）；回调统一 `SetLayerBlendModeFromMenu(target, index)`：先 `PushLayerStructureUndo("调整图层混合模式")` 再改 `blendMode` 并 `MarkEdited()`（即时重合成画布/场景预览）。
- CPU `MaskBlend.CompositePremul` 支持全部 26 种；GPU `MaskGpuCompositor.BlendId` 支持前 20 分离模式，6 种非分离由 `TryComposeVisibleGpu` 失败回退 CPU（结果一致）。`blendMode` 已贯穿 `MaskLayerNode`、结构快照（含混合/不透明度/填充）、`UndoState.layerBlend`、`TransformLayerSnapshot.blend`、`CloneNodeForDuplicate`、`.mpmask` `blend`（旧缺省 `norm`→正常）、PSD 映射（既有）。
- 证据：`V0129` 必需 6 模式数值（正片叠底 63,71,43；滤色 217,209,227；叠加 179,141,86；变暗 80,100,50；变亮 200,180,220）；全 26 模式 CPU 参考 vs GPU/回退 **0 失配**；UI helper + 撤销/重做；复制保留；工程保存读取 Screen/180/90 与合成一致；旧默认正常；实拍正片叠底（`v0129_blend_multiply.png`）。

### 3. 撤销 / 重做（自动补齐）
- 统一逆向状态：`UndoLast`/`RedoLast` 在应用前 `CaptureOppositeState`（结构/属性→`CaptureLayerStructure`；像素/分块→当前层整层快照；变换→各层 `CaptureTransformSnapshot`；钢笔→`BuildPenUndoState`），`ApplyUndoState` 复用原撤销恢复；撤销↔重做互推；`PushRedoState` 与撤销同预算裁剪；新 `PushUndoState` 清空重做；`ClearUndoRedoHistory` 替换全部 `_undoStack.Clear()`（新建/加载/清空/PSD 导入等）。
- 入口：`Alt+Z` 撤销（既有）；`Ctrl+Shift+Z`/`Ctrl+Y` 重做（窗口快捷键 50ms 防抖）；菜单 `实时蒙版绘制/重做`；顶部工具栏 `重做 ×N`；画笔工具条 `重做 ×N`；帮助/图层底部提示更新。
- 证据：真实按键：`Alt+Z`→正片叠底变正常（undo1/redo1）；`Ctrl+Shift+Z`→恢复正片叠底；`Alt+Z`+`Ctrl+Y`→恢复正片叠底；探针：新操作清重做、快捷键、拖动排序撤销/重做、像素撤销/重做、新文档清空两栈。

### 4. 算法来源与合规（摘要，详见 README §0.4 / LICENSE_AUDIT §19）
- 公式来源：W3C *Compositing and Blending Level 1*（CRD 2024-03-21）§5/§9/§10.1；Adobe *PDF Reference 1.7* / ISO 32000-1 混合模式（含非分离 §11.3.4）。全部为公开标准数学公式，本项目自行实现（`MaskBlend.cs`/既有 shader）；**未复制** GitHub/博客/库源码，无新增依赖/素材。W3C 文档为 W3C Document License（仅参考公式）；MIT 保持；GitHub 许可证/合规风险 **低/无新增义务**。

### 5. 限制
- 棋盘格仅文档范围、屏幕固定 8px 格；pasteboard 暗色；mode 3 改由棋盘格显示透明。
- 混合模式仅单选像素层；6 种非分离 GPU 回退 CPU（大图较慢）；分组混合未参与合成。
- 重做对像素/分块使用整层快照（受预算淘汰）；选区改选仍不进撤销栈。
- 真实鼠标点选混合下拉菜单项未自动化（`EditorGUI.Popup` 回调与探针同一 `SetLayerBlendModeFromMenu`；真实键盘撤销/重做已验证）；棋盘格缩放/平移用同一 `_zoom/_pan` 渲染路径状态实拍；v0.12.8 调色器/保存栏/滑块未改。

## v0.12.8 — 拾色器 PS 化重做 / 图层不透明度+填充滑块 / 按钮尺寸修复（2026-12-21）

> 3 项指定 UI 改动：① 拾色器参照 PS 布局重做（色域+色相条、新的/当前、HSL/RGB/色号、色板/我的色号/添加色号）；② 图层面板按钮尺寸协调不裁切 + 新增不透明度/填充滑块并接入实际图层属性与实时画布；③ 保存面板“打开…/新建”加宽不裁切。`V0128` 11 项 PASS；真实鼠标拖动/点击/添加色号验证；自检 23+6 PASS；未创建 tag/Release。

### 1. 拾色器（`MaskPainterColorPickerWindow.cs`，固定 780×630 逻辑像素）
- 左侧**色域**（饱和度×明度，HSV 场 128² 纹理）+ 竖向**色相条**（PS 方向：上红→紫→蓝→青→绿→黄→红）；按住/拖动实时取色；十字标记 + 色相指示；当前 `#RRGGBB` 大字显示。
- 右侧“新的/当前”预览、`确定`/`取消`；`HSL`（H° 0–360、S% 0–100、L% 0–100）、`RGB`（0–255）整数输入；`色号` 输入 + `输入` 按钮（#RGB/#RRGGBB；非法提示不改色）。
- 底部默认 12 色（点击取色）、“我的色号”（最多 60，3 行×20）、“添加色号/移除色号”（重复阻止/选中可移除；EditorPrefs 持久化）；底部提示。
- 保留既有 API：`ApplyHslValues/ApplyRgbValues/ApplyHexValue/ApplyHsvValues(新增)/AddCurrentColorToSwatches/RemoveSelectedCustomSwatch/SelectCustomSwatch/ConfirmAndClose/CancelAndClose`；修改实时作用于主窗口目标色（画笔/填充），确定提交、取消/关闭恢复；延迟 `delayCall` 开窗与关闭主窗时自动关闭调色器不变。
- 纹理/资源在 `OnDisable` 销毁；色板/添加按钮使用默认按钮样式（禁用态清晰）。

### 2. 图层面板
- **按钮尺寸**：改用 `EditorStyles.miniButton` 统一风格；宽 `+ 图层` 58、`+ 分组` 58、`删除` 44、`解组` 44、`复制` 44（间距 2px，总 256 ≤ 264）；`miniButton.CalcSize` 实测文字+余量均小于按钮宽，实拍无裁切。
- **不透明度/填充滑块**：名称下方两行 0–100 整数滑块（`EditorGUI.IntSlider` + `%`）；仅单选像素图层可调（分组/多选禁用）。
  * 新增 `MaskLayerNode.fill`（0–255，默认 255）；`CloneNodeForDuplicate` 复制。
  * **合成**：CPU `MaskDocumentCore.CompositeLayersAt/CompositeOverBaseAt` 与 GPU `MaskGpuCompositor` 均按 `opacity × fill` 缩放该层 alpha（GPU 层结构新增 `fill`，`MaskGpuIntegration` 传入；shader 不变）。
  * **实时**：改变属性→`MarkEdited()`→预览/场景实时预览同步；一次拖动只入一条结构撤销。
  * **撤销**：`LayerNodeState` 增加 opacity/fill/blend 的捕获与恢复（结构撤销同时修复此前未恢复 opacity/blend 的问题）；`UndoState` 增 `layerFill`；`TransformLayerSnapshot` 增 `fill`。
  * **持久化**：`.mpmask` 的 `ProjectLayerRec` 增 `fill`，清单 `layerFillVersion=1`；旧文件缺字段按 255；PSD 导入 fill=255、导出把 fill 折算进 PSD 不透明度（保持外观；PSD 无独立 fill）。

### 3. 保存面板
- `打开…` 42→**58** 宽（高 20）；`新建` 34→**48** 宽（高 20）；间距 3px；miniButton 实测 48.4/38.0 宽，余量充足；实拍完整。

### 验证
- `V0128` **11 项 PASS**：图层不透明度/填充合成 alpha（单 128/双 64/填充 0→0）、结构撤销恢复、工程保存读取 180/90、HSV 色域取色（红/绿/蓝/灰）、HSL/RGB/Hex+非法拒绝、色号添加/持久化/重开/选择/移除、取消恢复 #FF8000、按钮文字宽度、取色画笔 fg #FF8000 命中 208 像素、图层拖动排序+撤销（3 行）。
- 真实鼠标：拖动不透明度滑块 255→126（49%）→71（28%），画布实拍明显变暗、填充 100%；点击色域取色 → #95413F；点击默认红色块 → #E53935；点击“添加色号”→ 我的色号 +1、状态“已添加色号 #95413F（已保存到本机）”、色板显示新色；真实拖动前一次 204→126 / 153→72；截图 `v0128_ui_main2.png`、`v0128_ui_final_after.png`、`v0128_picker3.png`（内部）。
- 生产自检 23+6 PASS（含 GPU/CPU 合成与变换对比）；编译/控制台 0 error；用户数据/EditorPrefs 恢复；窗口关闭；场景未保存。

## v0.12.7 — 界面优化与质量加固：设置移动 / 图层拖动 / PS 式调色器（2026-12-20）

> 用户 3 项界面改动 + 自动优化（bug 修复、文案精简/修正、清理冗余）。`V0127` 探针：调色/图层/设置 16 项 + 选区/拓补/填充 8 项 PASS；生产自检 23+6 PASS；未创建 tag/Release。

### 界面与交互
- **设置入口**：从底部 `保存/导出` 栏移除，移到顶部画布工具栏最右端（`设置`，44px；`GUILayout.FlexibleSpace` 右对齐；不占画布/左右栏）；底部保留 `打开…`/`新建`。设置窗内容不变（保存格式、自动保存、覆盖确认、场景锁、撤销/内存、GPU、HUD），菜单 `实时蒙版绘制/设置…` 保留。
- **移除图层 `↑/↓` 按钮**：删除按钮及已无入口的 `MoveSelected` 死代码；图层拖动排序沿用原逻辑（行上/下半区插入、分组中部放入、多选整组拖动、`Alt+Z` 撤销）；保留 `+图层/+分组/删除/解组/复制/名称`。
- **PS 式前景/背景调色器**（新文件 `MaskPainterColorPickerWindow.cs`）：
  - 点击前景/背景色块或顶部 `#RRGGBB` 打开 `调色器 · 前景色/背景色`；`前景`/`背景` 按钮仍切换当前 HSV/调色目标。
  - 原色/新色预览；HSL（H 0–360°、S/L 0–100%）、RGB（0–255）整数输入；色号输入（#RGB/#RRGGBB）+ `输入` 按钮；非法值提示且不改色。
  - 默认 12 色 + “我的色号”：点击取色、`添加色号`、`移除所选色号`、重复阻止；我的色号持久化 `EditorPrefs`（`MaskPainter.v012.ColorSwatches`，不写入工程/贴图）。
  - 修改实时作用于目标颜色（画笔/填充立即使用）；`确定` 提交、`取消`/关闭恢复原色；窗口关闭时主窗口自动关闭调色器。
  - 实现修复：打开调色器延迟到 `EditorApplication.delayCall`（避免 OnGUI MouseDown 中直接 `ShowUtility` 破坏 GUI 状态导致窗口异常关闭/重建）；生成窗口后设置 500×640 初始位置/尺寸。
- **颜色工具**：`MaskPainterColorUtil`（HSL↔RGB、#RGB/#RRGGBB 解析、Hex）；`MaskPainterColorPalette`（默认色 + 自定义色持久化）；`RealTimeMaskPainterWindow` 内部 `GetColorForPicker/SetColorFromPicker/OpenColorPickerForSwatch/FlushPendingColorPicker`；`CleanupTools` 取消 delayCall 并关闭调色器。

### 自动优化
- **文案精简**：吸管（4 段→2 段+1 行）、钢笔（2 长段→2 短行）、选框/套索、渐变（2 长段→2 短行）、快速选择（UV/颜色/状态/UV 模式重复段删除）、UV 线框状态行。
- **文案修正**：画笔提示“右侧调色板取色”→“右侧色块/调色器调色”；“当前选区…载入…”去掉已移除的“载入”；吸管说明与调色器/色板同步；“设置”tooltip 随位置保留；色块/hex 增加“点击打开调色器（HSL/RGB/色号）”tooltip；`前景/背景` 按钮 tooltip 更新。
- **清理**：删除 `MoveSelected` 与底部 `设置` 按钮；`载入已有蒙版/图片` 入口保持移除（`LoadMaskCopy` 保留）；无新增第三方素材/依赖。

### 验证
- `V0127ColorLayers` **16 项 PASS**：调色器打开/前景目标；HSL 0/120/240 精确 + (210,80,50)→RGB 25/128/230 且回显 HSL 210/80/50；RGB (255,128,0)→#FF8000、HSL 30/100/50；Hex #336699 / 非法拒绝 / #abc→#AABBCC；添加 #FF8000、持久化、重复阻止；确定关闭+重开我的色号可选；背景目标只改背景；取消恢复；移除色号清 prefs；画笔实际命中 fg(#FF8000)/bg(#3366CC) 各 208 像素；箭头按钮/`MoveSelected` 移除（源码+反射）；设置底部入口移除+工具栏入口存在（源码）；设置窗打开且 `ConfirmOverwrite` 读写可逆（探针恢复原值）；图层拖动（合成 MouseDown/Drag/Up）排序+撤销；复制/删除/撤销（3→4→3→4→3）；工程保存/读取（128²、3 层）。
- `V0127Selection` **8 项 PASS**：UV 大岛 #19 880,548 像素/0 孔洞/点击==填实光栅；拓补 +2 908,920、+4 933,594；+2/+4/归零覆盖层逐像素 exact；归零==raw；相邻小岛不相交；旧孔点击=大岛；拓补+2 填充只选区内（917,940 in / 0 out）+Undo 恢复；颜色快速选择回退+拓补+归零。
- 真实界面：实拍设置按钮位于顶部工具栏、点击真实打开 `蒙版绘制 · 设置` 并关闭后主窗口状态保留；调色器 UI 实拍 `v0127_picker_ui.png`（HSL 210/80/50 → #1980E6/RGB 25,128,230）；图层面板无 `↑/↓` 实拍；真实 OS 拖拽排序在本机远程会话中因窗口隐藏/重开干扰未能稳定自动化（同一 `HandleLayerListMouse` 事件路径已用合成鼠标事件验证）；`v0127_ui_prep.png` 等内部截图。
- 自检 23+6 PASS；`compile_check` 0 error；控制台 0 error；用户数据/EditorPrefs 恢复；窗口关闭；场景未保存。

## v0.12.6 — 修复 UV 选区内部漏空与旧选区线残留（2026-12-20）

> 两个问题：① 调整/重算边缘拓补后旧选区线未彻底清除；② 快速选择大 UV 岛（发撮）内部有一小片漏空（含内圈蚂蚁线）。`V0126Probe` **15 项 PASS**；UV/颜色快速选择、加选/减选、边缘拓补默认 0/归零、蚂蚁线/像素统计实时、填充/绘制/图层/撤销保持正常；未创建 tag/Release。

### 根因
- **内部漏空**：`1_tuned_195219` 的 Hair_Back 大 UV 岛（`#19`，5,194 三角形，880k 像素）网格 UV 内部有 **6 个被三角形完全包围的小空隙**（5 个 4–6px + 1 个 103px，包围盒约 33×11px；中心 UV (0.3306,0.5103) 不被任何 UV 岛覆盖，离最近 UV 边仅 2.2px）。光栅化仅画三角形，孔洞处覆盖度为 0 → 选区漏空 + 蚂蚁线沿孔洞画内圈（看起来像旧线/重影）。旧版点击孔洞中心只靠 3px 吸附，>3px 的孔会成为死区。
- **旧选区线**：`RebuildSelectionOverlay` 原只在 `recomputeEdges=true` 时清空 `_selectionOverlayPixels`；10Hz 蚂蚁线 tick 用 `false` 只重画 `_selectionEdgeIndices`；若选区数组/尺寸变化未被识别（或边集合与当前选区不同步），旧线像素会留下。另 `DestroySelectionOverlay` 未清来源记录。

### 修复
- `MaskSelection.FillEnclosedHoles`（+ 覆盖 bbox 版本）：从 bbox 边界 4-连通泛洪外部；仅把被选区完全包围且 `<128` 的像素填为 255；不扩外部、不连通相邻独立岛；扫描线栈 + 1bit visited，线性时间。
- `MaskSelection.RasterizeUvTriangles`：光栅化后按覆盖 bbox 调用 `FillEnclosedHoles`；大岛非零像素 884,794→**884,917**（+123）、覆盖度 880,381→**880,548**、孔洞 6→**0**。
- `SelectUvIslandAt`：命中顺序 三角形直接命中（重叠取最小面积）→ 3px 吸附 → **最近岛填实掩码 fallback（≤64px，选中并提示“内部空隙已填实”）**；外部空白仍不选；独立/重叠小岛仍优先直接命中。
- `RebuildSelectionOverlay`：记录 `_selectionOverlaySource`/画布尺寸；引用或尺寸变化强制重算边；**每次重建先 `Array.Clear`** 再只画当前边；`DestroySelectionOverlay` 清空来源记录。
- `ExpandSelection` 始终从未拓补基础选区 `_quickExpandRawFinal` 计算（每次重算，不叠加旧结果）。

### 验证
- `V0126Probe` **15 项 PASS**：大岛无孔且点击==填实光栅化（`unvisitedHolePx=0`，ms=177）；旧孔洞中心点击选中大岛（`#19`，880,548 像素）；空白点击不选；覆盖层在「小岛→大岛→+2→+4→归零→快速 1..8 档→直接 `RebuildSelectionOverlay(false)` ants tick」各状态 `painted==expected`、`stale=0`、`missing=0`；归零==未拓补大岛（884,917 非零）；相邻小岛 #2（14,807 非零）与大岛相交=0；拓补 +2 填充只改拓补后选区内（`changedOut=0`）→Undo 逐字节恢复、选区保持；合成环形岛深孔（>3px）fallback 选中填实环（167,529 像素，状态“内部空隙已填实”）；孔内独立小岛 #101 直接命中（1,681 像素）；与大岛重叠小岛 #102 直接命中取较小（1,681 像素、提示“重叠 2 个取面积最小”）。
- 真实鼠标：点击大岛 → `#19`/880,548 像素（仅一条外轮廓，无内圈蚂蚁线）；拓补 2 → **908,920 像素**（+28,372），仅一条外扩轮廓；截图 `v0126_ui_big.png`、`v0126_ui_big_expand2.png`（内部）。
- 生产自检 23+6 保持 PASS；`compile_check` 0 error；控制台 0 error；用户数据恢复；窗口关闭；场景未保存。

## v0.12.5 — 快速选择靶标光标 / 界面精简 / 边缘拓补（2026-12-20）

> 按用户 5 项 UI/快速选择优化：① UV 快速选择改靶标光标；② 图片/PSD 说明缩短；③ 移除“载入已有蒙版/图片”入口（保留拖入与底层 `LoadMaskCopy`）；④ 实时预览精简（方案一）；⑤ 新增“边缘拓补”实时外扩选区（默认 0，可归零）。旧功能、UV/颜色快速选择、绘制/图层/撤销保持正常；`V0125Probe` **8 项 PASS**。

### 界面/交互
- **快速选择靶标光标**：UV 区域模式（自动且有 UV / 强制 UV）下不再显示画笔大小圆圈，改画固定屏幕尺寸点击靶标：四角括号 + 中空十字准星 + 中心点 + 深底青边 `UV` 标签，黑底描边+亮青内线；标签限制在画布内；颜色模式仍为原圆圈。UV 模式工具选项隐藏“笔刷大小/颜色容差/边缘增强”（切“颜色”显示），减少左栏高度。
- **图片/PSD 说明缩短**：`图片 / PSD（拖入或添加）` 下方说明精简为两行；保留“拖入窗口/空文档→默认底图层/已有文档→当前层底图/哈希去重”提示。
- **移除“载入已有蒙版 / 图片”分区**：删除对象选择框与“载入到当前图层（其它层保留）”按钮及 `_loadMaskSource` 字段；**保留底层 `LoadMaskCopy(Texture2D)`**；`HandleFileDragAndDrop`/`ProcessDroppedFiles`/`ImportImageFromFile` 拖入路径未改（探针用 32×24 PNG 经 `ProcessDroppedFiles` 验证空文档→默认底图层=图片，复制文件已清理）。
- **实时预览精简（方案一）**：一行 `实时预览` 开关 + `刷新`；一行 `预览内容`；一行紧凑状态（`● N 槽 · NR · N 属性（Scene 查看）` 或“未匹配到场景材质”/“已关闭（场景显示原始材质）”）；说明与恢复规则收进 tooltip；保留全部开关/模式/刷新功能。切换开关/模式会标脏并随 `.mpmask`（`realtimeEnabled`/`realtimeMode`）保存/恢复（探针：mode 1→保存/加载=1；关闭→保存/加载=关闭）。

### 边缘拓补
- 快速选择选项（新建/加选/减选下方）新增 `边缘拓补` 滑杆 0–32 px（默认 0）+ `归零` 按钮。`MaskSelection.ExpandSelection`：3-4 chamfer 距离变换两遍扫描 + 外缘抗锯齿覆盖度（原选区像素保持原覆盖度，仅外扩；r=1 紧邻约 255/对角约 170；1 字节/像素）。
- **实时重算**：`_quickExpandRawFinal` 保存未拓补最终选区（含加选/减选合成）；`SetQuickExpandPx` 在选区仍为最近一次快速选择结果时立即重算并 `ApplySelectionResult`（重写 `_selection`、`_selectionCount`、`RebuildSelectionOverlay` 蚂蚁线/半透明覆盖、`Repaint`）；状态栏/左侧“当前选区”像素数同步，并标注“边缘拓补 +Npx”。
- 填充/画笔/橡皮/渐变/反相/清空/生成蒙版均读取拓补后的 `_selection`；加选/减选后调拓补对整份未拓补选区统一外扩；Alt 减选仍为硬移除，再外扩剩余选区；`归零` 精确恢复未拓补选区；选区被其它工具替换后调滑杆不改当前选区（只作用于下一次快速选择）；`ResetSelectionAndPen`/`DeselectSelection` 清理拓补上下文。
- 颜色快速选择同样支持边缘拓补与实时重算；UV 区域选择/颜色回退/无 UV 自动回退/Shift/Alt/空白不选/3px 吸附/UV 岛硬减选全部保留。

### 验证
- `V0125Probe` **8 项 PASS**：`ExpandSelection` r0==raw、r1>r0、r2>r1、原覆盖保留；UV 选区实时拓补 0→1→3→0（选区逐字节==Expand、像素数 14,621→15,129→16,006→14,621、蚂蚁线覆盖层 hash 改变）；+2px 选区填充只改拓补后选区内像素（15,915 非零，含 1,119 个原选区外新像素；拓补选区外 0 改变）→ Undo 像素逐字节恢复、选区/底图层保持；加选/减选后统一外扩（union 20,686→+2 22,513；Alt 减 A 后 +2=6,598、+4=7,130、归零=rawB 5,890）；颜色快速选择拓补（1,064,927→+2 1,114,502→归零 1,064,927）；取消选区不复活、魔棒选区不被拓补改动；实时预览 mode/开关持久化（dirty + save/load）；移除载入 UI 但 `LoadMaskCopy` 保留、拖入路径导入 32×24 PNG 成默认底图层。
- 真实鼠标/界面：靶标光标悬停实拍；点击高发撮（UV 岛 #43/964 三角形/97,125 像素）→ `边缘拓补=2` → 100,766 像素（+3,641）、蚂蚁线实时外扩、顶部/左侧像素统计更新；截图 `v0125_ui_top.png`、`v0125_ui_cursor.png`、`v0125_ui_expand2.png`、`v0125_ui_resized.png`（1818×1000 布局）等（内部）。
- 生产自检 23+6 保持 PASS；`compile_check` 0 error；控制台 0 error；用户 `MaskPainterProjects`/`Assets/MaskPainter/Images` 恢复未动；场景未保存；窗口关闭；未创建 tag/Release。

## v0.12.4 — 快速选择：按 UV 区域（发撮）一键选蒙版（2026-12-20）

> 用户需求：贴图带 UV 网格时，用“快速选择”单击某一撮头发，立即按 UV 边缘选中该位置所在 UV 区域，生成可继续编辑的蒙版选区；能区分相邻不同发撮；现有绘制/图层/撤销正常。

### 功能/行为
- **快速选择新增识别方式 `自动 / UV 区域 / 颜色`**（工具选项工具栏）：`自动`（默认）在贴图有场景网格 UV0 时单击=UV 区域选择，无 UV 时自动退回原颜色快速选择；`UV 区域` 强制 UV（无网格时提示）；`颜色` 强制原颜色快速选择（按住涂抹/容差/边缘增强）；`_quickUvMode` 默认 0。
- **UV 岛（UV 区域）构建**（`SelectionTools.EnsureUvIslandSet`）：数据源 `_uvRefs[targetTexture]`（与 UV 线框同源）；读取 `mesh.uv` + `GetTriangles(submesh)`；按网格顶点索引边建立三角形连通分量（UV 缝合/重复顶点自动分开）；缓存 `_uvIslandSet`；上限 300,000 三角形；在 `BuildUvWireframe`/`ClearMask` 失效（贴图切换/重新扫描/清空）。
- **点击选择**（`SelectUvIslandAt`）：UV 命中三角形→所属岛（多岛重叠取面积最小并提示）；空白处 3px 内吸附最近 UV 三角形所在岛；否则提示不选；选区光栅化（`MaskSelection.RasterizeUvTriangles`：2×2 超采样并集、覆盖率 0/64/128/191/255、内部共享边无漏缝、超出画布裁剪）；`ApplySelectionResult` 走现有选区合并/覆盖度/蚂蚁线/Shift 加选/Alt 减选；UV 减选为硬移除（`hardSubtract=true`，连 AA 边缘清零）。
- **工具/UI**：`Q` 工具提示、快速选择选项（自动/UV区域/颜色、UV 网格可用状态、操作说明、颜色参数仅颜色模式生效提示）、UV 线框状态行更新；`ApplySelectionResult` 增加可选 `detail`（状态栏显示 UV 岛编号/三角形数/吸附距离/重叠提示）。
- **性能**：`1_tuned_195219`（2048²，50 岛/17,694 三角形）构建 47–50ms；常见发撮点击 17–19ms；最大岛（5,194 三角形/880,381 像素）约 160ms。
- **兼容/限制**：仅场景网格 UV0 引用可用；UV 岛为连通区域（如 Hair_Back 大岛多股相连发丝会一起选中）；改选本身不进撤销栈（与旧快速选择/套索一致），填充/画笔等编辑照常撤销；`.mpmask`/PSD 格式与设置键未变；版本元数据 `0.12.4`。

### 验证
- `V0124Probe` **16 项 PASS**：UV 岛构建（50 岛）；点击岛 #0/#7/#2/#3 选区逐字节等于岛光栅化（覆盖度仅 0/64/128/191/255）；最大岛（#19，5,194 三角形，884,794 非零像素/160ms）；相邻岛 #2/#3 选区不同且相交=0；空白处不选（保留原选区）；边缘 3px 吸附最近岛；Shift 加选；Alt 硬减选（=仅剩岛 #3，相交被减岛=0）；UV 选区→`FillSelection` 只改选区内像素（14,796 in/0 out）→`UndoLast` 像素恢复、底图层/选区保持；颜色模式拖动路径仍工作；无 UV 图片文档自动回退颜色（3,072 像素）；512² 贴图（60 岛）UV 选择。
- 真实鼠标/界面：`1_tuned_195219` 贴图文档；真实单击小发撮→`UV 岛 #7，128 三角形：7,059 像素`；真实单击高发撮→`UV 岛 #43，964 三角形：97,125 像素`，蚂蚁线贴合 UV 边缘；填充前景白色→蒙版形状=选区；真实 `Alt+Z`→`已撤销：填充选区`、选区保持；截图内部留存。
- 生产自检 23+6 保持 PASS；`compile_check` 0 error；控制台 0 error；用户 `MaskPainterProjects`/`Assets/MaskPainter/Images` 已恢复未动。

## v0.12.3 — 所选贴图/图片作为默认底图层（图层面板可见、可直接编辑）（2026-12-20）

> 按用户确认方案：点“贴图”列表选择贴图编辑时，所选贴图直接成为图层面板中的**默认底图层**（可直接画/擦/变换；不再有独立底图；黑白蒙版/仅黑白预览会包含贴图内容）。旧工程/自动保存自动迁移；`.mpmask` 向后兼容（新增 `baseIsLayer`/`isBaseLayer`），可直接覆盖升级。

### 功能/行为
- **选贴图 → 默认底图层**：`SetTargetTexture` 新文档/同贴图/缓存恢复时调用 `EnsureSelectedTextureAsDefaultLayer`：复用空白默认层（如“图层 1/图层 3”，替换为贴图内容）或新增最底层；名称=贴图名、缩略图=贴图；已是默认层则不覆盖用户编辑。`_basePixels` 仅作“原图参考”（吸管/魔棒/快速选择优先默认底图层当前像素）。
- **默认底图层为普通可编辑层**：绘制/橡皮擦/填充/反相/清空/选区/载入/渐变/自由变换/撤销/复制/显隐/不透明度/混合全部可用；`_activeLayer`/选择默认指向该层（若文档只有该层/其他层为空）。
- **不重复叠底图**：新增 `_baseIsLayer`；`TryComposeVisibleGpu` 强制 `includeBase=false`、CPU `TryGetBasePixel` 在 `_baseIsLayer` 返回透明、`BuildVisibleCompositePixels` 与 `BuildExportPixels` 一致；PSD 导出 `IncludeBase=false`（底图层作为普通层导出）；实时预览/画布预览相应处理（模式 1/2 在 `_baseIsLayer` 下按图层原样显示，不额外压暗）。
- **图片新建/设为底图**：`CreateDocumentFromImageBase` 默认层=图片（`isBaseLayer=true`，名称=图片名）；`ApplyImageAsBase` 拆出 `ApplyImageAsBaseReplaceCurrent`（探针可无弹窗调用）把图片作为默认底图层（替换旧默认层/复用空层/新增最底），其它图层保留；`添加图片…` 到已有文档仍按 v0.12.1 合并到当前选中层（原内容在上）。
- **旧工程/自动保存迁移**（`FinalizeLoadedBaseAndLayers`）：加载旧工程时，若底图≈关联贴图 → 迁移为默认底图层（复用空白层/新增最底），保留其它图层；底图=导入图片/PSD/无关联贴图 → 保持独立底图旧语义。旧版保存的新工程（`hasBase=false` + 关联贴图 + 无 `isBaseLayer` 标记）按贴图参考识别并认领默认层。
- **工程格式**：`ProjectManifest.baseIsLayer`、`ProjectLayerRec.isBaseLayer`；`_baseIsLayer` 时 `hasBase=false`（不写独立底图段），加载时按关联贴图重建参考底图（`_basePixelsFor`）；`CachedDocument.baseIsLayer` 随会话缓存保存/恢复；`LoadProjectFile` 支持迁移后旧/新工程；旧版本打开新工程可正常显示（无底图+贴图层）。
- **参考像素**：新增 `ReferenceCanvasPixels()`/`TryGetReferencePixel()`/`FindBaseLayer()`/`FindLayerMatchingReference()`/`BaseMatchesTexture()`/`FindEmptyLayerForBase()` 等；魔棒、快速选择、吸管（原图/合成结果）改用参考/底图层；`TryGetBasePixel` 仅用于独立底图合成。
- **UI 文案**：选贴图状态、添加图片/设为底图/拖入提示、实时预览说明、对话框文案更新（“默认底图层=贴图/图片，可编辑；黑白蒙版含底图层内容”）。
- **兼容/限制**：PSD 导入的底图仍为独立底图；旧工程中与关联贴图不一致的底图保留独立底图；默认底图层参与图层合成后，黑白蒙版/彩色图层/仅黑白预览包含贴图内容；旧版（v0.12.2）打开新工程不识别 `isBaseLayer`（无独立底图段，显示正常；旧版另存后再用新版打开可通过贴图匹配认领）。

### 验证
- `V0123Probe` **20/20 PASS**：新贴图文档=默认底图层（内容/名称/选中）；合成不重复 `VisibleComposite==ExportPixels`（GPU/CPU max=0）；底图层绘制+撤销；参考像素/魔棒；保存/加载（无独立底图段、参考重建）；换图 A/B/A 缓存编辑保留；场景实时预览 overrides=7、GPU==CPU max=0；旧 v0.12.2 工程（底图 1_tuned_195219 + 空白图层 3）迁移为默认层且无重复；旧 v0.12.1 工程（渐变 1 + 图层 1 + 底图 1）保留图层并新增默认层；图片新建=默认底图层；`ApplyImageAsBaseReplaceCurrent` 替换默认层保留其它层；PSD 导出成功。
- 真实鼠标/界面：旧 autosave 副本迁移后图层面板显示 `1_tuned_195219`（缩略图=贴图，原“图层 3”位置）；真实鼠标在默认底图层绘制（undo 1、dirty、像素变化）、真实 `Alt+Z` 撤销（像素恢复）；见内部证据（不随包分发）。
- 生产自检 `自检（不改材质）` 23 项 PASS + `自检 v0.12（PSD/GPU/HUD/混合）` 6/6 PASS。
- 数据保护：用户原有 `MaskPainterProjects`（含 `autosave_e1d63...`=底图 1_tuned_195219 + 空白图层 3）已备份并在交付前恢复；`Assets/MaskPainter/Images` 用户图片未动。

## v0.12.2 — 画笔快速滑动优化 / 钢笔拖拽调曲线 / 选贴图即所选贴图底图（2026-12-19）

> 性能与交互修复；`.mpmask`/PSD 格式与设置键不变，可直接覆盖升级。证据与截图在作者内部工作区（不随公开包分发）；验证见 [VALIDATION_REPORT.md](VALIDATION_REPORT.md)。

### 优化
- **画笔快速滑动不再卡顿/间断**：
  - `MaskPainterBrush.PaintUV`：取消 `跳跃 > 半径×6` 只落单点的截断；任意长度跳跃按 `半径×0.2` 连续插值（上限 4096 步）。快速滑动不再漏段/断点。
  - 径向 alpha 查表（按半径/硬度/强度缓存）+ 透明底/同色/满覆盖/满擦快路径 + 内联 source-over（与旧公式逐字节一致；自检 `BrushSelectionClip` 边界 a=128 仍 PASS）。
  - 画布预览 & 实时预览拖动期间改**脏区增量**：`UpdateStrokePreviewIncremental` 按笔段 bbox 重算预览像素（CPU 区间 + `SetPixels32(x,y,w,h)` 小区域上传），不再每个鼠标事件整张 768² GPU 合成 + 整层 2048² 上传；`UpdateRealtimeIncremental`/`ApplyRealtimeIncrementalDirty` 合并脏区节流落地；松手 `OnStrokeEnded` 后约 40ms 全量刷新（`_previewNeedsFullRefresh`/`OnEditorUpdatePreviewTick`）。
  - `OnEditorUpdate` 在笔画拖动期间跳过选区蚂蚁线 10Hz 重建/额外重绘。
  - **实测（2048² 用户文档副本，2 层，选区 14643 像素，实时预览开）**：每事件 avg **48.4ms → 3.7ms**（p95 65.1 → 5.2ms）、无选区 49.0ms → 4.5ms、最坏每事件强制实时 38.4ms → 6.3ms；真实鼠标 6 步快速横滑：旧版 2 点/1517px 空洞 → 新版 1570px 连续、0 断点；6 档跳跃（100–1600px）连续性 40/40 采样全非零（旧版 5/40→1/40）。
  - 增量 vs 全量 GPU 预览 max=1（4 种显示模式 + 选区 + 实时预览）；GPU vs CPU 预览 max=1。
- **GPU 合成像素映射精确化**：`MaskPainterCompose.shader` BASE/LAYER/TRANSFORM 输出像素→画布像素改为整数公式 `min + (2p+1)*bw/(2*out)`，与 CPU 一致；修复 2048→768 预览约 8 万像素偏 1 格（此前 CPU/GPU max=141；实测 `Direct GPU base vs base nearest diffPx=0`）。

### 修复
- **钢笔：拖动锚点/重合点拉手柄调曲线，直接拖段弯曲线**：
  - 普通拖动已有锚点/首尾重合点 = 拉出或调整**对称方向手柄**（弯曲进入/离开该锚点的曲线，含闭合最后一段）；`Ctrl+拖动` = 移动锚点（保持旧移动能力）；`Alt+点击` = 收回出方向手柄；`Alt+拖手柄` = 单侧调整。
  - 新增 `PenDragKind.Segment` + `HitTestPenSegment`：未命中锚点/手柄且无未闭合当前路径时，命中闭合路径任意段（含最后一段，最后段优先）→ 拖动平移两端控制点；直线段自动拉出 1/3 共线控制点再跟随光标（中点精确跟随）；平滑锚点保持对称；`Esc` 取消可恢复两端手柄；不再误新增锚点/新路径。
  - 点击起点闭合且最后锚点与起点重合时，保持按下继续拖 = 拉最后锚点手柄（`Ctrl` 按住则移动最后锚点）。
  - 工具提示/闭合状态文案更新。
  - 真实鼠标验证：拖最后锚点（pos 不变、out/in 对称、undo+1）；拖最后段中点（锚点不动、两端手柄改变、undo+1、未新增锚点）；首尾重合点拖动（pos 不变、生成闭合回环曲线、undo+1）。
- **选择贴图即以所选贴图为底图**：
  - `SetTargetTexture` 同贴图早退分支：若 `_baseSource != TargetTexture`（底图被 `设为底图…`/工程/PSD 替换）或底图缓存与当前贴图不一致，则强制以所选贴图重建底图、保留图层、标记未保存（旧版直接 return 导致底图不变）。
  - 切换贴图分支：`_targetTexture` 更新后立即 `_baseSource=TargetTexture`；新增 `ForceBaseFromSelectedTexture()` 在缓存恢复/新建文档后强制重读所选贴图底图并刷新画布/实时预览。
  - `EnsureBasePixels` 按 `_baseSource`/`_basePixelsFor` 校验：导入底图（`ImportedImage`）与空底图保持，`TargetTexture` 缓存不匹配时重读；避免任何路径沿用旧贴图/旧底图。
  - 探针：A→B→A 底图 diff=0；底图被替换为导入图片后再次选择当前贴图 → 恢复 `TargetTexture` diff=0；A 编辑→B→A 图层保留且底图=A；真实鼠标点贴图列表切图 → target/base/`_basePixelsFor` 一致 diff=0。

### 验证与回归
- `V0122PerfProbe`（基线/优化后/6 档连续性）、`V0122VerifyProbe`（增量 vs 全量 GPU/CPU，全部 PASS，max=1）、`V0122Pen2Probe`（钢笔 13/13 + 底图 3/3 PASS）、`V0122BreakProbe`（画笔各环节耗时拆分：PaintUV、CaptureStrokeTiles、预览区间/上传）；
- 真实鼠标：快速横滑画笔连续、拖锚点拉手柄、拖最后段、拖重合点、点贴图列表切图（均截图+日志，内部证据）；
- 生产自检：`自检（不改材质）` 23 项 PASS + `自检 v0.12（PSD/GPU/HUD/混合）` 6/6 PASS；
- 未新增第三方代码/素材/依赖；PSD codec 11 文件未改；`Editor/` 仍 45 文件；`LICENSE.md`/`THIRD_PARTY_NOTICES.md` 未改。

## v0.12.1 — 变换实时预览 / 图片作选中层底图 / 多图层同时变换 / 钢笔闭合锚点编辑（2026-12-19）

> 四项交互/渲染修复；`.mpmask`/PSD 格式与设置键不变，可直接覆盖升级。验证见 [VALIDATION_REPORT.md](VALIDATION_REPORT.md)；开发证据保留在作者内部工作区，不随公开包分发。

### 修复
- **自由变换过程中实时渲染**：
  - 画布合成预览：变换层实时参与底图/其它图层/混合/透明度合成，预览 bbox 覆盖实时变换后的目标范围（画布外也能看到），不再只画一张未合成贴图；变换框只画边框/手柄/中心点。
  - 场景模型实时预览：拖动缩放/旋转/移动时同步刷新 `_realtimePreviewTexture` 并 `SceneView.RepaintAll`（约 30ms 节流；松手/确认强制刷新）。
  - GPU：`Hidden/MaskPainterCompose` LAYER pass 新增 `_UseTransform` 分支——按统一变换的层目标中心/尺寸/角度把画布像素逆映射到源层，4-tap 预乘 alpha 双线性（与确认 `ResampleTransform`/CPU 重采样同公式），再走原有 W3C 混合/不透明度合成；层贴图缓存/预算不变。CPU 回退路径用 `TryGetTransformSample` 同样支持。
  - 实测：变换中画布/场景实时预览 GPU 与 CPU 逐像素 max=0；拖动期间场景 realtime 贴图 13,222 像素变化（1024×1024、overrides=7）。
- **图片作为选中图层底图（选中哪层只调整哪层）**：
  - 已有文档 `添加图片…`/拖入图片：优先作用于当前选中像素图层（多选时以当前活动层为准；活动层无效才退回选中节点）；不再无条件新建层。空层（无像素或全透明）→ 图片原尺寸居中直接成为该层图像；已有内容→图片铺在下方、原内容保留在上层，bounds 取并集；仅该层变化，其它图层（包括其它已选层）不动。
  - 载入后自动进入自由变换；`Esc` 取消恢复导入前；确认后 `Alt+Z` 一步撤销回导入前（含载入+变换）；取消不留下多余撤销。
  - 无可用选中像素层（如仅选中分组）→ 回退现有新层逻辑（插入当前分组/选中位置），不破坏原有行为。
  - `载入到当前图层`（`LoadMaskCopy`）：显式只作用于当前选中像素层（活动层/选中节点；分组无效时提示），其它层不动，可撤销；状态文案更新。
  - `设为底图…` 保持全局底图/新工程语义；逻辑/拖放提示/按钮 tooltip 同步更新。
- **多图层/分组同时自由变换**：
  - `Ctrl+T`/工具栏 `自由变换`：变换目标 = 选中集合展开（顶层选中像素层；选中分组递归展开全部像素子层；跳过空层/全透明层），统一包围盒；各层按统一缩放/旋转/平移独立推导目标中心/尺寸/角度并重采样；未选中/分组外图层完全不动。
  - 选中分组时保留分组选择（可连续整组变换）；多选时保留原选择，`_activeLayer` 指向首个像素目标；单层行为不变（含再次 `Ctrl+T` 确认）。
  - 确认时一次推入包含全部受影响层像素快照的撤销状态（`UndoState.pixelSnapshots`；撤销恢复各层像素/bounds/opacity/blend，一步生效）；取消恢复全部；确认前校验合计像素上限（单层 1.2 亿/合计 1.6 亿）防止极端 OOM。
  - 变换中保存/另存/导出先提交变换再写盘（`EnsureTransformCommittedForIO`）；`ClearMask`/`CreateMask` 清理变换状态。
- **钢笔闭合后最后/重合锚点可拖动**：
  - 命中优先级重写：当前未闭合路径 > 后画/上层闭合路径；同层锚点 > 手柄；距离差 ≤0.75px 视为重合，按“后加入/最后锚点、锚点优先”取顶层（`ConsiderPenHit`）。闭合路径末锚点与首锚点重合时，拖动命中最后锚点；`CloseCurrentPenContour` 后仍可继续编辑任意锚点/手柄。
  - 点击起点闭合时若最后锚点与起点重合，保持按下可直接拖出最后锚点（`_penDragKind=Anchor` arm 在闭合后的最后锚点；不移动不产生改动）；未重合时闭合行为不变。
  - 闭合锚点拖动首次改动推入“调整钢笔锚点/手柄”撤销；撤销恢复闭合路径；`RebuildPenOverlay`/重绘正常；工具提示与闭合状态文案更新。
  - 真实鼠标验证：闭合路径最后锚点从 `(0.330,0.500)` 拖到 `(0.380,0.580)`，撤销计数 +1；开发探针覆盖非重合拖动、重合 tie-break、闭合手势拖动、撤销恢复。

### 验证与回归
- `V0121Probe`（开发期，已清理）**26/26 PASS**：多选变换启动/实时预览/GPU==CPU（max=0）/移动确认与未选层不变/撤销/取消/旋转缩放/单层 toggle/保存中变换；分组展开与变换；图片入空层/非空层（原内容在上）、取消恢复、确认+一步撤销、多选只作用活动层、`LoadMaskCopy` 只作用选中层+撤销；钢笔闭合后最后锚点拖动/撤销/重合 tie-break/闭合手势拖动；场景实时预览 changedPx=13,222、GPU==CPU max=0。
- 生产自检保持 PASS：`实时蒙版绘制/自检（不改材质）`（23 项）+ `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）`（6 项）。
- 附加边界探针（已清理）**3/3 PASS**：仅选中空分组/空层时不变换任何图层（不会把未选中的活动层卷入）；`active` 与选中项不同时只变换选中图层。
- 未新增/修改第三方代码；PSD codec 11 文件未改（哈希不变）；`Editor/` 仍为 45 文件（41 `.cs` + shader + asmdef + 包内 `LICENSE.md` + `THIRD_PARTY_NOTICES.md`）。

## v0.12.0 — 开源合规审核与整改（2026-12-19 后置，代码未改，包/文档更新）

> 完整审核见 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)；发布前按 [PUBLISHING_CHECKLIST.md](PUBLISHING_CHECKLIST.md)。

- **公开包移除含用户/第三方美术的截图**：原 `screenshots/` 12 张实拍含用户工程贴图缩略图/真实贴图/模型 UV 或本机路径；已移出公开 dist/zip（仅保留作者内部证据，不随公开包分发）；文档改为“内部证据、不公开”。
- **第三方声明重写并补齐完整许可文本**（`THIRD_PARTY_NOTICES.md` + `NOTICE`）：逐项准确版权与许可——psd-tools（MIT，1.28 LICENSE: Copyright (c) 2019 Kota Yamaguchi）、ag-psd（MIT，2016 Agamnentzar；附注图片/笔刷与 pdf.js Apache-2.0 CMYK 系数未使用）、Paint.NET PSD Plugin（MIT + 部分 BSD-3-Clause，Jonas Beckeman 2006）、PhotoCraft（**MIT OR Apache-2.0**，Copyright (c) 2026 ArtCraft Team and the PhotoCraft contributors；更正此前“MIT / storytold”表述，并补充 `MaskSelection.cs` 抗锯齿思路归属）、Adobe 规范、Unity Companion License 只读参考说明、开发工具/真实样例声明、商标免责声明。
- **unitypackage 内置许可**：新增 `Editor/LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md` 并重新导出（43 代码 + 2 许可文件 + `.meta`）；满足 MIT “随副本附版权与许可声明”。
- **文档脱敏**：`VALIDATION_REPORT.md` 去除本机绝对路径/用户名/用户文档名 文件名；`PSD_CODEC_REPORT.md` 去除 用户文档名 与内部清单引用并更正许可段；公开文档增加“内部路径/真实样例/截图不随公开包分发”声明。
- **内部证据移出公开包**：`archive/`（旧文档含本机路径/素材名）、`PSD_CODEC_FINAL_MANIFEST.md`、旧 `THIRD_PARTY_NOTICES_PSD.md`、`screenshots/` 改存 `work/v012_internal/`（不发布）；README 索引更新。
- **发布清单与 `.gitignore`**：新增 `PUBLISHING_CHECKLIST.md`（公开仓库结构、禁止提交清单、检查命令、维护规则）与 `.gitignore` 模板；明确 `work/`、参考副本（psd-tools/Unity PsdImporter 等）、真实 PSD/贴图/模型、截图不得进公开仓库。
- **审核结论**：无 GPL/AGPL、无未声明第三方代码/二进制/素材随包；参考项目均 MIT/BSD-3/MIT OR Apache-2.0；残余风险低。代码未改动（PSD codec 11 文件哈希与冻结清单一致）；unitypackage 与 zip 因许可文件/文档更新而重新打包，SHA-256 见 `SHA256SUMS.txt`。

## v0.12.0 — 2026-12-19

**主题：PS 式图层/画布外像素、纯 C# PSD 互通、自由变换、撤销预算、自动保存/恢复、GPU 合成、硬件 HUD、保存/另存/导出/设置/场景锁。**

### 新增
- **PS 式图层与可变边界**：每层独立 `bounds`（画布坐标、左下原点）；**画布外像素保留不裁切**；画布预览把画布外区域压暗；图层缩略图包含画布外内容；导出只取画布内。底图/场景贴图/导入图片解耦（`_basePixels` / `_baseSource` / `_targetTexture`）。
- **图层属性**：不透明度（0–255）、混合模式（20 分离 + 6 非分离，PSD 4 字符键；`MaskBlend` CPU 参考实现，W3C/PS 公式）；分组/解组、拖拽排序、复制/删除、重命名、显隐。
- **纯 C# PSD 编解码模块**（`Editor/Psd/`，11 文件约 7.1k 行，运行时不依赖第三方）：导入 8-bit RGB/RGBA/灰度、组、隐藏层、剪贴、不透明度、混合键、文字/形状/智能对象缓存栅格化、调整/填充/效果烘焙、蒙版、负/超画布 bounds、中文名、`0x4D50` 底图标记；导出像素层+组+隐藏+bounds+RLE+合并图+标记；不合并图层。
- **PSD 导入确认窗**：底图规则（自动/全部作为图层/最底层作底图）、强制栅格化/烘焙清单、警告、继续/取消；已有文档追加为图层（居中、底图不变、可撤销）。
- **PSD 桥接**：副本复制去重（`Assets/MaskPainter/PSD/`）、当前文件/回写、底图提取与切回；`ExistingDocumentHasBase=true` 时不抽底图（全层保留），前端 fold-back 幂等。
- **图片导入/拖放**：PNG/JPG（Unity）+ TGA/BMP（纯 C#）；拖入窗口/按钮/设为底图；空文档→图片作底图新工程；已有文档→新层居中+自由变换；SHA-256 内容去重；`Assets/MaskPainter/Images/`。
- **自由变换**：四角/边缩放（Shift 等比）、框外旋转（Shift 15°）、框内移动、−90/+90/重置/确认/取消、`Ctrl+T`、`Enter/Esc`；确认后半浮点 GPU 或 CPU 双线性重采样（alpha 预乘），可产生负/超画布 bounds；撤销支持新层/已确认层。
- **工程 `.mpmask`（MPK1）**：JSON manifest + Deflate 分段（base→层先序→选区）+ 尾部 SHA-256；原子写 + `.bak`；保存/读取底图、图层（含画布外）、组、选区、显示模式、当前层、关联贴图 GUID、设置；PNG 四种内容、JPEG 四种内容+质量导出。
- **保存/另存/导出体系**：`Ctrl+S` 保存当前；`Ctrl+Alt+S`/`Ctrl+Shift+S` 另存为；`导出…` 导出副本；`导出到电脑…`（Downloads）；默认格式、覆盖确认、记住目录、默认路径、内联反馈、打开文件夹；`另存为` 工程/PSD 成为当前文件，PNG/JPEG 不改当前。
- **撤销预算**：64×64 分块写时复制（tile）；默认 **100 步 / 512 MB**；选区操作只捕获选区 bbox；整层/结构/变换用整层或轻量快照；超限淘汰最旧；≥75% 黄条 / ≥95% 红条 + `清理旧撤销`（保留较新一半）；`Alt+Z`/菜单撤销/工具栏撤销数（无重做）。
- **自动保存/恢复**：默认 10 分钟（空闲才写）；`.mpmask` 原子更新 + `.bak`；PSD/未保存文档只写恢复点；`Autosave/` 扫描；底部 `恢复/忽略` 两行紧凑提示；关窗恢复点；`恢复` 打开为未保存脏文档。
- **设置窗**：默认格式、自动保存、锁定场景保存、覆盖确认、撤销步数/内存、GPU 优先级、HUD、导入复制/去重与栅格化提示、重置默认、路径说明；EditorPrefs 前缀 `MaskPainter.v012.`。
- **场景保存锁定**：临时可写快捷键配置（`MPLock<时间><随机>` 字母数字）清空 `Main Menu/File/Save`、`Save As...`；解锁/关窗/重载/退出切回并尝试清理；原配置与自定义快捷键不被修改；`InitializeOnLoad` 崩溃恢复；失败如实提示。**仅快捷键**。
- **GPU 合成/变换**：`Hidden/MaskPainterCompose` shader（4 pass：BASE/LAYER/COPY/TRANSFORM）+ `MaskGpuCompositor`；`ARGBHalf` 中间 RT + 最终 `ARGB32` 单次量化；整数像素中心采样；图层贴图按 `(id, version, ref, bounds)` 缓存；GPU 优先/自动/CPU 优先；不支持混合/超 2GB 贴图/异常自动回退 CPU；覆盖画布预览、实时预览、可见合成/导出、PSD 合并图、变换重采样。
- **硬件 HUD**：画布右下角常驻，1 秒采样；CPU/进程内存（`K32GetProcessMemoryInfo`，避开 Unity Mono `WorkingSet64` 坑）/GPU/显存（Windows PDH 英文计数器 3D+HP3D；DXGI 显卡名）；不可用 `—`；CPU 高/内存高暖色；设置可关；后台线程 + 超时 + 缓存；无网络、无第三方依赖。
- **自检**：`MaskPainterV012SelfTest`（6 项：默认参数、26 混合键、PSD 往返、GPU 合成/变换 vs CPU、HUD）；旧自检 23 项保持 PASS。
- **文档**：新 `README.md`、`CHANGELOG.md`、`VALIDATION_REPORT.md`、`OPTIMIZATION_ROUNDS.md`、`PSD_CODEC_REPORT.md`、`PSD_CODEC_FINAL_MANIFEST.md`、`THIRD_PARTY_NOTICES*.md`；旧文档归档 `archive/`。

### 修复/改进（相对开发中间态 & v0.11.2）
- PSD：`0x4D50` 底图标记读取；`ExistingDocumentHasBase=true` 不再抽底图；未剪贴调整层作用范围为 0 的 `processed` 列表 bug；合并图按白底 matte 反算/写出；全局光角度资源 `0x040D`；效果 knockout/描边顺序；剪贴链在基底效果前；形状 SoCo/GdFl 覆盖；线性渐变几何；组效果扁平化；`ClippingAlphaApplied` 防导出二次裁切；导出/回导多例 changedPixels=0。
- GPU：半浮点中间 RT 修复逐层 8-bit 量化累积；`_OutRes` 整数像素映射修复预览缩放边界 34 像素差异；`float4`/最近邻/SoftLight 公式修正；`GPU 合成` 与 CPU 预览/可见/导出/变换 max≤1。
- 场景锁：从“直接 rebind 默认只读配置”失败改为“临时可写配置”方案；修复 `Invalid profile id`（配置名只允许字母数字且不宜过长）。
- 恢复条：按钮被文本挤出/裁切 → 改为信息/说明/按钮三行右对齐；底部固定栏高度 198；左栏滚动区相应缩短。
- 设置窗：场景锁定标签截断 → 缩短并加说明行；GPU 说明改为实际覆盖范围（PSD 调整/烘焙仍 CPU）。
- 空文档/切图后保存状态残留：`ClearMask`/`SetTargetTexture` 重置当前文件/保存时间/反馈/恢复路径；空状态不再显示旧工程路径。
- 自动保存文案：当前工程自动保存后底栏显示 `自动保存 HH:mm:ss`（不再被清空）；恢复点 3 行提示。
- 导出弹窗清理无效自赋值告警；窗口版本注释更新 v0.12.0；初始 HUD 采样与 1 秒 UI 刷新。

### 兼容性/迁移
- 新工程格式 `.mpmask`；v0.11.x PNG 蒙版仍可用「载入已有蒙版/图片」/拖入/设为底图，不自动迁移图层结构。
- 设置使用新前缀 `MaskPainter.v012.`；旧 `MaskPainter.*` 不受影响。
- 旧 `MaskPainterStorage`/`SaveMask()` 保留旧 PNG 兼容路径；新保存/另存/导出不再主导旧 `Masks`。
- 快捷键：撤销为 `Alt+Z`（窗口内与菜单级）；`Ctrl+Z` 保留给 Unity 场景撤销；无插件重做。

### 已知限制
见 `README.md` §13 与 `VALIDATION_REPORT.md` §7。

---

## v0.11.2 — 2026-12-19（上一版）
- 修复调色板 HSV 色域/色相条方向颠倒导致指针错位；吸管光标改十字准星 + 中心点 + 取样范围框 + 悬停色块/hex 预览。
- 旧版说明与验证见 `archive/`。

## v0.11.1 / v0.11.0 / v0.10.0 …
- 详见 `archive/README_v0.11.2.md`、`archive/VALIDATION_REPORT_v0.11.2.md`、`archive/OPTIMIZATION_ROUNDS_v0.11.2.md`。
