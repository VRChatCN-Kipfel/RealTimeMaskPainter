# 验证报告 — RealTimeMaskPainter v0.12.13

- 日期：2026-12-19 ~ 2026-12-21（v0.12.0 最终回归 12-19 16:48–16:51；v0.12.1 修复回归 12-19 16:55–17:40；v0.12.2 性能/钢笔/底图回归 12-19 19:43–21:15；v0.12.3 默认底图层回归 12-20 18:36–19:45；v0.12.4 UV 区域快速选择回归 12-20 19:55–20:30；v0.12.5 界面/边缘拓补回归 12-20 20:20–21:10；v0.12.6 补洞/覆盖层回归 12-20 20:40–21:30；v0.12.7 界面/调色器回归 12-20 21:25–22:05；v0.12.8 拾色器/图层滑块/按钮尺寸回归 12-21 20:00–20:45；v0.12.9 棋盘格/混合模式/重做回归 12-21 20:25–21:30；v0.12.10 拖拽导入/多格式回归 12-21 21:00–21:20；v0.12.11 PSD 导入入口/兜底回归 12-21 21:33–21:52；v0.12.12 PSD 清晰度/预览采样回归 12-21 22:03–22:30；v0.12.13 七项功能/PSD 位深/真实输入回归 12-21 23:06–23:55）
- 环境：Windows 10 64-bit；Unity **2022.3.22f1**（工程 `<local-unity-project>`，Built-in 管线，Linear，场景 `Assets/5-31-1.unity`）；CPU i5-14600KF（20 线程）；GPU AMD Radeon RX 6900 XT 16 GB（D3D11，Shader Model 5.0）；Photoshop 2023 24.5.0（仅对照/夹具）。显示器 125% 缩放。
- 交付物：`RealTimeMaskPainter_v0.12.13.unitypackage`（42 个 `.cs` + `Shaders/MaskPainterCompose.shader` + asmdef + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`，共 46 文件 + `.meta`，含 `Psd/`）、源码目录、zip、公开文档与许可声明。
- 构建：离线 `compile_check`（Unity 自带 Roslyn + netstandard 2.1）0 error；Unity 编辑器编译 0 error；剩余仅非阻断 warning（旧字段未使用、PSD 内一处未使用变量、PSD 报告已知项）。

> 开发期探针位于 `Assets/Editor/MaskPainterDev/`，最终交付前已全部删除；生产自检保留在插件菜单。原始 PSD/截图/日志在 `<internal-evidence>/`，PSD 独立验证证据见 `<internal-evidence>/psd_codec/`（随 `PSD_CODEC_REPORT.md` 引用）。
>
> **公开版脱敏说明**：本报告为公开脱敏版；`<internal-evidence>` 为作者本机内部路径（不随公开包分发）。含用户工程贴图/缩略图、真实 PSD 图层或本机路径的实拍截图、真实 PSD/贴图样例、PS 夹具与内部清单**不随公开包分发**；文中截图文件名仅为内部证据编号。真实样例名称仅用于说明验证覆盖，版权归各自作者。开源合规审核与整改见 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)。

---

## 0. v0.12.13 七项功能 / PSD 16·32-bit / 真实输入验证（本次，相对 v0.12.12）

> 要求：PSD 更多结构与 16/32-bit；快捷键焦点；图层面板滚动；向下剪贴 Ctrl+Alt+G；移动工具+移动组与变换目标；选框 Shift 等边；设置面板排版。3 轮审计/实测；`V0133V` 20 PASS、`V0133P` 13 PASS；真实 16-bit 样本；自检 23+6；未创建 tag/Release。

### 0.1 代码审计结论（按环节）

| 项 | 根因/设计 | 修改文件 | 验证 |
|---|---|---|---|
| PSD 16/32-bit | 原 reader 仅 8-bit；16-bit 层记录在 `Lr16`、32-bit 在 `Lr32`；通道/合并图压缩含 ZIP 预测 | PsdReader/PsdBinary/PsdRasterizer/PsdTypes/PsdCodec/PsdBridge/PsdImportWindow | V0133P 13 项；真实 `成品海报.psd`；Python 独立解码对照 |
| 快捷键 | 点击画布不释放 TextField 焦点 → `editingTextField` 常 true → 顶部 return 全部挡住 | RealTimeMaskPainterWindow.cs | 真实 Ctrl+T/Ctrl+Enter/V/Ctrl+Alt+G/Ctrl+Alt+U；合成全表 |
| 图层滚动 | `ScrollWheel.delta.y` 向下为正，旧 `-=` 反向，顶部向下滚被 clamp 0 | LayerList.cs | 合成滚轮/滚动条/行拖动；真实滚轮 0→733.6；真实层点击 |
| 向下剪贴 | 新 `clipping` 数据/CPU 合成/GPU 回退/结构快照/工程/PSD/UI | 多文件（见 README §0） | V0133V 剪贴 6 项；真实 Ctrl+Alt+G；截图 |
| 移动工具/变换 | 新 `MaskTool.Move`；移动图层/组目标解析；结构快照补 x/y | Tools.cs/Window.cs/ColorLayers.cs/UX.cs | 真实 V+拖动只动目标层（Δ0,-1）；合成精确 +10,+5/+4,+3；组/单层变换目标 |
| 选框 Shift | 原 Shift=加选；按需求改等边约束；模式改工具选项/Alt | UX.cs/Window.cs/Tools.cs | 50×50 vs 50×20；Shift 不累加（10×10） |
| 设置排版 | 长文案堆叠/分组弱/标签不对齐 | MaskPainterSettingsWindow.cs | 默认值检查；截图 10 分钟默认、分组对齐 |
| 自审修复 | 剪贴基底 alpha=0 未记录 base；底部提示 3 行裁切；测试预置覆盖默认值 | MaskDocumentCore.cs/LayerList.cs | V0133V PASS；截图；恢复默认 10 分钟 |

### 0.2 PSD 位深与结构（量化）

- 真实 16-bit `成品海报.psd`：3435×2160，16-bit RGB，49 层记录 / 9 根 / 20 像素叶 / 24 强制栅格化 / 警告 3；导入确认窗 `SourceBitDepth=16`，头部“位深 16-bit → 8-bit”；主机导入 27.3 s；状态“位深 16-bit → 8-bit，强制栅格化 24 项；底图=图层 1；警告 3 条”。合并图 (10,10)=156,216,250,255 与 Python 独立解码逐值一致；主机合成 (10,10)=156,207,250,255（调整/效果近似）。图层 13 原始 RGBA 参考（Python ZIP+16 位预测）为 62,161,240,255；主程序该层因蒙版/剪贴调整烘焙为 66,153,255,18（属既有烘焙语义，非解码错误）。
- 合成样本（自写 `gen_depth_psd.py`，W=64）：16-bit raw、16-bit ZIP+预测、32-bit raw、32-bit ZIP+预测、16-bit Grayscale；主机导入输出与预期逐值一致（§0.1：bottom 42,42,128,255；top 255,51,204,191；merged 212,59,185,255 / 232,79,185,255；Gray 82,82,82,255）；状态/警告均标注 16/32-bit → 8-bit。
- 明确失败：CMYK、depth 7、PSB 各自 no-window + 原文原因（见 V0133P 日志）；未静默降级/Skip。
- 算法来源：Adobe Photoshop File Formats Specification（公开格式文档）+ 本项目原创（PackBits/预测/深度转换/块解析）；ZIP 用 .NET 内置 DeflateStream；无第三方源码/素材。

### 0.3 功能/真实输入实测

- `V0133V`：剪贴裁剪/隐藏基底/撤销重做/工程/底层与分组拒绝/GPU 回退；移动图层/组/撤销/重做；变换组/单层；选框等边/自由/不加选；快捷键 8 工具+U+Ctrl+T/Ctrl+Enter/Ctrl+0/1；编辑焦点；滚轮双向、滚动条、行拖动；设置默认值。
- 真实输入：Ctrl+T 变换启用；Ctrl+Enter 钢笔转选区；V 切 Move；Ctrl+Alt+G 剪贴=True；Ctrl+Alt+U 正常到达；滚轮 0→733.6、行选择 图层31→图层8；界面截图（`v0133_final_main.png`、`v0133_settings_final.png`、`v0133_psd16_window.png`、`v0133_main_clip.png`、`v0133_move_tool.png`）。
- 回归：60.psd 8-bit 9 层/星澜；图片拖入独立层；显隐改变并逐字节恢复；工程保存/读取层/像素/合成逐字节一致；PSD 原生剪贴导出→重导入 `clip=True/applied=True/rightA=0/left 255,0,0,255`；自检 23+6 PASS；控制台 0 error。

### 0.4 轮次审计（“现在还有什么不足、哪里还可以改进”→ 已落实）

1. 第 1 轮后：剪贴基底 alpha=0 时 `continue` 提前跳过 clipBase → 不裁剪；footer 46px 折 3 行裁切；测试 AutoSave=0 覆盖默认导致设置截图误显示“关闭”。→ 修复 clipBase 顺序；footer 62px+精简；EditorPrefs 删除恢复默认 10。
2. 第 2 轮后：16-bit 真实样本 ZIP 预测/合并 raw 需分开校验；32-bit 需 raw/ZIP+预测/灰度；RLE 无真实样本；PSD 导出剪贴需验证只裁一次。→ 加 Python 独立对照、4+2 合成样本、RLE 启发式并明示未验证、PSD roundtrip 测试通过。
3. 第 3 轮后：真实拖拽/滚动条自动化不稳；剪贴 GPU 无实现；分组剪贴/PSB/CMYK/16·32 内部管线缺失；设置未逐控件真实点击。→ 剪贴 GPU 回退 CPU 并提示；分组/底层拒绝；限制写入 README/报告；footer 修复。

### 0.5 未验证/不支持（明确）

- PSD：PSB/CMYK/Lab/索引色/其他位深不支持并明确报错；16/32→8-bit 有精度损失；32-bit 无 HDR 映射；16/32 RLE 实现但无真实 PS 样本，32 RLE 行计数启发式；16/32 Grayscale 仅合成样本；`Lr16/Lr32` 之外布局不支持；未测 16/32-bit PSD 导出。
- 剪贴：分组/剪贴到组 alpha 不支持；GPU 回退 CPU；仅基底像素 alpha；PSD 导入仍烘焙剪贴。
- 移动：无自动选择；跳过空层；真实自动化拖拽仅验证目标层（位移由合成路径精确验证）；真实 Shift 鼠标选框拖拽未测（Event.shift 合成）；真实窗口滚动条/行拖动自动化不稳定，由同一 Handler 合成事件验证。
- 设置：未逐控件真实点击；默认值与行为检查通过。
- 其它：未重跑 v0.12.12 预览 PSNR（未改预览路径，新增剪贴时 GPU 回退）；未做 8192 大图/实时预览场景实拍。

---
## 0A. v0.12.12 PSD 清晰度 / 预览采样验证（本次，相对 v0.12.11）

> 要求：定位同 PSD 在 PS 清晰、插件模糊的根因（PSD 解析/文档生成/纹理上传与渲染），用量化证据；修复并保留既有 PSD/图层/保存/图片导入行为；无法同等清晰度时明确说明。样本 `表情参考.psd`（1865×2052，用户截图样本）+ 高频 `sharp.psd`（1600×900，1px/2px 条纹/棋盘）+ `60.psd`；`V0132`（前后量化）/`V0132V`（13 项 PASS）；探针已清理。

### 0.1 根因（量化）

- **PSD 解析/图层生成：全分辨率，无低清缓存**
  * `表情参考.psd` 15,658,473 B；60 layer records、59 Roots + 自动底图 `背景`、57 项强制栅格化；`maxLeaf=2019×2052`；`BaseRgba`/`MergedCompositeRgba` = 15,307,920 B = 1865×2052×4；`PsdReader/PsdRasterizer` 未使用缩略图/预览资源。
  * 导入后 `_basePixels` 3,826,980 px 与 BaseRgba **maxDiff=0、PSNR=∞**；全分辨率可见合成 vs PSD 合并图 **PSNR 57.91 / RMSE 0.325 / maxDiff 30**（烘焙近似，非分辨率损失）。
- **纹理上传/渲染：两处真实缺陷**
  1. **画布预览固定 768 上限**：样本 bounds 2450×2052（图层超画布 minX=-160）→ 预览 768×643、previewScale 0.3135、493,824/3,826,980 px（12.9%）；预览上采样 vs 全分辨率 PSNR 24.57、RMSE 15.07、梯度能量比 0.582；231% 视图 screenRatio≈0.31（约 3.2× 放大）。全分辨率合成 vs PSD 合并图 57.91，证明问题只在预览。
  2. **GPU 负 bbox 原点 1px 偏移**：shader `CanvasPixelCenter` 旧 `(int)(_BBoxOrigin.x + 0.5)` 负数向零截断（-160→-159）。GPU vs CPU：画布 503,247/3,826,980 像素差>2、239,808 差>10、maxDiff 255、RMSE 12.03；CPU 预览 vs 全分辨率 PSNR 91.60，GPU 25.38；`60.psd`/`12345.psd`（原点 0）GPU=CPU max≤1。
  3. **实时预览上限 1024**（仅 target 贴图启用；PSD 新文档无 target）。

### 0.2 修改

- `RealTimeMaskPainterWindow.cs`/`.ColorLayers.cs`：`PreviewSize=768` 仅最小长边，新增 `PreviewMaxDim=4096`；`ComputePreviewTargetScale` = clamp(`_viewDisplayScale × pixelsPerPoint`, 768/长边, 1) 且 ≤4096/长边（1 预览像素≈1 物理屏幕像素；100%+ 1:1 源像素）；`UpdateMaskPreviewFromLayers` 使用该比例并记录 `_previewScale`；`DrawCanvas` 检测 displayScale 变化 → 100ms 防抖 `Schedule/FlushPreviewViewRefresh`；`PreviewQualitySuffix` 在降采样时于工具栏显示 `预览降采样 x.xx×（上限 4096）`/实时预览降采样；缩放标签 tooltip 更新。
- `Shaders/MaskPainterCompose.shader` Pass 0/1：`(int)floor(_BBoxOrigin.x + 0.5)`（y 同）。
- `RealtimePreview.cs`：`RealtimePreviewMaxDim 1024→4096`。
- 未改：PSD codec 11 文件、PSD 导入/扁平化兜底、图层/显隐/混合/撤销、保存读取、图片/WIC 导入、调色器/滑块/棋盘格。

### 0.3 探针结果（`V0132V` 13 项 PASS）

| 检查 | 实测 |
|---|---|
| A `打开…` 无底图（新文档） | base 哈希与 PSD BaseRgba 一致；59 roots；全分辨率 vs 合并图 PSNR 57.91（maxDiff 30）；预览 2450×2052、scale 1.000、needed 1.000、screenRatio 1.000、**PSNR 99.00、梯度比 1.000**、无提示；**GPU=CPU maxDiff 1** |
| B `打开…` 已有底图 `1_tuned_195219` | Roots 61（60 PSD + 底图）；PSD 59 层内容与新文档一致、底=背景；预览 2450×2052、PSNR 99.00、梯度 1.000 |
| C `打开…` 底图 + 新建图层 | Roots 62；新层 `图层 2` 保留；PSD 内容一致；预览 2450×2052、PSNR 99.00、梯度 1.000 |
| D `添加 PSD…` 入口 + 底图 + 高频 `sharp.psd` | 追加 `sharp`；预览 2048×2048、PSNR 99.00、梯度 1.000 |
| E `拖入` 入口 + 底图 + 新建图层 + 高频 PSD | 追加 `sharp`（Roots 3）；预览 2048×2048、PSNR 99.00、梯度 1.000 |
| F/F2 `打开…` 无底图 + 高频 PSD | 新文档 1600×900；预览 1600×900、PSNR 99.00、梯度 1.000；1px 条纹 255/0 在预览保留 |
| G 正常 `60.psd` | 9 层/文字 `星澜`；预览 1024×1024、PSNR 99.00、梯度 1.000 |
| H 回归 | 图片拖入独立层；隐藏/显示合成恢复；工程保存/读取层数/签名/导出逐字节一致 |
| I 降采样提示 | 模拟 4096 上限：` · 预览降采样 0.50×（上限 4096）` |
| UI 实拍 | 表情参考新文档 231%：displayScale 0.9866、预览 2450×2052、scale 1.000、suffix 空；`v0132_ui_sharp.png` |

| 指标 | 修复前 | 修复后 |
|---|---|---|
| 预览纹理 | 768×643（12.9%） | 2450×2052（100% 1:1） |
| previewScale / 231% screenRatio | 0.3135 / 0.31 | 1.000 / 1.000 |
| 预览 vs 全分辨率 PSNR / 梯度比 | 24.57 dB / 0.582 | 99.00 dB / 1.000 |
| GPU vs CPU maxDiff / RMSE | 255 / 12.03（503,247 px>2） | 1 / 0.01（0 px>2） |
| 全分辨率 vs PSD 合并图 | 57.91 | 57.91（未变） |

### 0.4 限制（明确）

- 预览 bounds 长边 >4096（8192 画布/大量画布外像素）→ 4096 降采样并工具栏显示倍率；4096 及以下 1:1；8192 样本未实导，提示用字段模拟。
- 缩放 >100% 源像素双线性放大（同 PS，不增细节）；>100% 预览仍保留 1:1 源像素。
- PSD 智能对象/文字缓存像素低清无法补；烘焙近似（样本 PSNR 57.91/maxDiff 30）；非预览模糊。
- HiDPI 按 pixelsPerPoint 采样；实时预览（场景材质）上限 4096、超过提示/降采样；目标贴图过滤/压缩影响模型观感；样本无 target 未做场景实拍。
- 性能/内存：100% 预览可达数 MP（样本 2450×2052≈5.0M，约 20MB 纹理+20MB 像素数组）；缩放 100ms 防抖；CPU/非分离合成更慢；未验证 8192²+多层 100% 性能。
- 图层缩略图仍 96px 仅面板用；导出/保存全分辨率未改。

---

## 0B. v0.12.11 PSD 导入修复验证（相对 v0.12.10）

> 要求：定位“打开工程失败：<PSD 路径>”根因（PSD 打开/底图与画布准备/烘焙阶段 + 失败 PSD 结构差异）；PSD 导入不依赖预选底图，无底图/新建图层均能烘焙且不再显示“打开工程失败”；无法处理 PSD 明确失败。`V0131V`（17 项）、`V0131`、`V0131P2`（根因取证，探针已清理）；样本为真实 `Pictures/12345.psd`（用户截图样本）与 `60/fs1/123/23456/4.psd`。

### 0.1 根因结论

- **失败阶段**：`打开工程失败：C:/Users/.../Pictures/12345.psd` 来自 `OpenProjectDialog`（旧：`OpenFilePanel("打开工程 (.mpmask)", dir, "mpmask")` + `LoadProjectFile(path)`）。`LoadProjectFile` 在 `ReadManifestFromBytes`（MPK1 manifest）即失败并返回，**PSD 的 8BPS 内容从未进入 PSD 解析、底图/画布准备或图层烘焙**。因此与是否有底图/新建图层无关，任何 PSD 通过此按钮都会失败。
- **成功路径**：`添加 PSD…`/拖入 PSD/`添加图片…` 选 PSD → `ImportPsdFileCore → 确认窗 → ApplyPsdImport`；已有文档（无底图、选中贴图底图、底图+新建图层）都走同一个 `ApplyPsdAppendToCurrent`（全部图层追加、不依赖底图）；无有效文档走 `ApplyPsdAsNewDocument`（自动准备 PSD 画布+底图）。`V0131` 实测 `12345.psd` 在三种状态下直接导入均成功，无“打开工程失败”。
- **结构差异**：
  * `12345.psd`：4096×4096、RGB 8-bit、4 通道、RLE；4 个全画布普通像素层，无组/文字/调整层；3 层隐藏（flags 0x0A）、1 层可见（0x08，`图层 1 拷贝 3`）→ 自动底图=该可见层，其余 3 层 Roots；追加时 4 层全部。
  * `60.psd`（1024，10 层，文字 `星澜` 强制栅格化 1 项+隐藏层+非全画布 bounds）、`fs1.psd`（1024，组/文字/色相饱和度调整层）、`123/23456/4.psd`（4096，混合结构/渐变填充栅格化）：直接 PSD 导入在 newDoc(auto)/无底图空白/底图+新建图层全部成功（V0131P2）。
  * **真实结构缺口**：扁平化 PSD（0 条图层记录，仅 `MergedCompositeRgba`）或仅空组/调整层无像素叶：旧实现新文档自动底图→透明底、图像丢失；已有文档追加→0 层却报成功。本轮用合并合成图兜底；空且无合并图 → 明确失败。

### 0.2 探针结果（V0131V，17 项 PASS）

| 检查 | 实测结果 |
|---|---|
| 12345 via `打开…`·无文档 | 4096×4096 新文档；自动底图 `图层 1 拷贝 3`；Roots 3（`图层 1 拷贝 2/图层 1 拷贝/图层 1`）；窗口关闭、无错误、feedback 空；无“打开工程失败” |
| 12345 via `打开…`·已有无底图空白(1024) | 追加 4 层（Roots 5）；画布 1024、baseSource=None 不变；无错误 |
| 12345 via `打开…`·选中 `1_tuned_195219` 底图(2048) | 追加 4 层（Roots 5）；baseSource=TargetTexture、baseIsLayer=true；4 个 PSD 层内容签名与无底图追加**逐项一致** |
| 12345 via `打开…`·底图+新建图层 | 追加 4 层（Roots 6）；新建图层保留；PSD 4 层内容签名同上一致；无错误 |
| 12345 直接 PSD 入口（无底图空白） | 追加 4 层（Roots 5）；与 `打开…` 一致 |
| 60.psd via `打开…`·新文档 | 1024×1024、9 层、自动底图 `图层 1 拷贝 2`；文字层 `星澜` 保留（强制栅格化 1） |
| 扁平化 `flat.psd` via `打开…`·新文档 | 64×48；`_basePixels` 中心 `200,100,50`、角 `10,20,30`；状态 `底图=PSD 合并合成图`；1 个空白层 |
| 扁平化 via `打开…`·已有空白 | 追加 `PSD 合成` 顶层（Roots 2）；像素 `200,100,50`；隐藏→全透明、显示→导出逐字节恢复 |
| 扁平化 via `打开…`·底图+新建图层 | 追加 `PSD 合成` 顶层（Roots 3）；像素正确 |
| CMYK PSD via `打开…` | 不打开确认窗；`PSD 解析失败：Unsupported PSD color mode 4 (CMYK); only RGB and Grayscale 8-bit PSD files are supported.`；无“打开工程失败”；层数不变 |
| 假 `.psd`（非 8BPS）via `打开…` | `不是有效的 PSD 文件（缺少 8BPS 头）。`；层数不变 |
| 无效 `.mpmask` via `打开…` | `打开工程失败：<path>（打开失败：不是有效的 .mpmask 工程文件。）`（具体原因保留）；层数不变 |
| 回归·图片拖入 | 底图文档追加 60.psd 后再拖 PNG → Roots 11→12，顶层 `full_rgba` 独立层 |
| 回归·显隐/合成 | 顶层隐藏后合成变化；显示后与原始导出逐字节一致 |
| 回归·工程保存/读取 | 12 层（底图+60.psd 9 层+图片+…）保存→新建→读取：层数/逐层签名/可见性/导出合成逐字节一致 |
| 自检/编译 | 生产自检 23+6 PASS（PSD 往返/GPU/CPU）；控制台 0 error |

### 0.3 取证与回归

- `V0131`：直接 PSD 导入读取 12345.psd 在 newDoc(auto)/空白现有/选中底图/底图+新建图层全部成功（含三种底图策略）；`V0131P2`：fs1/123/23456/4 在 newDoc/空白/底图+新建图层全部成功（层数/底图/强制栅格化/警告输出正确）。
- 真实 UI：`打开…` 的 OS 文件框点击未自动化；用同一分流方法 `OpenOrImportSelectedFile` + PSD 确认窗 `DoImport`（“继续导入”按钮同一方法）验证；`打开…` 按钮/菜单/帮助文案已更新。
- 数据：清理测试复制的 `fs1/123/23456/4/flat.psd`（PSD 目录）与 `full_rgba.png`（Images）；用户资产保留：`12345.psd`、`60.psd`、`表情参考.psd`（21:25 用户导入）、`11.png`、`300.jpg`、用户 jpg；`MaskPainterProjects` 原 autosave 内容未改，保留用户 `autosave_f124...未命名`；prefs 原 2 项；探针/打包脚本/临时文件清理；场景未保存；窗口关闭。
- 如实说明：`V0131V` 第一轮曾因测试脚本调用 `NewBlankDocument` 后切贴图触发“切换贴图”保存确认框而卡住（已点“不保存”继续）；该弹窗是正常的未保存确认，非 PSD 导入问题。

### 0.4 仍不支持/限制

- 仅 8-bit RGB/灰度 PSD；CMYK/Lab/索引色/16/32-bit/PSB v2 明确 `PSD 解析失败`。
- 空 PSD 或既无像素层也无合并合成图 → 明确失败；仅空组/调整层且无合并图 → 失败；有合并图 → 兜底。
- 超大（>8192 或内存不足）明确错误；调整/文字/形状/智能对象按缓存像素烘焙，组效果近似（旧限制）。
- `打开…` 接受 `.mpmask/.psd/.psb`；普通图片仍走拖入/`添加图片…`/`设为底图…`。
- OS 级文件框输入/真实 PSD 确认窗截图未自动化/未新增。

---

## 0C. v0.12.10 拖入独立图层 / 多格式导入验证（相对 v0.12.9）

> 要求：① 选中工程图片后外部拖入图片应新增独立图层（不合并/覆盖当前层）；无选中图片时保持原行为；② WEBP/PNG/TIFF 等常见格式可拖入；不支持的格式明确提示；修复根因并补充可复现验证。`V0130`（20 项，已清理）；证据 `<internal-evidence>/v0130_*`（测试图 `v0130_test/img` 保留内部）。

### 0.1 根因与改动（摘要）

- 问题一：`ImportDecodedImage` 对已有文档的选中像素层走 `BeginTransformImportIntoLayer`（v0.12.1 菜单行为）；拖入 `ProcessDroppedFiles` 复用同路径 → 合并/覆盖。修复：拖入传 `forceNewLayer=true`，已有工程一律 `AddImageLayer(..., rootTop:true)` 新增顶层独立图层；空工程仍 `CreateDocumentFromImageBase`；菜单“添加图片…”保留原合并行为。
- 问题二：`IsSupportedImageExtension`/`TryDecode` 仅 PNG/JPG/TGA/BMP；拖拽白名单静默拒绝；PNG/JPG 只靠 Unity `LoadImage`；`CopyImportedFile` 对白名单外原字节改 `.png` 会坏文件。修复：Windows WIC 解码（`CoCreateInstance` + `SHCreateMemStream` + `CreateDecoderFromStream/GetFrame/CopyPixels`；COM 接口按 Windows SDK `wincodec.idl` 最小自写）、扩展白名单+魔数识别、PNG/JPG WIC 优先 Unity 回退、BMP WIC 优先纯 C# 回退、TGA 纯 C#；WIC-only 格式转存 PNG 资源；拖入任何文件后逐个校验并输出明确“未导入/不支持/解码失败”提示。

### 0.2 自动化探针（V0130，20 项 PASS）

| 检查 | 实测结果 |
|---|---|
| PNG 8-bit RGBA | 160×120；`(40,40)=40,160,230,255`、`(10,100)=210,90,55,255`、`(120,75)=80,210,90,180`（方向/alpha 正确） |
| PNG 16-bit 灰度 | 64×48；30000/65535 → `117,117,117,255` |
| PNG 调色板 | 160×120；蓝色区 `b>180`、alpha 255 |
| WEBP 有损 / 无损 | 有损 `(40,40)=40,161,230,255`、`(120,75)=81,209,91,180`（±14）；无损 `40,160,230,255`（±2） |
| TIFF raw / LZW / Deflate | 三种均 160×120，关键像素精确；alpha 180 保留 |
| GIF / ICO | GIF 首帧 `40,160,230,255`；ICO 解码 64×48（WIC 选择首帧） |
| 损坏 WEBP | 失败并返回 `WEBP 解码失败：系统缺少该格式的 WIC 解码器或文件损坏（HRESULT 0xC00D36BE）…` |
| 未知 `.xyz` | `不支持的图片格式（.xyz）；支持 PNG / JPG / TGA / BMP / WEBP / TIFF / …` |
| 白名单 | WEBP/PNG/TIF/TIFF/GIF/ICO/HEIC/AVIF/JXL 均 true |
| 选中工程图后拖入 PNG | 层 1→2；顶层 `full_rgba` 160×120 像素正确；原层 `1_tuned_195219` 签名/像素哈希不变 |
| 独立控制 | 隐藏顶层合成=拖入前逐字节一致；顶层 opacity=128 合成变化 |
| 拖入 WEBP+PNG+TIFF | 层 2→5；每层命名/尺寸/像素正确；旧层 ID 全部在且签名不变 |
| 资源转存 | `full_lossy.png`、`full_lzw.png`（PNG 魔数 `89-50-4E-47`）、`full_rgba.png` 均落盘 |
| 拖入不支持 `.svg` | 层数不变；`未导入 1 个文件：unsupported.svg（.svg）；格式不支持。支持 …` |
| 拖入损坏 `.webp` | 层数不变；`添加图片失败：bad.webp：WEBP 解码失败：…` |
| 空工程拖入 | `ClearMask` 后层 0→1，`isBaseLayer=true`，160×120，像素正确（新工程原行为） |
| 菜单 `ImportImageFromFile(..., forceNewLayer=false)` | 层数保持 1，像素变为导入图片（v0.12.1 合并语义回归） |
| 多图层保存/读取 | 4 层：保存→新文档→读取，层数/逐层签名/导出合成逐字节一致 |

### 0.3 真实界面与回归

- **真实窗口实拍**：选中工程贴图 `1_tuned_195219`（`SetTargetTexture`，等效扫描列表点选）+ 依次拖入 `full_lossy.webp`、`full_lzw.tiff`、`full_rgba.png` → 图层面板 4 层（`full_rgba`、`full_lzw`、`full_lossy`、`1_tuned_195219`），顶层 160×120 居中显示，状态 `已放置图片图层：「full_rgba」→ 160×120（位置 944,964…）`；截图 `v0130_ui_layers.png`。
- **回归**：生产自检 23+6 PASS（含混合、GPU/CPU、PSD 往返、选择/绘制/图层/撤销）；扫描选中贴图→默认底图层（`SetTargetTexture` 后 2048×2048 base 层）正常；菜单“添加图片…”合并语义保留；图层合成/隐藏/不透明度、工程保存读取均通过；调色器/保存面板/混合模式/撤销重做等未改。
- **未自动化**：真实 Windows 资源管理器→Unity 窗口的 OS 级拖拽手势（走同一 `ProcessDroppedFiles` 入口 + UI 实拍 + 拖拽事件处理逻辑审查）；真实鼠标通过 `DragAndDrop` 的 `HandleFileDragAndDrop` 未注入合成事件（修改了接受/提示逻辑，直接验证松开后的 `ProcessDroppedFiles` 与反馈）。APNG/HEIC/AVIF/JXL 未提供实际样本（仅白名单/错误路径与 WIC 代码覆盖；本机 WIC WebP/TIFF/PNG/GIF/ICO 实测通过）。

### 0.4 仍不支持 / 限制

- 不支持：SVG、EXR/HDR、相机 RAW（除非系统 WIC RAW 解码器且扩展名列入）、非 Windows 平台 WIC-only 格式、色彩表 TGA；拖入给出明确提示。
- GIF/APNG/TIFF 多帧取首帧；HEIC/AVIF/JXL/WEBP 依赖 Windows WIC 解码器（缺失时明确报错）；16-bit→8-bit；不自动应用 EXIF Orientation；大图 >160M 像素拒绝。
- 拖入已有工程=新增顶层独立图层（默认自由变换）；菜单“添加图片…”仍为选中层底图；空工程拖入才是新工程。
- WIC 仅 Windows 系统 API（ole32/shlwapi/系统编解码器）；未引入第三方代码/二进制；合规见 LICENSE_AUDIT §20。
- 用户数据：`MaskPainterProjects` 6 文件恢复哈希一致；Images 仅保留用户 jpg；prefs 原 2 项；探针/打包脚本/测试资源已清；场景未保存；窗口关闭。

---

## 0D. v0.12.9 画布棋盘格 / 混合模式 / 撤销+重做验证（相对 v0.12.8）

> 要求：① PS 风格白/浅灰棋盘格透明背景，拉低不透明度可见；仅观察、不影响导出/保存/选区；缩放平移不错位。② 图层混合模式下拉（至少正常/正片叠底/滤色/叠加/变暗/变亮），真实参与合成、CPU/GPU 一致、撤销/重做、工程保存读取、图层复制、旧工程默认正常；算法来源与合规。探针 `V0129`（13 项，已清理）；证据 `<internal-evidence>/v0129_*`。

### 0.1 自动化探针（V0129，13 项 PASS）

| 检查 | 实测结果 |
|---|---|
| 棋盘格纹理 + 仅显示 | `#FFFFFF/#CCCCCC` 采样正确；半透明红层（alpha 128）导出中心 `255,0,0,128`；开启棋盘格/重绘/切 mode3 后导出**逐字节不变**；预览中心 alpha 128、mode3 alpha 128（不再烘焙暗色棋盘） |
| 混合菜单 | 26 项；前 6 名为 正常/正片叠底/滤色/叠加/变暗/变亮 |
| 必需 6 模式数值 | 底 (200,100,50) + 顶 (80,180,220)：正常 80,180,220；正片叠底 63,71,43；滤色 217,209,227；叠加 179,141,86；变暗 80,100,50；变亮 200,180,220（均=CPU 参考 ±2） |
| 全 26 模式 CPU/GPU 一致 | 逐项比较 CPU 参考与 `BuildExportPixels`（GPU 优先、非分离回退 CPU）：**26 模式 0 失配** |
| UI helper + 撤销/重做 | `SetLayerBlendModeFromMenu` 设正片叠底→合成正确；Undo → 正常且合成回 80,180,220；Redo → 正片叠底；redo 栈计数正确 |
| 不透明度/填充合成 + 撤销/重做 | 128/128 → 中心 170,120,93 (=CPU 期望)；Undo→255/255 且合成回顶色；Redo→128/128 且合成恢复 |
| 新操作清空重做 | 有 redo 时执行新结构操作 → redo=0 |
| 重做快捷键 | 合成 KeyDown：Ctrl+Shift+Z → 重做成功；Ctrl+Y → 重做成功 |
| 复制图层 | Screen/180/90 复制后副本保留三属性；Undo 减一层、Redo 恢复层数 2→2→3 |
| 工程保存/读取 + 旧默认 | 保存后读回 Screen/180/90，合成中心 204,127,94 一致；`NormalizeKey(null/empty)=norm`、`ProjectLayerRec.blend` 默认 `norm`、菜单索引 0=正常 |
| 拖动排序撤销/重做 | 拖底→顶后首行=拖拽层；Undo 首行≠；Redo 首行=拖拽层 |
| 像素撤销/重做 | 红层替换为蓝后 Undo→红、Redo→蓝（整层逆向快照） |
| 新文档清空栈 | undo=0/redo=0 |

### 0.2 真实界面与按键

- **棋盘格实拍**：半透明红圆（alpha 150）在 384² 透明文档上，画布显示白/浅灰棋盘格（`v0129_checker.png`）；220% 缩放 + 平移（pan 80,-60）后棋盘格仍裁剪在文档内、随文档移动、无错位（`v0129_checker_zoom.png`）；“仅彩色图层”模式同样显示棋盘格（`v0129_checker_mode3.png`）。
- **混合模式实拍**：正常/正片叠底对比（`v0129_blend_normal.png`、`v0129_blend_multiply.png`：橙色底+叠加方块；正片叠底方块=深绿，下拉显示“正片叠底”，状态/撤销计数同步）。
- **真实键盘撤销/重做**（`send_keys.ps1`）：正片叠底状态 → `Alt+Z` → 日志 `blend=正常, undo=1, redo=1`；`Ctrl+Shift+Z` → `blend=正片叠底, undo=2, redo=0`；再 `Alt+Z` + `Ctrl+Y` → `blend=正片叠底, undo=2, redo=0`。顶部工具栏 `重做` 按钮由禁用变可用（实拍可见）。
- **未自动化**：真实鼠标点选 `EditorGUI.Popup` 菜单项（本机尝试点击时坐标命中其他控件；最终用与 UI 回调相同的 `SetLayerBlendModeFromMenu` 验证，真实键盘撤销/重做成功）；棋盘格缩放/平移以 `_zoom/_pan` 同一渲染路径状态实拍（真实滚轮/中键后续可选）。
- 其余：v0.12.8 的调色器/保存栏/图层滑块实拍与真实拖动证据仍有效（本轮未改这些控件）。

### 0.3 限制

- 棋盘格只在文档范围、屏幕固定 8px 格；pasteboard 暗色；mode3 改由棋盘格显示透明。
- 混合模式仅单选像素图层可调（分组/多选禁用；分组混合未参与合成）；GPU 支持前 20 分离模式，6 种非分离回退 CPU。
- 重做对像素/分块捕获整层快照（受预算淘汰）；选区改选仍不进撤销栈；新操作清空重做。
- 算法来源与合规：见 README §0.4 / LICENSE_AUDIT §19；仅使用公开标准公式，自写实现，无新增依赖；合规风险低。
- 用户数据：`MaskPainterProjects` 6 文件哈希一致；Images 用户图片保留；`EditorPrefs` 原 2 项；探针/打包脚本/临时文件已清；场景未保存；窗口关闭。

---

## 0E. v0.12.8 拾色器 / 图层滑块 / 按钮尺寸验证（相对 v0.12.7）

> 要求：① 拾色器参照图片一 PS 布局重做（色域、色相、HSL/RGB、色号、色板、添加色号）；② 图层“+ 分组/复制”等按钮尺寸协调不裁切，新增不透明度/填充滑块并接入实际属性、拖动即时反映画布；③ 保存面板“打开…/新建”不裁切。探针 `V0128`（11 项，已清理）；证据 `<internal-evidence>/v0128_*`（不随公开包分发）。

### 0.1 自动化探针（V0128，11 项 PASS）

| 检查 | 实测结果 |
|---|---|
| 图层合成（不透明度/填充） | 64×64 纯红层：opacity 255/fill 255→alpha 255；opacity 128→128；fill 128→128；两者 128→64；fill 0→0（GPU/CPU 合成路径；RGBA 中心采样） |
| 结构撤销 | `PushLayerStructureUndo` → opacity 64/fill 32 → `UndoLast` → opacity 255/fill 255 |
| 工程保存/读取 | opacity 180/fill 90 写入 `.mpmask`，新文档后读回仍 180/90 |
| 色域/色相取色（HSV） | `ApplyHsvValues`：红/绿/蓝精确 #FF0000/#00FF00/#0000FF；0,0,0.5 → 灰 128,128,128；owner fg 同步 |
| HSL/RGB/Hex 输入与回显 | HSL 210/80/50→RGB 25/128/230 且回显；RGB 255,128,0→#FF8000、HSL 30/100/50；#336699；非法 `xyz` 拒绝且不改色 |
| 色号 | 添加 #FF8000→prefs 记录、重复阻止；确定关闭后重开仍在并可选中；移除→清空 prefs |
| 取消恢复 | 修改后取消 → fg 恢复 #FF8000 |
| 按钮文字宽度 | `miniButton.CalcSize`：`+ 图层` 50.8/58、`+ 分组` 50.8/58、`删除` 38/44、`解组` 38/44、`复制` 38/44、`打开…` 48.4/58、`新建` 38/48（+4 余量仍小于按钮宽） |
| 取色实际绘制 | 画笔用取色 #FF8000 命中 208 像素 |
| 图层拖动排序（回归） | 3 行合成 `HandleLayerListMouse` 拖底→顶：首行=拖拽层；`UndoLast` 恢复末尾；undo 栈回原数 |

### 0.2 真实界面验证

- **不透明度滑块**：真实鼠标拖动顶部工具栏下方图层滑块（物理窗口相对 x 2095→2025, y 538）：opacity 255→**71**（图层条显示 28%，画布实拍明显变暗）；前一轮 204→126（49%）、填充 153→72（28%）均生效；`UiLog` 读回属性值。截图 `v0128_ui_main2.png`（80%/60% 初值）、`v0128_ui_final_before.png`、`v0128_ui_final_after.png`（28%）。
- **色域/色块/添加色号**：真实点击调色器色域 (325,225)/(300,250) → 取色变化；点击默认红色块 → #E53935；点击“添加色号” → 自定义色号 +1、状态“已添加色号 #95413F（已保存到本机）”、我的色号区显示新色并选中；实拍 `v0128_picker2.png`、`v0128_picker3.png`。
- **按钮**：`v0128_ui_main2.png` 实拍图层面板 5 个按钮文字完整（+ 图层 / + 分组 / 删除 / 解组 / 复制）；保存面板“打开… / 新建”完整；`v0128_picker3.png` 中确定/取消/输入/添加色号/移除色号完整。
- **未自动化**：真实键盘在 HSL/RGB/Hex 输入框逐字输入、真实点击确定/取消按钮（数值路径由 `V0128` 同方法验证；色域/色块/添加色号与滑块为真实鼠标）；真实 OS 拖拽图层排序（同一 `HandleLayerListMouse` 合成事件验证，v0.12.7 已记录）。
- 调色器为固定 780×630 逻辑像素（截图 993×835 物理 @125%）。

### 0.3 限制与说明

- 无图层样式时 `填充` 与 `不透明度` 都按 alpha 比例生效（相乘），视觉等价；滑块仅单选像素图层可用（分组/多选禁用）；分组不透明度仍未参与合成。
- PSD 无独立 fill：导出折算进不透明度（外观保持，重新导入 fill=255）；`.mpmask` 保留 fill/opacity（旧工程 `layerFillVersion` 缺省→fill 255）。
- 结构快照现保存 opacity/fill/blend；旧撤销栈不跨版本保留（工程重开/重新编译后新栈）。
- `V0128` 未重跑 v0.12.7 及更早全部探针；生产自检 23+6（含 GPU/CPU 合成/变换、PSD 往返）与 V0128 覆盖回归；`MaskSelection` 等未改。
- 用户数据：`MaskPainterProjects` 6 文件已恢复并哈希一致；`Assets/MaskPainter/Images` 用户图片保留；`EditorPrefs` 恢复原 2 项（测试用 `MaskPainter.v012.ColorSwatches` 清除）；探针/打包脚本已删；场景未保存；窗口关闭。

---

## 0F. v0.12.7 界面优化与质量加固验证（相对 v0.12.6）

> 要求：① 设置移到顶部工具栏（图片一箭头位置）；② 删除图层 `↑/↓`（拖动排序保留）；③ 前景/背景 PS 式调色器（点击打开；HSL/RGB 输入；添加色号；正确显示并用于绘制）；自动优化 + 基准回归。探针 `V0127ColorLayers`（16 项）与 `V0127Selection`（8 项）已清理；证据在 `<internal-evidence>/v0127_*`（不随公开包分发）。

### 0.1 自动化探针（24 项 PASS）

**V0127ColorLayers（16 项 PASS）**

| 检查 | 实测结果 |
|---|---|
| 调色器打开（前景） | `Open(w,0)` → target=0，original==当前 `_fgColor`；窗口可开/关 |
| HSL 输入/回显/应用 | (0,100,50)→#FF0000；(120,100,50)→#00FF00；(240,100,50)→#0000FF；(210,80,50)→RGB 25,128,230，回显 H/S/L=210/80/50；owner `_fgColor` 同步 |
| RGB 输入/回显/应用 | (255,128,0)→#FF8000，HSL 回显 30/100/50，owner fg 同步 |
| 色号输入 | #336699→(51,102,153)；`xyz` 拒绝且颜色不变；#abc→(170,187,204) |
| 添加色号/持久化/去重 | #FF8000 加入“我的色号”（count+1，prefs `#FF8000`）；重复添加被阻止 |
| 确定关闭 & 重开持久化 | 确定关闭 picker、fg 保持 #FF8000；重开自定义色号仍在且可选回 #FF8000 |
| 背景目标 | 背景调色器只改 `_bgColor`（#3366CC），fg 保持 #FF8000 |
| 取消恢复 | 实时改成 (1,2,3) 后取消 → fg 恢复 #FF8000 |
| 移除色号 | 选中并移除 → 我的色号 0，prefs 键删除 |
| 取色实际绘制 | 画笔前景命中 #FF8000 208 像素；Shift/背景命中 #3366CC 208 像素（256² 新文档） |
| 箭头按钮移除 | `MoveSelected` 反射不存在；LayerList 源码无 `↑/↓`/`MoveSelected(`；`HandleLayerListMouse`/`ApplyLayerDrop` 仍在 |
| 设置入口移动（源码） | UX 保存栏无 `OpenSettingsDialog()`/`设置` 按钮；主窗口工具栏含 `OpenSettingsDialog()` 与“顶部工具栏”注释 |
| 设置窗可用 | `OpenSettingsDialog` → `MaskPainterSettingsWindow` 打开，标题含“设置”；`ConfirmOverwrite` 读写可逆（已恢复原值） |
| 图层拖动排序 + 撤销 | 合成 `HandleLayerListMouse`（MouseDown→MouseDrag×2→MouseUp，底行→顶行上方）：`[图层3,图层2,图层1]`→`[图层1,图层3,图层2]`，`UndoLast` 恢复；undo 栈回原数 |
| 图层复制/删除/撤销 | 3→4→3→4→3 |
| 工程保存/读取 | 128×128、3 层 `.mpmask` 写出并读回层数一致 |

**V0127Selection（8 项 PASS）**

| 检查 | 实测结果 |
|---|---|
| UV 大岛 | `#19` 5,194 三角形→880,548 像素、0 孔洞、点击==填实光栅化 |
| 拓补 +2/+4 | +2=908,920（==`ExpandSelection(raw,2)`）、+4=933,594 |
| 覆盖层逐像素 | +2（8,486 边）/+4（8,233）/归零（6,045）：painted==expected、stale=0、missing=0 |
| 归零 | ==未拓补大岛（880,548） |
| 相邻岛/旧孔点击 | 小岛 #2=14,807 像素、与大岛相交=0；旧孔中心点击=大岛 |
| 拓补+2 填充/撤销 | 只改选区内 917,940 像素、选区外 0；`UndoLast` 恢复，选区保持 |
| 颜色快速选择回退 | raw 3,905,637 → +2 3,937,592 → 归零==raw；状态“快速选择” |

### 0.2 真实界面验证（如实）

- **设置入口真点**：`click_window` 点击顶部工具栏 `设置`（物理窗口相对 1850,63）→ 枚举到窗口 `蒙版绘制 · 设置` 并实拍 `v0127_ui_settings.png`；关闭后 `UiLog` 显示主窗口数据（7 槽/3 层/底图层）保持；功能探针亦读写设置成功。
- **调色器 UI**：直接经同一 `MaskPainterColorPickerWindow.Open` 路径打开并实拍 `v0127_ui_picker.png`（HSL 210/80/50 → #1980E6/RGB 25,128,230）；此前真实 OS 点击色块亦曾观察到调色器窗口打开并截图（`v0127_picker_real.png`，当时 fg #654F4F）。本机远程会话中 Unity 浮动窗口多次被自动重建，真实 OS 点击→色块开窗未能在最终一轮稳定复现自动化，故“色块点击处理器”的最终证据以源码 `OpenColorPickerForSwatch`+`HandleColorMouse` 与 UI 实拍 + 同一 `Open` 路径的探针为准。
- **图层无箭头**：`v0127_ui_prep.png` / `v0127_before_drag.png` 实拍显示图层面板工具栏只有 `+图层/+分组/删除/解组/复制`；**真实 OS 拖拽排序**在本机远程会话中未能稳定完成（点击/拖拽后窗口偶发隐藏重建；已确认非代码抛错，Unity 日志无异常）；排序行为由 `HandleLayerListMouse`（真实鼠标同一处理函数）的 MouseDown/Drag/Up 合成事件验证（含撤销）。
- **其余**：测试期间 Unity 多次强制重编译导致窗口重建，随后恢复；最终代码编译 0 error、控制台 0 error。

### 0.3 未验证 / 已知限制

- 色块点击→调色器显示：直接真实点击在本机未能最终稳定复现（原因同上）；已用同一打开函数实拍 UI + 真实点击曾成功记录。
- 真实 OS 拖拽图层排序未自动化；拖动代码未改（仅删按钮/删死方法），同一事件路径已测。
- 调色器输入框的**真实键盘输入**未自动化；数值经调色器同一应用方法（`ApplyHslValues/ApplyRgbValues/ApplyHexValue`，OnGUI 输入框调用它们）验证；UI 实拍显示回显正确。
- 真实 OS 点击“添加色号”未自动化；`AddCurrentColorToSwatches` 同一按钮/方法已验证并持久化。
- 旧 v0.12.6/0.12.5/... 探针源码已清理未重跑；生产自检 23+6 与 V0127 两探针覆盖回归；`MaskSelection`/配置/PSD 11 文件未改。
- 用户数据恢复：`MaskPainterProjects`（6 文件）哈希一致；`Assets/MaskPainter/Images` 用户图片保留；`EditorPrefs` 原 2 项；测试用 `MaskPainter.v012.ColorSwatches` 已删除。

---

## 0G. v0.12.6 修复验证：UV 选区内部漏空 + 覆盖层旧线（相对 v0.12.5）

> 问题：① 调整/重算边缘拓补后旧选区线残留/重影；② 快速选择大 UV 岛（发撮）内部一小片漏空（含内圈蚂蚁线）。根因：大岛网格 UV 内部有 6 个封闭小空隙（5 个 4–6px + 1 个 103px；中心不在任何岛，离最近边 2.2px）；覆盖层原只在重算边时清空、蚂蚁线 tick 只重画旧边索引。修复：`FillEnclosedHoles` 填内部孔洞；`SelectUvIslandAt` 填实掩码 fallback；`RebuildSelectionOverlay` 每次清空 + 引用/尺寸变化强制重算边。探针 `V0126Probe`（已清理）；证据在 `<internal-evidence>/v0126_*`（**不随公开包分发**）。

### 0.1 自动化探针（`V0126Probe`，15 项 PASS）

| 检查 | 实测结果 |
|---|---|
| 大岛无孔 + 点击==填实光栅化 | 点击 Hair_Back `#19`（5,194 三角形）→ 非零 884,917 / 覆盖度 880,548；`unvisitedHolePx=0`（6 个封闭孔洞全部填实）；选区逐字节==`RasterizeUvTriangles`；点击 177ms |
| 旧孔洞中心点击 | 点击 UV (0.3306,0.5103) → 选中大岛，880,548 像素；无死区；状态含吸附 2.2px |
| 空白不误选 | 点击 (0.99,0.99) → `hasSelection=false`，状态“不在任何 UV 区域内” |
| 覆盖层逐像素一致（5 状态） | 小岛（193 像素边）→ 大岛（6,045）→ 拓补+2（8,486）→ +4（8,233）→ 归零（6,045）：`painted==expected`、`stale=0`、`missing=0`、`edgeList==expected` |
| 归零==未拓补大岛 | 6,045 边 / 884,917 非零，逐字节==raw |
| 快速连调 1..8 档 + ants tick(false) | 归零后再 1..8→0→直接 `RebuildSelectionOverlay(false)`：6,045/6,045，stale=0/missing=0 |
| 相邻小岛仍可区分 | 点击小岛 `#2`（14,807 非零）与大岛选区相交=0、不相等 |
| 拓补+2 填充 + 撤销 | 选区 908,920；`FillSelection` 只改选区内（changedIn=917,940，changedOutside=0）；选区保持；`UndoLast` 像素逐字节恢复、撤销栈回到原步数 |
| 合成环形岛深孔 fallback（>3px） | 外环 0.20–0.40、孔 0.28–0.32（约 82px 宽）；点孔心 → 选中填实环 167,529 像素，状态“内部空隙已填实” |
| 孔内独立小岛可点选 | 合成 `#101`（0.29–0.31）→ 直接命中只选小岛 1,681 像素，状态含 `#101` |
| 与大岛重叠小岛可点选 | 合成 `#102`（0.23–0.25）叠在环条带上 → 命中 2 岛取较小 `#102` 1,681 像素，状态“重叠 2 个取面积最小” |

### 0.2 真实鼠标 / 界面验证

- 真实鼠标点击大岛（UV 0.60,0.50）→ `UV 岛 #19，5194 三角形：880548 像素`；画布仅一条外轮廓蚂蚁线（**无中心内圈/旧线**）；`v0126_ui_big.png`。
- 拓补 2 → `908920 像素`（+28,372），仅一条外扩轮廓；顶部/左侧统计同步；`v0126_ui_big_expand2.png`。
- 说明：真实鼠标拖动滑杆仍同 v0.12.5（调用同一 `SetQuickExpandPx` 处理函数；本探针用该函数验证覆盖层逐像素/计数/填充+Undo）；未重测 v0.12.5 靶标光标/左栏/实时预览/拖入（源码未改）。

### 0.3 未重跑 / 未自动化

- v0.12.5 及更早探针源码已清理未重跑；生产自检 23+6 与 `V0126Probe` 覆盖回归；PSD codec 11 文件未改。v0.12.5 的 UI/靶标/实时预览/拖入能力未改（本轮只改 5 个文件，见 §6）。
- 未自动化：真实鼠标拖动 `边缘拓补` 滑杆（同处理函数已测）；真实 OS 拖入（本轮未改拖入路径）；插件无 redo（旧版一致）。

### 0.4 生产自检与用户数据

- 自检 23 项 PASS + v0.12 自检 6/6 PASS；`compile_check` 0 error；Unity 刷新 0 error；控制台 0 error。
- 用户 `MaskPainterProjects/`（e1d63 724,798 B、9079 828,101 B、b1faca 724,798 B + .bak）与 `Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 从测试前备份恢复，逐文件哈希一致。

---

## 0H. v0.12.5 界面/快速选择优化验证（相对 v0.12.4）

> 5 项要求：① UV 快速选择改靶标光标；② 图片/PSD 说明缩短；③ 移除“载入已有蒙版/图片”入口（保留拖入与底层 `LoadMaskCopy`）；④ 实时预览精简（选方案一：面板压缩，不迁设置窗）；⑤ 新增“边缘拓补”（外扩选区，默认 0，实时更新蚂蚁线/像素统计，填充/绘制/蒙版使用拓补后选区，可归零）。
>
> 开发期探针 `V0125Probe`（含 `UiPrep/UiLog/UiScrollOptions/UiExpand2/UiHover/UiFill`；已按交付流程清理）；证据在 `<internal-evidence>/v0125_*`（含用户工程贴图/窗口内容，**不随公开包分发**）。

### 0.1 自动化探针（`V0125Probe`，8 项 PASS）

| 检查 | 实测结果 |
|---|---|
| `ExpandSelection`（纯算法） | r0==raw（逐字节）；r1 > r0（14,796→15,357 非零）；r2 > r1（→15,915）；原选区像素覆盖度全部保留（preserve=True） |
| UV 选区 + 实时拓补 0→1→3→0 | 选区逐字节 == `ExpandSelection(raw)`；像素数 14,621→15,129→16,006→14,621；`_selectionCount` 同步；蚂蚁线覆盖层 `_selectionOverlay` hash 变化（overlayChanged=True）；状态栏含“边缘拓补 +Npx”；`_selection` 引用 == `_quickExpandApplied` |
| 拓补后填充 + 撤销 | +2px：选区 15,579 覆盖度（15,915 非零）；`FillSelection` 仅改选区内像素（changedIn=15,915，其中 1,119 为原选区外新像素），拓补选区外 0 改变；选区保持 15,579；Undo 像素逐字节恢复、撤销栈回到原步数、底图层保持 |
| 加选/减选后调拓补 | 岛 A+B union=20,686；+2=22,513（整份 union 外扩）；Alt 减 A 后 +2=6,598（=Expand(rawB)）、+4=7,130、归零=5,890（rawB）；A 已被移除且 B 随滑杆统一外扩 |
| 颜色快速选择 + 拓补 | 颜色拖动选区 1,064,927 → +2 1,114,502 → 归零 1,064,927（逐字节 == rawColor） |
| 拓补上下文失效 | 取消选区后调拓补：不复活选区；魔棒选区（1,089,110 px）后调拓补：选区逐字节不变；UV 再选 +3 = Expand(raw) |
| 实时预览开关/模式持久化 | `SetRealtimePreviewMode(1)` → dirty=true；写入/加载 `.mpmask` 后 mode=1、enabled=true；`SetRealtimePreviewEnabled(false)` → dirty=true；写入/加载后 enabled=false、mode=1；随后恢复 enabled/mode |
| 移除载入 UI + 拖入图片 | `LoadMaskCopy` 方法存在、`_loadMaskSource` 字段已移除、主窗口源码无“载入已有蒙版/载入到当前图层”；`HandleFileDragAndDrop`/`ProcessDroppedFiles` 存在；32×24 临时 PNG 走 `ProcessDroppedFiles`：空文档→画布 32×24、默认底图层=图片（`_baseIsLayer=true`、`isBaseLayer=true`、32×24）；复制到 `Assets/MaskPainter/Images` 的新文件已清理（用户图片保留） |

### 0.2 真实鼠标 / 界面验证

- **靶标光标**：`UiHover` 合成 MouseMove（`ProcessCanvasEvent`）→ 窗口实拍可见四角括号+中空十字准星+中心点+`UV` 标签（黑底描边/亮青内线），位于高发撮上；`v0125_ui_cursor.png`。左栏滚动到快速选择选项：`边缘拓补` 滑杆（0–32，值 0）+`归零`、自动/UV 区域/颜色、UV 可用提示、颜色/UV 操作说明；`v0125_ui_options_cursor.png`。
- **顶部布局**：`v0125_ui_top.png`：图片/PSD 说明已缩为两行；`载入已有蒙版/图片` 分区消失；实时预览压缩为 3 行（开关+刷新 / 预览内容 / 紧凑状态）。
- **真实点击 + 拓补**：真实鼠标点击高发撮 → `UV 岛 #43，964 三角形：97,125 像素`；`边缘拓补=2` → **100,766 像素**（+3,641），蚂蚁线同步外扩、顶部 `选区 100766 像素`、左侧 `当前选区：100766 像素`、“已外扩 +2px”提示；`v0125_ui_expand2.png`。真实 `Alt+Z` 填充撤销与 v0.12.4 相同路径（本轮探针覆盖 Fill/Undo）。
- **窗口缩放**：MoveWindow 到 1818×1000 → 左栏新增 `边缘拓补`/`归零`/模式栏完整显示、无重叠错位，画布/图层/颜色区正常；`v0125_ui_resized.png`（极端窄宽度未测；窗口有最小尺寸）。
- 说明：真实鼠标拖动滑杆未自动化（滑杆变更直接调用与 OnGUI 相同的 `SetQuickExpandPx`；真实点击/悬停/填充截图与探针覆盖）；真实 OS 资源管理器拖拽未自动化（`ProcessDroppedFiles` 即 `DragPerform` 的处理函数，已用 32×24 PNG 验证导入；与 v0.12.4 相同的 `DragUpdated/DragPerform` 入口未改）。

### 0.3 未重跑 / 未自动化

- v0.12.4/0.12.3/0.12.2/0.12.0 旧探针源码已清理未重跑；生产自检 23+6 与 `V0125Probe` 覆盖回归；PSD codec 11 文件未改。
- 真实鼠标拖动 `边缘拓补` 滑杆（探针调用同一处理函数并验证选区/蚂蚁线覆盖层/像素统计实时变化；截图为 `UiExpand2` 触发后的实拍）；真实外部 OS 拖入（入口未改，`ProcessDroppedFiles` 已测）；真实鼠标拖动色相/颜色区等旧 UI 未重测。
- 插件无重做（redo）功能（与旧版一致）；本轮未改撤销流程；Undo 回归通过。

### 0.4 生产自检与用户数据

- 自检 23 项 PASS + v0.12 自检 6/6 PASS；`compile_check` 0 error；Unity 刷新 0 error；控制台 0 error。
- 用户 `MaskPainterProjects/`（e1d63 724,798 B；9079 828,101 B；b1faca 724,798 B + 各自 .bak）与 `Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 从测试前备份恢复，逐文件哈希一致；测试拖入产生的复制文件已删除。

---

## 0I. v0.12.4 UV 区域快速选择验证（相对 v0.12.3）

> 用户需求：贴图带 UV 网格时，“快速选择”单击某一撮头发即按 UV 边缘选中该位置所在 UV 区域（发撮），直接生成可继续编辑的蒙版选区；要区分相邻发撮；现有绘制/图层/撤销正常。
>
> 实现：UV 岛 = 同子网格内共享网格顶点边的三角形连通分量（UV 缝合/重复顶点自动分开）；点击命中岛→2×2 超采样光栅化选区；多岛重叠取面积最小；空白 3px 吸附；Shift 加选 / Alt 硬减选；无 UV 自动回退颜色快速选择。开发期探针 `V0124Probe`（含 `UiPrep/UiLog/UiFill`、`IslandMap`；已按交付流程清理）；证据在 `<internal-evidence>/v0124_*`（**不随公开包分发**，含用户工程贴图/窗口内容）。

### 0.1 自动化探针（`V0124Probe`，16 项 PASS）

| 分组 | 覆盖与实测结果 |
|---|---|
| UV 岛构建 | `1_tuned_195219`（2048²）：7 个 mesh/submesh 引用、17,694 三角形、**50 个 UV 岛**；构建耗时 **47–50ms**；缓存命中后 `EnsureUvIslandSet` O(1) |
| 单岛点击（4 项） | 岛 #0（62 三角形）/ #7（128）/ #2（128）/ #3（96）：点击三角形质心 → 选区与 `MaskSelection.RasterizeUvTriangles(岛)` **逐字节相等**；覆盖度仅 0/64/128/191/255；状态栏 `UV 岛 #id，N 三角形`；点击 17–19ms |
| 最大岛 | 岛 #19（5,194 三角形，非零 884,794 像素）：选区==光栅化；点击 160ms（仅首次点击该岛；另需约 50ms 首次构建缓存） |
| 相邻发撮区分 | 岛 #2（14,796 非零 px）与 #3（5,890）：各自点击选中不同区域、**相交像素=0**、无重叠命中 |
| 空白/吸附 | 空白 `(0.99,0.99)` 点击：不改变已有选区并提示“不在任何 UV 区域内”；边缘外 0.71px 点击：吸附到最近岛 #0（3px 阈值）并生成该岛选区 |
| 加选/减选 | Shift 点击岛 #3：选区=`CombineUnion`（20,686 非零/20,400 覆盖度）；Alt 点击岛 #2：硬移除（`hardSubtract`，含 AA 边缘）→ 选区=仅岛 #3（5,890 非零/5,779 覆盖度），与被减岛相交=0 |
| 填充+撤销 | UV 选区 → `FillSelection(true)`：仅选区内像素变化（changedIn=14,796，changedOut=0）、选区保留、undo 0→1；`UndoLast`：像素逐字节恢复、默认底图层/active/选区保持 |
| 颜色模式/回退 | `_quickUvMode=2`（颜色）在 UV 贴图上仍走原快速选择拖动（strokeActive=True、count=3,905,637）；无 UV 图片文档（64×48）自动回退颜色（strokeActive=True、count=3,072；`EnsureUvIslandSet`=null、`HasUvMeshRefs`=false） |
| 512² 贴图 | `kipfel_hair_mask_outline`：60 个 UV 岛；点击岛 #7（150 三角形）→ 选区==光栅化（覆盖度 295 像素） |

### 0.2 真实鼠标 / 界面验证

- **UV 岛图**（`v0124_island_map.png`，内部）：50 个 UV 岛着色叠加 `1_tuned_195219`，可见 50 个独立发撮/部件区域（中央大岛为 Hair_Back 5,194 三角形连通区域，其余蓝/红/黄/绿等为独立发撮）。
- **真实单击小发撮**：窗口 125% 缩放换算点击 → `UV 岛 #7，128 三角形：7,059 像素`（顶部 `选区 7059 像素`、蚂蚁线贴合 UV 边缘）；截图 `v0124_ui_selected.png`。
- **真实单击高发撮**：点击另一处发撮 → `UV 岛 #43，964 三角形：97,125 像素`；蚂蚁线完整包住该发撮（UV 边缘）；截图 `v0124_ui_tuft.png`。
- **生成蒙版**：UV 选区 → `填充前景`（白色）→ 白色蒙版形状与选区一致（`选区 97125 像素`、`撤销 ×1/100`、`未保存更改`）；截图 `v0124_ui_filled.png`。
- **真实 `Alt+Z`**：`已撤销：填充选区`、像素恢复、选区仍为 97,125 像素；截图 `v0124_ui_undone.png`。
- 说明：真实点击第二次需先点标题栏聚焦插件窗口（窗口被菜单操作抢焦点）；属测试脚本前台问题，非插件行为。测试期间自动保存曾写用户 `autosave_e1d63`，交付前已从测试前备份整体恢复（见 §6）。

### 0.3 未自动化 / 未重跑（如实）

- v0.12.3/v0.12.2/v0.12.0 旧探针源码已按流程清理未重跑；生产自检 23+6 项与 `V0124Probe` 覆盖回归；PSD codec 11 文件未改。
- 未自动化：真实鼠标 Shift 加选/Alt 减选（由事件探针覆盖 `HandleQuickSelectionMouseDown` 的 `e.shift/e.alt` 路径）；真实鼠标在 512² 贴图上点击（探针覆盖）；多选 UV 重叠场景（验证贴图 50×50 网格采样无重叠命中）。

### 0.4 生产自检与用户数据

- 自检 23 项 PASS + v0.12 自检 6/6 PASS；`compile_check` 0 error；Unity 刷新 0 error；控制台 0 error。
- 用户原有 `MaskPainterProjects/`（含 `autosave_e1d63` 724,798 B=底图 1_tuned_195219 + 空白图层 3）与 `Assets/MaskPainter/Images/白纸上的彩绘猫耳少女 doodle 拷贝.jpg` 均从测试前备份恢复，逐文件哈希一致。

---

## 0J. v0.12.3 默认底图层验证（相对 v0.12.2）

> 用户需求：在“贴图”列表选择贴图编辑时，所选贴图应出现在“图层”面板（原“图层 3”位置）作为默认底图层。经用户确认采用方案：**直接把默认图层内容设为所选贴图**（图层面板缩略图=贴图、可直接画/擦/变换；不再有独立底图；黑白蒙版/仅黑白预览包含贴图内容）。
>
> 开发期探针 `V0123Probe.cs`（含 `UiPrep`/`UiLog`，已按交付流程清理）；原始证据在 `<internal-evidence>/v0123_*`（`v0123_probe_results.txt`、`v0123_ui_logs.txt`、README 与 3 张真实窗口实拍，**不随公开包分发**）。实拍含用户工程贴图/旧 autosave 内容，仅内部证据；下文只引用数值与文件名。

### 0.1 自动化探针（`V0123Probe`，20/20 PASS）

| 分组 | 覆盖与实测结果 |
|---|---|
| 新贴图文档（3 项） | `SetTargetTexture(kipfel_hair_mask_outline 512²)` → `_baseIsLayer=true`；`FindBaseLayer()` 存在、`isBaseLayer=true`、bounds 0,0,512,512、像素与贴图逐像素一致（`IsTex`）；名称=贴图名；`_activeLayer`=该层；`_targetTexture`=所选贴图；`baseSource=TargetTexture`；图层列表 `[0 'kipfel_hair_mask_outline' base=True 512x512]` |
| 合成不重复（1 项） | `BuildVisibleCompositePixels` 与 `BuildExportPixels(true)`（仅图层）对比：GPU max=0、CPU max=0、CPU vs GPU max=0（`Direct GPU base` 亦验证）；半透明贴图下若叠独立底图会出现差异，实测无重复 |
| 底图层可编辑 + 撤销（2 项） | 画笔在默认底图层拖动 → 改变 4,561 像素、`dirty=true`、undo 0→1、active=底图层；`UndoLast` 后像素逐字节恢复、`_baseIsLayer=true`、底图层对象不变 |
| 参考像素/魔棒（2 项） | `ReferenceCanvasPixels()` 与底图层像素同数组（512²=262,144）；魔棒基于参考选中成功（`hasSelection=true`） |
| 保存/加载（3 项） | 写 `.mpmask`：manifest `baseIsLayer=true`、layer `isBaseLayer=true`、`hasBase=false`（无独立底图段）；加载后底图层像素/内容保留、目标贴图重连、`baseIsLayer=true`、参考底图重建（262,144）；合成仍不重复（max=0） |
| 切图缓存 A/B/A（1 项） | A(1_tuned 2048²)/B(1 2048²) 各自生成默认底图层；在 A 底图层绘制后切 B 再切回 A：编辑像素保留（`cacheEditKept=true`）、`baseIsLayer=true`、层=1_tuned |
| 场景实时预览（1 项） | 默认底图层文档：`overrides=7`、1024×1024；强制实时全量刷新 GPU vs CPU max=0 |
| 旧工程迁移（3 项） | ① 用户旧 v0.12.2 autosave 副本（底图 1_tuned_195219 + 空白图层 3，2048²）→ 迁移后 1 层 `1_tuned_195219`（复用空白图层 3；无重复 max=0）；② 迁移后保存再加载：底图层/`baseIsLayer` 保持；③ 旧 v0.12.1 autosave 副本（底图 1 + 渐变 1 + 图层 1）→ 保留 `渐变 1` 且新增默认层 `1`（LeafCount≥2；无重复 max=0） |
| 图片新建/替换（3 项） | `CreateDocumentFromImageBase(64×48)` → 默认层=`probe_img.png`（64×48、`isBaseLayer=true`、`baseIsLayer=true`、`_targetTexture=null`）；`VisibleComposite`=图片本身（max≤1）；`ApplyImageAsBaseReplaceCurrent(96×72)` → 默认层替换为 `replace_base.png`（96×72）、其它层保留（LeafCount=2）、画布 96×72 |
| PSD 导出（1 项） | 默认底图层文档 `SavePsdFileCore` 成功（50,365 B）；`IncludeBase=false`，底图层作为普通像素层导出（无独立底图段） |

### 0.2 真实鼠标 / 界面验证

- **旧 autosave 迁移（图层面板）**：`UiPrep` 加载用户旧 v0.12.2 autosave 副本（底图 `1_tuned_195219` + 空白 `图层 3`）→ 迁移后图层面板显示 `1_tuned_195219`（缩略图=贴图、当前=1_tuned_195219、原“图层 3”位置被默认底图层替换）；截图 `v0123_ui_legacy_migrated.png`（内部）。
- **真实鼠标在默认底图层绘制**：46px 画笔在画布拖动 → `undo=1`、`dirty=true`、底图层像素和 479,752,946→475,506,378；截图 `v0123_ui_painted_base_layer.png`（内部）。
- **真实 `Alt+Z` 撤销**：`undo=0`、底图层像素和恢复 479,752,946、层仍为默认底图层；截图 `v0123_ui_after_altz_undo.png`（内部）。
- **实时预览**：迁移后的旧文档实时材质覆盖 7 个材质槽（7 Renderer/21 贴图槽）；探针 GPU==CPU max=0。
- 说明：探针运行期间曾因自动保存 tick 覆盖用户 `autosave_e1d63`；已在后续探针中关闭自动保存（`AutoSaveMinutes=0`，结束后恢复原值），并在交付前用测试前备份完整恢复用户 `MaskPainterProjects`（原始 `autosave_e1d63` 724,798 B 等，见 §6）。

### 0.3 未自动化 / 未重跑（如实）

- v0.12.2 的 `V0122PerfProbe`/`V0122VerifyProbe`/`V0122Pen2Probe` 与 v0.12.0/0.12.1 旧探针源码已按流程清理，本轮未重跑；生产自检 23+6 项与 `V0123Probe` 覆盖回归；PSD codec 11 文件未改。
- 未自动化：真实鼠标点击贴图列表（v0.12.2 已真实验证切换贴图；本轮通过旧 autosave 迁移 + 探针/界面验证）、真实鼠标“设为底图”弹窗按钮（探针直接调用替换实现，弹窗布局未自动化点击）。

### 0.4 生产自检与备份

- `实时蒙版绘制/自检（不改材质）`：**PASS**（23 项）；`实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）`：**PASS（6/6）**。
- 用户数据：测试前整体备份 `MaskPainterProjects`（3 组 autosave）与 `Assets/MaskPainter`（用户图片 `白纸上的彩绘猫耳少女 doodle 拷贝.jpg`）；交付前恢复，用户 `autosave_e1d63...` 原始 724,798 B（底图 1_tuned_195219 + 空白图层 3）恢复；`Assets/MaskPainter/Images` 未动。

---

## 0K. v0.12.2 修复/优化验证（相对 v0.12.1）

> 开发期探针 `V0122PerfProbe.cs` / `V0122VerifyProbe.cs` / `V0122Pen2Probe.cs` / `V0122BreakProbe.cs` / `V0122DiagProbe.cs` / `V0122Demo.cs`（已按交付流程清理）；原始证据在 `<internal-evidence>/v0122_*`（`final_perf.txt`、`baseline_perf.txt`、`final_verify.txt`、`final_pen_base.txt`、`final_selftest.txt` 与 7 张实拍，**不随公开包分发**）。实拍含用户工程贴图/窗口内容，仅内部证据；下文只引用数值与文件名。

### 0.1 画笔快速滑动卡顿/间断优化

| 项目 | 基线（v0.12.1 构建） | 优化后（v0.12.2） |
|---|---|---|
| 1a 用户文档副本（2048²、2 层、选区 14643px、实时预览开）快速笔划 12 事件 | avg **48.4ms** / med 43.6 / p95 65.1 / max 65.1；总计 580.7ms | avg **3.7ms** / med 3.9 / p95 5.2 / max 5.2；总计 44.1ms（≈13×） |
| 1b 无选区 + 实时预览，16 事件（跳跃约 180–220px） | avg 49.0ms / p95 60.7 / max 60.7 | avg **4.5ms** / p95 7.0 / max 7.0 |
| 1c 无选区、关实时预览 | avg 47.5ms / p95 63.3 | avg 6.5ms / p95 23.4（含一次性 GC/系统抖动） |
| 1e 最坏：每事件 PaintAt + 强制实时全量刷新（8 事件） | avg 38.4ms / p95 41.4 | avg **6.3ms** / p95 10.1 |
| 1d 组件：画布全量预览 / 实时全量 | 56.8ms / 0.6ms（缓存命中 24.5 / 0.1） | 29.7ms / 0.7ms（缓存命中 6.7 / 0.0）；拖动期间不再每事件走全量 |
| 连续性：画笔 r=24，一次跳跃 100/200/300/600/1000/1600 画布 px（沿 40 采样点） | 100px：40/40；200px：**5/40**（内段 25/25 空白）；300/600/1000/1600：**3/2/1/1** 个非零 | 全部 6 档：**40/40 非零、内段空白 0/25、midAlpha=255**；单次耗时 32–50ms（仅最大跳跃的一次性插值成本） |
| 真实鼠标快速横滑（6 步 × 8ms，约 0.7 画布宽，画笔 r=26） | 2 个孤立点：nonzero=100、span=1617、zeroRuns=1、**maxZeroRun=1517px**、中心 alpha 采样 1 | **连续笔迹**：nonzero=1570、span=1570、zeroRuns=0、maxZeroRun=0、中心 alpha 连续（8→255）；截图 `v0122_brush_real_mouse.png`（内部） |
| 增量预览正确性（4 种显示模式 + 选区；768² 预览，2048² 文档） | — | 增量 vs 全量 CPU max=1；增量 vs 全量 GPU max=1；CPU vs GPU max=1（修复映射后） |
| 实时预览增量正确性（1024²、7 材质槽、2 层） | — | 增量 vs 全量 CPU/GPU max=1；changedPx=21095 |
| GPU 整数像素映射修复（`Direct GPU base-only` vs 画布最近邻） | 旧版 2048→768：约 80,320 像素偏 1 格（最大 141，采样 (103,0) gpu=140/base=136） | 修复后 **diffPx=0、max=0**；合成坐标测试 (0,0)/(1,0)/(103,0)/(767,767) 全部精确命中 |

实现摘要：`PaintUV` 取消 `dist > radius*6` 截断改为任意长度连续插值（步距 `radius*0.2`，上限 4096 步）；`MaskPainterBrush` 径向 alpha LUT + 快路径（逐字节等价，`BrushSelectionClip` 仍 PASS）；拖动期间 `UpdateStrokePreviewIncremental` 只重算笔段 bbox 预览像素并 `SetPixels32(x,y,w,h)` 局部上传；`UpdateRealtimeIncremental`/`ApplyRealtimeIncrementalDirty` 合并脏区（50ms 节流），松手 `OnStrokeEnded` 后约 40ms 全量 GPU 刷新；笔画期间 `OnEditorUpdate` 跳过选区蚂蚁线重建重绘；`MaskPainterCompose.shader` BASE/LAYER/TRANSFORM 改用整数像素映射 `min+(2p+1)*bw/(2*out)` 与 CPU 一致。

### 0.2 钢笔：拖动锚点/重合点拉手柄调曲线 + 直接拖段弯曲线

开发探针 `V0122Pen2Probe` **13/13 PASS**：

| 场景 | 结果 |
|---|---|
| 拖动平滑闭合路径最后锚点（普通拖） | `dragKind=AnchorCurve`；锚点位置不变；out=(-0.030,0.090)→(0.050,0.090)，对称 in 同步；最后一段中点 (0.441,0.436)→(0.471,0.436)；undo +1 |
| `Ctrl+拖动` 最后锚点 | `dragKind=Anchor`；位置 (0.750,0.550)→(0.790,0.520)；手柄不变；undo +1 |
| 拖首锚点入手柄 | `HandleIn`；in 改变；最后一段中点变化 |
| 拖最后一段中点 | `dragKind=Segment`、seg=2；current 0→0（**不新增锚点**）；A/C 锚点位置不变；中点 (0.441,0.436)→(0.491,0.486)；undo +1 |
| 段拖动中 Esc 取消 | 两端手柄恢复原值 |
| 直线闭合段：拖段 | 拉出 C.out=(-0.223,-0.003)、A.in=(0.143,0.163)；中点移动；锚点位置不变 |
| 直线角点闭合段：拖最后锚点 | `AnchorCurve`；C.out=(-0.030,0.110)、C.in=(0.030,-0.110)；位置不变；最后段变曲线 |
| 首尾重合（C=A=(0.20,0.30)）：拖重合点 | `AnchorCurve` idx=2（最后锚点）；A/C 位置不变；C.out=(0.080,-0.080)；最后一段中点改变（形成回环曲线） |
| 首尾重合：`Ctrl+拖动` 重合点 | `Anchor` idx=2；A=(0.200,0.300) 不动、C=(0.150,0.340)；移动最后锚点 |
| 首尾重合：拖 C.outHandle | `HandleOut`；C.out=(-0.070,-0.020)；最后段中点变化 |
| `Alt+点击` 锚点 | 出方向手柄归零、`dragKind=None`（原收回手柄行为保持） |

真实鼠标（窗口实拍 + `PenLog`）：
- 拖动最后锚点 C：`c2 p=(0.700,0.650) in=(-0.024,-0.038) out=(0.024,0.038)`，undo 4→5；截图 `v0122_pen_real_anchor_curve.png`。
- 拖动最后一段中点：A/C 位置 `(0.250,0.300)/(0.700,0.650)` 不变；A.in=(0.029,-0.037)/A.out=(-0.029,0.037)、C.in=(-0.053,-0.002)/C.out=(0.053,0.002)；current=0；undo 5→6；截图 `v0122_pen_real_segment_curve.png`。
- 首尾重合（手动令 C=A=(0.250,0.300)，模拟最后锚点拖回起点）：真实鼠标拖重合点 → A/C 位置不变、C.in=(-0.055,-0.039)/C.out=(0.055,0.039)、undo 4→5，形成闭合回环；截图 `v0122_pen_real_coincident.png`。

### 0.3 选贴图底图

- 开发探针 `V0122Pen2Probe`（BASE 3/3 PASS）：A→B→A 切换 `target=1_tuned_195219`、`baseSource=TargetTexture`、`basePixelsFor=目标`、`baseVsTextureDiffPx=0`；底图被替换为导入图片（`ImportedImage`）后再选当前贴图 → 恢复 `TargetTexture`、diff=0；在 A 上编辑（含 2 层）→ B → A → 图层像素保留且底图=A diff=0。
- 真实鼠标点左侧贴图列表：从 `1_tuned_195219` 切到 `kipfel_hair_mask_outline` → `target=kipfel_hair_mask_outline`、`baseSource=TargetTexture`、`basePixelsFor=kipfel_hair_mask_outline`、`diff=0 max=0`（截图 `v0122_base_ui.png` 为切换前）。
- 说明：同贴图早退分支仅在“底图非所选贴图/缓存不匹配”时触发；底图已是所选贴图时点击无副作用；不同贴图切换走 `ForceBaseFromSelectedTexture` 强制重建底图（保留图层）。

### 0.4 未重跑 / 未自动化（如实）

- v0.12.2 未重跑 v0.12.0 的 PSD/Project/Image/Undo/Flow/GPU/PSD-Ext/Dialog 探针（源码已按交付流程删除）；本次改动集中在画笔写回/预览、钢笔输入、贴图/底图读取与 GPU 整数映射；生产自检 23+6 项与 v0.12.2 探针覆盖回归；PSD codec 11 文件未改。
- 真实鼠标拖拽覆盖：画笔快速横滑、钢笔锚点/最后段/重合点、贴图列表点击；未自动化：长按连续多笔、超大半径（>200px）下的帧率采样、真实文件对话框。

### 0.5 生产自检回归

- `实时蒙版绘制/自检（不改材质）`：**PASS**（23 项，含 `Brush`/`BrushColor`/`BrushSegment`/`BrushSelectionClip` 边界 a=128 精确通过）。
- `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）`：**PASS（6/6）**。

---

## 0L. v0.12.1 修复验证（相对 v0.12.0）

> 开发期探针 `Assets/Editor/MaskPainterDev/V0121Probe.cs`（已按交付流程清理）；原始证据与 3 张实拍在 `<internal-evidence>/v0121_*`。截图均为本项目自绘合成测试图案（无用户/第三方美术、无本机路径），仅作内部证据、**不随公开包分发**。

### 0.1 自动化探针（`V0121Probe`，26/26 PASS）

| 分组 | 覆盖与实测结果 |
|---|---|
| 多图层/单层/保存 + 实时预览（12 项） | 多选 2 层进入变换（统一框 184×84 / 中心 132,82）；初始预览三色；移动 (+100,+50) 后画布实时预览新位置正确、旧位置透明；**变换中预览 GPU vs CPU max=0（589,824 px）**；确认只移动选中 2 层（L1=140,90; L2=260,110; L3=320,300 不动，像素色保持）；一步撤销恢复两层；取消恢复；统一框 0.5× + 旋转 30° 后各层 bbox 47×47、非空像素 1,032、L3 不动；撤销恢复；单层 `Ctrl+T` 再次按下=确认；单层撤销恢复；保存中变换先提交并持久化（重新载入 bounds=55,45,50,50） |
| 分组变换（2 项） | 选中分组展开 2 个像素子层；统一移动 (+100,+50) 后仅组内 L1/L2 移动，组外 L3 不动；撤销恢复 |
| 图片作为选中层底图（6 项） | 空选中层导入 40×30 图片：居中 bounds=236,241,40,30、像素=图片、其它层引用/内容不变、进入变换、画布预览为图片色；取消恢复为 512×512 全透明；再次导入并移动 (+60,−30) → 确认 bounds=296,211,40,30、撤销 +1、一步撤销回导入前全透明；非空选中层：合并 bounds=40,40,236,231，原红块 (72,72) 保持红、图片区 (256,256) 为黄、其它层不变、取消完全恢复；多选时只作用于活动层、其它已选层不变；`LoadMaskCopy` 只改选中层（4,096 像素新色）、其它层不变、撤销恢复 |
| 钢笔闭合锚点（5 项） | 3 锚点路径点击起点闭合（contours=1/current=0）；闭合后单独拖动最后锚点 (0.50,0.70)→(0.60,0.78)，首锚不动，撤销 +1；撤销恢复 (0.50,0.70)；手动令末锚点与首锚点重合：点击重合点命中并拖动**最后**锚点 (0.13,0.38)→(0.23,0.45)，首锚不动；闭合手势（最后锚点与起点重合时按下起点并拖）直接移动最后锚点、首锚不动 |
| 场景实时预览（1 项） | 加载场景贴图（1024×1024，realtime overrides=7）；变换移动后 realtime 贴图与变换前相比 **changedPx=13,222**；变换中 GPU vs CPU **max=0**；取消并恢复材质 |
| 生产自检回归（2 套） | 清理前/后重跑：`自检（不改材质）` **PASS**（23 项）；`自检 v0.12（PSD/GPU/HUD/混合）` **PASS（6/6）** |
| 附加边界探针（3 项） | `V0121EdgeProbe`（已清理）**3/3 PASS**：选中空分组→可变换目标=0，不会把未选中的 active 卷进来；`ToggleTransform` 拒绝并提示（不启动变换）；active 与选中项不同时仅变换所选层（active 保持 40,40 不动，选中层 120,120→130,120） |

### 0.2 真实鼠标 / 界面验证

| 项目 | 方法 | 结果 |
|---|---|---|
| 真实鼠标拖动钢笔闭合路径最后锚点 | 界面实拍 + 真实 `mouse_event` 拖拽（窗口 DPI 125% 映射修正后） | 闭合路径 `c0` 末锚点 `(0.330,0.500)` → `(0.380,0.580)`；`PenLog` 确认仅第 5 锚点移动、undo `8→9`（+1）；首次坐标未按 DPI 映射时点击落空会新增当前路径锚点（符合钢笔未命中锚点=加锚点；修正坐标后命中并拖动） |
| 多图层同时变换（界面实拍） | 3 个自绘图案图层（橙条/紫环/青条），选中 2 层 → `自由变换` → 缩放 0.94 + 旋转 16° + 平移 | 截图 `v0121_final_multi.png`：两选中层按统一框实时旋转/缩放显示，未选层保持原位；图层列表“已选 2 项”；顶栏 `385×197 px · 16°`；画布外部分保留且压暗；变换框/手柄/中心点正确 |
| 图片作为选中层底图（界面实拍） | 2 图层 + 自绘底图；选中层载入 240×150 自绘横幅并进入变换 → 平移/旋转 −9° | 截图 `v0121_final_image.png`：选中层实时显示导入图片；其它层保持不动；状态栏说明载入/取消/撤销语义；`当前：选中图层（图片作底图）` |
| 钢笔闭合后锚点（界面实拍） | 5 锚点带手柄曲线 → 点击起点闭合 → 拖动最后锚点 | 截图 `v0121_final_pen.png`：闭合路径完整显示（锚点/手柄/曲线），最后锚点已移动；工具提示含闭合后仍可拖动说明；状态栏“路径已闭合；仍可拖动任意锚点/手柄（包括最后/重合锚点）…” |
| 变换中场景实时贴图 | 探针读取 `_realtimePreviewTexture` 变化并对照 GPU/CPU | 见 §0.1：changedPx=13,222、max=0；`SceneView.RepaintAll` 路径由代码与探针覆盖；未录制 Scene 视图视频 |

### 0.3 未在 v0.12.1 重新执行的范围

- v0.12.0 的 PSD/Project/Image/Undo/Flow/GPU/PSD-Ext/Dialog 探针源码已按交付流程删除，**未在 v0.12.1 重跑**；其对应代码路径本次改动仅涉及：`ProjectIO` 保存/另存/导出前的变换提交、`ClearMask/CreateMask` 清理变换状态、`Undo.cs` 估算新快照、`MaskDocumentCore` 合成采样入口、`RealtimePreview/ColorLayers` 预览包含变换层；v0.12.1 探针已覆盖保存中变换、撤销恢复、`LoadMaskCopy`、预览/实时预览与自检回归。PSD codec 11 文件未改动。
- 真实鼠标拖动变换手柄/多选图层列表（Ctrl 点击）未自动化；多选通过窗口 API + 界面实拍验证。

---

## 1. 自动化测试结果总览（最终代码状态）

> 下表 v0.12.0~0.12.12 探针结果为当次交付记录；v0.12.13 回归新增 `V0133V`（20 项）与 `V0133P`（13 项）、真实 16-bit `成品海报.psd`、两套生产自检重跑 PASS；旧探针源码已清理，未重跑。

| 测试 | 结果 | 覆盖/备注 |
|---|---|---|
| `V0133V`/`V0133P`（v0.12.13 新增） | **PASS（20 + 13 项）** | 剪贴/显隐/撤销重做/工程/PSD 原生剪贴；移动图层/组/撤销；变换组/单层；Shift 等边/不加选；快捷键全表+编辑焦点；滚轮/滚动条/行拖动；设置默认值；16/32-bit raw+ZIP+预测、16-bit 灰度、真实 16-bit、CMYK/位深7/PSB 明确失败、60.psd/图片/显隐/保存读取回归；见 §0 |
| `V0132V`（v0.12.12 新增） | **PASS（13 项）** | 表情参考.psd 全分辨率 base/合并图（PSNR 57.91）；`打开…` 无底图/底图/新建图层 + `添加PSD…`/拖入 + 高频 sharp.psd/60.psd；预览 1:1（PSNR 99/梯度 1.0）、GPU=CPU max1、1px 条纹保留、降采样提示、图片/显隐/保存读取回归；见 §0 |
| `V0131V`（v0.12.11 新增） | **PASS（17 项）** | `打开…` 选 12345.psd 的无文档/无底图/选中底图/新建图层均成功；PSD 内容签名一致；直接 PSD 入口回归；60.psd 文字栅格化；扁平化 PSD 合并图底图/`PSD 合成` 层+显隐恢复；CMYK/假 PSD/无效 mpmask 明确失败；图片拖入/显隐合成/工程保存读取；见 §0 |
| `V0130`（v0.12.10 新增） | **PASS（20 项）** | 多格式解码（PNG 8/16bit/调色板、WEBP 有损/无损、TIFF raw/LZW/Deflate、GIF、ICO）、损坏/未知格式明确报错、选中图后拖入新增独立层（原层不变）、隐藏/不透明度独立控制、WEBP/PNG/TIFF 连续导入旧层不变、PNG 资源转存、SVG/坏 WEBP 提示、空工程原行为、菜单合并回归、多图层保存读取；见 §0 |
| `V0129`（v0.12.9 新增） | **PASS（13 项）** | 棋盘格白/灰+仅显示（导出逐字节不变、预览/mode3 alpha）、26 模式菜单、必需 6 模式数值、全 26 模式 CPU/GPU 0 失配、UI helper 混合+撤销/重做、不透明度/填充撤销/重做、清重做、Ctrl+Shift+Z/Ctrl+Y、复制、工程保存+旧默认、拖动排序撤销/重做、像素撤销/重做、新文档清栈；见 §0 |
| `V0128`（v0.12.8 新增） | **PASS（11 项）** | 不透明度/填充合成 alpha、结构撤销、工程保存读取、HSV 色域取色、HSL/RGB/Hex、色号添加/持久化/选择/移除、取消恢复、按钮宽度、取色画笔、图层拖动排序+撤销；见 §0 |
| `V0127ColorLayers` + `V0127Selection`（v0.12.7 新增） | **PASS（16 + 8 项）** | HSL/RGB/Hex/色号/持久化/背景/取消/绘制/设置入口/设置窗/图层拖动/复制删除撤销/工程保存；UV 选区无孔/拓补/覆盖层/填充撤销/颜色回退；见 §0 |
| `V0126Probe`（v0.12.6 新增） | **PASS（15 项）** | 大岛无孔+点击==填实光栅化；旧孔中心点击；空白不选；覆盖层 5 状态 + 快速档位+ants tick 逐像素一致；归零==raw；相邻岛区分；拓补+2 填充/Undo；合成环形岛深孔 fallback；孔内独立/重叠岛可点选；见 §0 |
| `V0125Probe`（v0.12.5 新增） | **PASS（8 项）** | ExpandSelection r0/r1/r2；UV 选区实时拓补+蚂蚁线覆盖层/像素统计；拓补选区填充+Undo；加选/减选后统一外扩；颜色模式拓补；上下文失效；实时预览持久化；移除载入 UI 但拖入图片路径可用；见 §0 |
| `V0124Probe`（v0.12.4 新增） | **PASS（16 项）** | UV 岛构建（50 岛/17,694 三角形）；单击岛选区==2×2 光栅化；最大岛 5,194 三角形/160ms；相邻岛不相交；空白不选/3px 吸附；Shift 加选/Alt 硬减选；UV 选区填充+撤销；颜色模式/无 UV 回退；512² 贴图；见 §0 |
| `V0123Probe`（v0.12.3 新增） | **PASS（20/20）** | 默认底图层=所选贴图/图片；合成不重复（GPU/CPU max=0）；底图层绘制/撤销；参考像素/魔棒；保存/加载往返；A/B/A 缓存；场景实时预览 GPU==CPU max=0；旧 v0.12.2/v0.12.1 工程迁移；图片新建/替换；PSD 导出；见 §0 |
| `V0122PerfProbe`（v0.12.2 新增） | **PASS（基线/优化对比 + 6 档连续性）** | 用户文档副本 2048²/2 层/选区/实时预览：1a avg 48.4→3.7ms、1b 49.0→4.5ms、1e 38.4→6.3ms；跳跃 100–1600px 连续性 40/40 非零（旧版 1–5/40）；见 §0.1 |
| `V0122VerifyProbe`（v0.12.2 新增） | **PASS（6 项）** | 增量 vs 全量 GPU/CPU：4 显示模式 + 选区 max=1；松手后延迟全量刷新；实时预览增量 vs 全量 CPU/GPU max=1、changedPx=21095；见 §0.1 |
| `V0122Pen2Probe`（v0.12.2 新增） | **PASS（钢笔 13/13 + 底图 3/3）** | 拖锚点拉手柄/Ctrl 移动/拖段/直线段/重合点/Alt 收手柄/段取消恢复；A→B→A 底图、同贴图恢复底图、缓存恢复；见 §0.2/§0.3 |
| `V0121Probe`（v0.12.1 新增） | **PASS（26/26）** | 多图层/分组变换、旋转缩放、一步撤销/取消、图片作选中层底图（空/非空/多选/LoadMaskCopy）、保存中变换、变换中画布与场景实时预览 GPU==CPU、钢笔闭合/重合/闭合手势拖动与撤销 | 
| 旧自检 `实时蒙版绘制/自检（不改材质）` | **PASS** | 23 项：画笔/颜色/线段/图层操作/保存/魔棒/选区组合/钢笔/选区填充/AA/叠加/清理等；不改材质/场景 |
| 新自检 `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）` | **PASS（6/6）** | 默认参数；26 混合键（20 分离 + 6 非分离；GPU=20）；PSD 往返（marker/base/隐藏/负坐标/像素/meta）；GPU 合成 vs CPU max=1；GPU 变换 vs CPU max=1；HUD 采样/格式化 |
| `V012CoreProbe` | **PASS（19）** | 绘制/合成/导出/撤销/画布外保留/缩略图/混合/可见合成 |
| `V012ProjectProbe` | **PASS（15）** | `.mpmask` 保存/读取/画布外/像素/alpha/图层/路径/PNG×4/JPEG/恢复点 |
| `V012ImageProbe` | **PASS（22）** | TGA/BMP/PNG 解码、导入进入变换、居中/越界 bounds、取消/确认/撤销、旋转越界保留、预览 bbox、导出画布尺寸、重复导入、内容去重、空文档图片作底图 |
| `V012UndoProbe` | **PASS（16）** | 105 笔触→100 步、tile 2.48 MB（整层约 400 MB）、64 MB 上限→15 步/63.8 MB、淘汰标记、警告 ratio=1.00、清理旧撤销→7 步/29.8 MB、整层填充撤销、选区填充 36 tiles/579 KB 撤销 |
| `V012FlowProbe` | **PASS（16）** | Ctrl+S 保存、Ctrl+Shift/Alt+S 打开另存为、场景锁禁用/恢复/窗口生命周期、工程自动保存（.bak/清除脏/自动保存时间）、PSD 自动保存只写恢复点且 PSD 不变、恢复扫描/加载、另存工程/PSD 成为当前、导出 PNG 不改当前 |
| `V012PsdProbe` | **PASS（13）** | paizi1、paizi 文本+隐藏、Nemu（39 层/调整/效果/组）、导出/回导、PSD 回导读 marker、已有底图追加（base 不变 + 撤销） |
| `V012PsdExtProbe` | **PASS（14）** | qigai、hc_src、SIf、kipfel 导入/合成对照/导出/回导（见 §3） |
| `V012GpuProbe` | **PASS（17 项 + 7 组基准）** | GPU 可用；合成对照（含底图/仅图层/20 混合/10 层/越界/opacity）；窗口预览/可见/彩色导出/灰度导出 GPU vs CPU **max=1**；CPU 优先走 CPU；Auto≥3 层走 GPU；不支持混合（hue）回退 CPU；变换重采样 max=1；HUD 采样/GPU 可用；基准见 §4 |
| `V012DialogProbe` | **PASS（3）** | PSD 确认窗打开；取消关闭且文档不变；`DoImport` 继续导入 Nemu→2048²/23 根/当前文件=PSD 副本/dirty=false/关窗 |
| `V012ShortcutProbe`（诊断） | 诊断完成 | 862 快捷键；默认配置只读导致直接 rebind 失败（已改临时可写配置）；临时配置继承快捷键（Undo 保持 Ctrl+Z）；给出最终场景锁方案 |

> 探针中 `BuildVisibleCompositePixels` 等通过反射调用；反射参数/层级计数探针自身 bug 已在开发中修正（PSD `IsGroup`、`CountTree` 类型、比较方式：RGBA 预乘/透明区忽略、RGB 合并图只比宿主有内容像素）。

---

## 2. 真实输入 / 交互验证

> 说明：本节 v0.12.0 截图（`v012_*.png`）为作者内部验证证据，其中部分含用户/第三方美术或本机路径；v0.12.1 新增截图（`v0121_final_*.png`）为自绘合成测试图案；v0.12.2 新增实拍（`v0122_brush_real_mouse.png`、`v0122_pen_real_anchor_curve.png`、`v0122_pen_real_segment_curve.png`、`v0122_pen_real_coincident.png`、`v0122_base_ui.png`）为真实插件窗口（含用户工程贴图/UI 文字，其中 `v0122_pen_before.png` 为空白画布自绘钢笔路径）；**全部截图均不随公开包分发**（公开包不含任何截图）。截图编号仅用于溯源；如需公开演示图，请用自制测试素材重拍（见 `PUBLISHING_CHECKLIST.md`）。

| 项目 | 方法 | 结果 |
|---|---|---|
| 真实 `Ctrl+S` | `keybd_event` 发送到插件窗口；`kbd_project.mpmask` SHA-256 前后对比 + 状态检查 | 文件哈希 `3AF087FA…→8834AE9D…`、mtime 更新；`dirty=False`、`lastSaved=16:40:04`；Unity `sceneDirty=True`（场景未被保存） |
| 真实 `Ctrl+Shift+S` / `Ctrl+Alt+S` | 真实按键；按标题捕获弹窗 | 分别打开 `另存为` 弹窗（606×797 截图 `v012_saveas_dialog.png`）；关闭正常 |
| 真实场景保存锁 + `Ctrl+S` | `LockSceneSave=true` → 快捷键绑定为空（`saveBinding=''`）→ 真实 `Ctrl+S` | 插件文件保存（哈希改变、`dirty=False`、`lastSaved=16:40:59`）；`sceneDirty=True`（未保存场景）；`lockActive=True`；`DemoRestore` 后 `lockActive=False`、绑定恢复 `Ctrl+S` |
| 真实鼠标画笔 | 空白 1024² 文档，真实鼠标左键拖拽（12 步移动） | 画布出现黑色笔触；工具栏 `撤销 ×1/100`；`未保存更改`（截图 `v012_final_paint.png`） |
| 真实鼠标快速横滑画笔（v0.12.2） | 2048² 测试文档、画笔 r=26；真实鼠标 6 步 × 8ms、约 0.7 画布宽（先点标题栏聚焦） | `StrokeAnalysis`：nonzero=1570、span=1570、zeroRuns=0、maxZeroRun=0、中心 alpha 连续；`撤销 ×1/100`；截图 `v0122_brush_real_mouse.png`（内部） |
| 真实鼠标拖钢笔锚点/最后段/重合点（v0.12.2） | 1024² 测试文档，闭合 3 锚点路径；真实鼠标拖 C 锚点 → 拖最后段中点 → 重设首尾重合后拖重合点 | 拖锚点：pos 不变、C.in/out 对称 (−0.024,−0.038)/(0.024,0.038)、undo+1；拖段：A/C 位置不变、两端手柄改变、current=0、undo+1；重合点：pos 不变、形成回环曲线、undo+1；截图 `v0122_pen_real_*.png`（内部） |
| 真实鼠标点贴图列表切图（v0.12.2） | 从 `1_tuned_195219` 真实点击 `kipfel_hair_mask_outline` 行（窗口 125% 缩放坐标换算） | `target=kipfel_hair_mask_outline`、`baseSource=TargetTexture`、`basePixelsFor=kipfel_hair_mask_outline`、`baseVsTextureDiffPx=0`；截图 `v0122_base_ui.png`（切换前，内部） |
| 旧 autosave 迁移后图层面板（v0.12.3） | 加载用户旧 v0.12.2 autosave 副本（底图 `1_tuned_195219` + 空白 `图层 3`）；实拍图层面板 | 图层面板显示 `1_tuned_195219`（缩略图=贴图、当前=1_tuned_195219；原“图层 3”被复用为默认底图层）；截图 `v0123_ui_legacy_migrated.png`（内部） |
| 真实鼠标在默认底图层绘制（v0.12.3） | 真实鼠标左键拖动画笔（46px）在画布中央；`UiLog` 读取底图层 | `undo=1`、`dirty=true`、底图层像素和 479,752,946→475,506,378；图层面板始终显示 `1_tuned_195219`；截图 `v0123_ui_painted_base_layer.png`（内部） |
| 真实 `Alt+Z` 撤销底图层绘制（v0.12.3） | 真实按键 | `undo=0`、像素和恢复 479,752,946、默认底图层保持；截图 `v0123_ui_after_altz_undo.png`（内部） |
| 真实鼠标单击 UV 发撮（v0.12.4） | 2048² `1_tuned_195219`；快速选择（自动→UV 区域）；真实单击两处发撮 | 小发撮→`UV 岛 #7，128 三角形：7,059 像素`；高发撮→`UV 岛 #43，964 三角形：97,125 像素`；蚂蚁线/半透明覆盖贴合 UV 边缘；截图 `v0124_ui_selected.png`、`v0124_ui_tuft.png`（内部） |
| UV 选区生成蒙版（v0.12.4） | 真实选择后 `填充前景` 白色 | 白色蒙版形状=UV 选区（97,125 像素）；`撤销 ×1/100`、`未保存更改`；截图 `v0124_ui_filled.png`（内部） |
| 真实 `Alt+Z` 撤销 UV 蒙版填充（v0.12.4） | 真实按键 | `已撤销：填充选区`；像素恢复、选区仍 97,125 像素；截图 `v0124_ui_undone.png`（内部） |
| 真实鼠标点击 UV 发撮 + 边缘拓补（v0.12.5） | 2048² `1_tuned_195219`；快速选择（自动→UV）；真实点击高发撮；`SetQuickExpandPx(2)`（与滑杆同一处理函数） | 点击 → `UV 岛 #43，964 三角形：97,125 像素`；+2px → `100,766 像素`（+3,641）；蚂蚁线实时外扩、顶部/左侧像素统计同步；状态含“边缘拓补 +2px”；截图 `v0125_ui_expand2.png`（内部） |
| UV 靶标光标 / 左栏精简（v0.12.5） | 合成 MouseMove 悬停 + 窗口实拍 | 靶标光标（四角括号+十字准星+UV 标签）清晰可见；图片/PSD 说明两行；无“载入已有蒙版/图片”分区；实时预览 3 行紧凑布局；`v0125_ui_cursor.png`、`v0125_ui_options_cursor.png`、`v0125_ui_top.png`（内部） |
| 窗口缩放布局（v0.12.5） | MoveWindow 1818×1000 | `边缘拓补`/`归零`/模式栏/左侧选项完整显示、无重叠；画布/图层/颜色正常；`v0125_ui_resized.png`（内部） |
| 真实鼠标点击大岛（v0.12.6） | 真实点击 Hair_Back 大 UV 岛（UV 0.60,0.50） | `UV 岛 #19，5194 三角形：880548 像素`（原 880,381+123 孔洞像素）；仅一条外轮廓蚂蚁线、无内圈/旧线；`v0126_ui_big.png`（内部） |
| 大岛拓补 +2（v0.12.6） | `SetQuickExpandPx(2,true)`（滑杆同一处理函数） | 880,548→**908,920 像素**（+28,372）；仅一条外扩轮廓、无 0px/旧轮廓；`v0126_ui_big_expand2.png`（内部） |
| 设置入口真点（v0.12.7） | 真实鼠标点击顶部工具栏 `设置` | 打开 `蒙版绘制 · 设置` 窗口并实拍 `v0127_ui_settings.png`；关闭后主窗口数据保持；设置项读写成功（探针） |
| 调色器 UI（v0.12.7） | 同一 `MaskPainterColorPickerWindow.Open` 路径 + UI 实拍 | HSL 210/80/50 → #1980E6 / RGB 25,128,230；原色/新色、默认 12 色、添加/移除色号按钮显示正常；`v0127_ui_picker.png`（内部）；调色器数值/添加/绘制由 `V0127ColorLayers` 验证 |
| 图层无箭头 + 拖动（v0.12.7） | 实拍 + 合成 MouseDown/Drag/Up（`HandleLayerListMouse`） | 工具栏仅 `+图层/+分组/删除/解组/复制`；排序 `[3,2,1]→[1,3,2]`、撤销恢复；真实 OS 拖拽未稳定自动化（见 §0.3） |
| 拾色器 PS 布局 + 真实交互（v0.12.8） | 实拍 + 真实点击色域/默认色块/添加色号 | 色域/色相条、新的/当前、HSL/RGB/色号、色板；点击色域→#95413F、点击红块→#E53935、添加色号→我的色号+1 且 prefs 记录；截图 `v0128_picker3.png` |
| 图层不透明度/填充真实拖动（v0.12.8） | 真实鼠标拖动滑块（x 2095→2025 / 2088→2045 等） | opacity 255→71（28%，画布变暗）、204→126（49%）；fill 153→72（28%）；`v0128_ui_final_after.png` |
| 按钮尺寸（v0.12.8） | 实拍 + `CalcSize` | 图层 5 按钮、打开…/新建、调色器按钮均完整显示，无裁切；见 §0.1 |
| 画布棋盘格（v0.12.9） | 实拍 + 缩放/平移/模式切换 | 白/浅灰棋盘格透过半透明红圆清晰可见；220% 缩放/平移裁剪正确；仅彩色图层模式同样显示；`v0129_checker*.png` |
| 混合模式（v0.12.9） | 实拍 + 真实键盘撤销/重做 | 正片叠底实拍（橙底/深绿方块、下拉“正片叠底”）；`Alt+Z`→正常、`Ctrl+Shift+Z`→正片叠底、`Alt+Z`+`Ctrl+Y`→正片叠底；`v0129_blend_normal/multiply.png` |
| 拖入独立图层 + 多格式（v0.12.10） | 探针（真实文件）+ 真实窗口实拍 | 选中 `1_tuned_195219` + 拖入 WEBP/TIFF/PNG → 4 层（`full_rgba`/`full_lzw`/`full_lossy`/`1_tuned_195219`）；解码/像素/资源/提示/保存读取见 §0；`v0130_ui_layers.png` |
| PSD 入口/多状态/兜底（v0.12.11） | 探针（真实 12345.psd 等）+ 确认窗 DoImport 同路径 | `打开…`（OpenOrImportSelectedFile）→ PSD 导入：无文档自动底图 4096、无底图/选中底图/新建图层追加 4 层、内容签名一致；60/fs1/123/23456/4 直接导入全成功；扁平化兜底；CMYK/假 PSD/坏 mpmask 明确失败；见 §0 |
| 七项功能 + PSD 16/32-bit（v0.12.13） | V0133V 20 + V0133P 13 + 真实输入/截图 + 自检 | 剪贴、移动/变换、选框、快捷键、滚动、设置、16/32-bit、真实 16-bit、明确失败、回归；见 §0 与 v0133_internal |
| PSD 清晰度/预览采样（v0.12.12） | 探针前后量化 + 231% 视图实拍 | 预览 768×643→2450×2052；PSNR 24.57→99.00；梯度 0.582→1.000；GPU/CPU max 255→1；全分辨率=PSD 合并图 57.91；`v0132_ui_sharp.png` |
| 真实 `Alt+Z` 撤销 | 真实按键 | 状态 `已撤销：画笔`；`撤销 0/100`；笔触消失（截图 `v012_final_undo.png`）；`未保存更改` 保守保留 |
| 真实 `Ctrl+Z` 说明 | 发送 Ctrl+Z 时测试脚本前置 Alt 解锁前台可能残留 Alt；插件撤销键为 **Alt+Z**，`Ctrl+Z` 归 Unity 场景撤销 | 文档/自检按 Alt+Z 说明；不宣称 Ctrl+Z 插件撤销 |
| 真实鼠标点击 PSD 导图确认窗按钮 | `mouse_event` 对 Unity utility 窗口自动化 | **不稳定**（首次点击常只激活窗口；弹窗/按钮命中受前台/TOPMAX 影响）；改用窗口回调探针验证 `DoImport`/`Close`，截图确认布局；真实用户点击路径与 `OnGUI` Button 标准实现一致 |
| 真实外部文件拖入（资源管理器→窗口） | — | **未完成真实 OS 拖拽**：仅代码路径/`DragAndDrop` 处理已实现，左栏 `添加图片…/添加 PSD…` 按钮兜底可用。若 Unity 以管理员运行而资源管理器非管理员，Windows UIPI 会阻止外部拖入（界面提示已说明）。**交付说明如实标注** |
| 真实鼠标点纹理列表行 | 自动化点击坐标（干净态） | 本次未命中（此前开发期通过菜单/程序切图）；纹理扫描列表加载与切图逻辑由旧版验证与 `ImageProbe`/`ImageDemo` 覆盖；不宣称本轮真实鼠标切图通过 |
| 真实 `Ctrl+O` 打开对话框 | — | 快捷键处理与 `FlowProbe` 菜单/文件路径验证；文件对话框为 Unity 原生面板，未自动化点击 |
| 真实拖动变换手柄 | — | 变换数学/预览/确认/撤销经 `ImageProbe`、`ImageDemo`（截图 `v012_transform_demo.png`/`v012_transform_confirmed.png`）与 GPU/CPU 变换对照验证；真实鼠标手柄拖拽未自动化 |
| PSD 导入确认窗 UI | 实拍 + 回调探针 | 截图 `v012_psd_dialog.png`（Nemu 2048²/23 层/18 强制项/底图规则/继续/取消）；`V012DialogProbe` 继续/取消 PASS |
| 设置窗 UI | 实拍 | `v012_settings.png`；修复场景锁定标签截断（之后复测未再截图，代码已改短）+ 说明行 |
| 导出/另存为 UI | 实拍 | `v012_export_dialog.png`、`v012_saveas_dialog.png`；路径/格式/内容/按钮/提示可读 |
| 撤销内存警告条 | 临时 64 MB 上限 + 22 次整层填充 | `v012_undo_warn.png`：`撤销 ×15/100`、黄条 `撤销 60.0 MB / 上限 64.0 MB（撤销 15/100 步，已自动淘汰较旧历史）…`、`清理旧撤销` 按钮；不遮挡内容 |
| 自动保存恢复条 | 写恢复点 + 扫描 | `v012_recovery_banner2.png`：三行（信息 / 说明 / 右对齐 `恢复` `忽略`），按钮完整可见；`FlowProbe` 恢复/忽略/扫描逻辑 PASS |
| HUD | 实拍 + 采样 | `v012_hud2.png` / `v012_final_paint.png`：`CPU 2% · 内存 10.9 GB · GPU 5% / 显存 5.7 GB`；1 秒刷新；不挡操作；A/B 两次采样值变化 |
| 空状态/清理后 UI | 实拍 | `v012_final_open.png`：空状态不再显示旧工程路径/旧保存时间；新空白文档提示清晰 |

> 文本/数值证据文件：`<internal-evidence>/v012_ps_verify.txt`、`v012_psd_dialog.png`、`v012_undo_warn.png`、`v012_recovery_banner2.png`、`v012_settings.png`、`v012_export_dialog.png`、`v012_saveas_dialog.png`、`v012_hud2.png`、`v012_final_paint.png`、`v012_final_undo.png`、`v012_final_open.png`、`v012_transform_demo.png`、`v012_transform_confirmed.png`。

---

## 3. PSD 样例集成验证（最终冻结 codec，`V012PsdProbe` / `V012PsdExtProbe`）

比较方式：宿主可见合成 vs PSD 缓存合并图；带 alpha 按预乘颜色+alpha 比较；RGB 合并图只比较宿主有内容像素 RGB（透明区/PS 背景色不算差异）。`mean/max` 单位 /255。

| 样例 | 规格 | 强制栅格/烘焙 | 合成 mean / max | 导入（parse+apply） | 导出 | 回导 |
|---|---|---|---|---|---|---|
| paizi1 1.psd | 1024²，1 叶，ColorOverlay | 0 | **0.00 / 0** | 0.1 s | 260 KB / 0.1 s | marker=True，base=底图，1 叶 |
| paizi 1 拷贝.psd | 1024²，9 叶，文字+隐藏 | 1（Type） | **0.00 / 7** | 0.1 s | 2.3 MB / 0.1 s | marker=True，9 叶 |
| Nemu_Neko_sailor_Tex.psd | 2048²，39 层（21 叶+2 组），13 调整+5 效果 | 18 | **1.10 / 3** | 0.6+0.3 s | 5.3 MB / 0.5 s | marker=True，21 叶+2 组 |
| qigai.psd | 4096²，4 叶，2 智能对象+2 调整+2 蒙版 | 6 | **0.019 / 3** | 0.86+2.40 s | 32.7 MB / 1.9 s | marker=True，4 叶 |
| hc_src.psd | 4096²，4 叶，文字效果+2 调整+蒙版+空层 | 5 | **0.397 / 47** | 2.86+4.13 s | 8.1 MB / 3.1 s | marker=True，4 叶 |
| SIf_Emission_BukiyouTwinTail.psd | 4096²，56 层（37 叶+19 组） | 0 | **0.000 / 0** | 3.60+8.16 s | 32.0 MB / 14.1 s | marker=True，37 叶+19 组 |
| kipfel_outfit02.psd | 4096²，124 层（66 叶），54 调整+3 剪贴+2 效果+1 蒙版+1 智能对象 | 61 | **0.259 / 45** | 7.08+8.29 s | 30.5 MB / 2.1 s | marker=True，66 叶 |

- 警告/跳过：paizi1、paizi 文本、hc_src、kipfel 底图未覆盖全画布（空白保持透明）；kipfel 跳过空层 `图层 56/12/19`；均如预期。
- 导出/回导：全部 `HadBaseMarker=true`、base=底图、层/组数量保持；**SIf 19 组保留**；`append to existing base`：已有底图追加 10 层后 base 不变 + 可撤销。
- 与独立 codec 报告一致：PSD 模块独立测试（`work/psd_codec`）回导 7 样例 changedPixels=0；psd-tools 独立校验 marker/元数据/层级/像素/合并图；详见 `PSD_CODEC_REPORT.md` 与 `PSD_CODEC_FINAL_MANIFEST.md`。

**Photoshop 2023 (24.5.0) 打开验证**
- 我们导出的 `export_nemu.psd`：PS 打开成功（2048² RGB 8-bit；顶层 22 + 2 组；`底图` 在底部；隐藏层 `图层 1 / 图层 10 / 图层 11 / 图层 1 拷贝 2` 保留；组 `组 1`、`组 1 拷贝` 保留；中文名/bounds 正常）。证据 `work/v012_ps_verify.txt`。
- `export_paizi_text.psd`：PS 打开成功（1024²；10 层；`罗兰` 为栅格化像素层；隐藏层与底图保留）。
- PSD 子代理独立证据（`work/psd_codec/reports/ps_validation.txt`、`psd_samples/ps_fixture/`）：导出的 5 个 PSD（paizi1/hc_src/qigai/kipfel 70 顶层+负 bounds/中文夹具）全部 OPEN OK；PS 另存夹具回导 mean **0.095/255**；PS 生成的 8 个未剪贴调整层夹具导入 mean **0.000/max 0**；PS 结束后仅原 `用户已打开文档` 打开且未被改动。
- 说明：本轮集成脚本仅完成 Nemu/paizi 文本的 PS 打开（qigai 大文件未纳入该脚本）；其余由子代理真实 PS 证据覆盖。
- 注意：PS 重新保存会丢失 `0x4D50` 底图标记；导出的 PSD 只含像素层+组（调整/效果/文字已烘焙/栅格化）。

**已知 PSD 限制（详见 `PSD_CODEC_REPORT.md` §6）**：PatternOverlay/Bevel/Satin 等未完整支持；未剪贴调整逐层烘焙半透明交叠近似；阴影/辉光/描边 blend 近似 normal（hc_src 文字区 p99 1.5）；部分效果（GdFl/inner 等）无 PS 逐项夹具验证；组效果扁平化；PSB/16-bit/CMYK 等拒绝；解析内存≈输出 RGBA 总和；无 PSD 编辑历史。

---

## 4. GPU 性能与一致性（`V012GpuProbe`，D3D11 / RX 6900 XT / 热缓存含回读）

**一致性**
- 直接合成对照（512×384，10 层含 20 种分离混合、越界、opacity、底图 alpha）：含底图 mean 0.154 / max 3（3/196608 像素 >2）；仅图层 mean 0.118 / max 2。
- 窗口集成：预览 mean 0.021 / max 1；可见合成 mean 0.022 / max 1；彩色导出 mean 0.014 / max 1；灰度导出 mean 0.029 / max 1；变换重采样 mean 0.023 / max 1（515×463，2.5 ms）。
- 基准 1–8 层：mean 0.127–0.183 / max 1–2；无 >2 像素。
- 优先级：CPU 优先不走 GPU 且结果一致；Auto 3 层走 GPU；非分离 `hue` 整次回退 CPU 结果一致；GPU Shader/设备可用（Direct3D11, shaderLevel 50）。

**基准（ms；GPU 热缓存含读回；CPU 参考同公式）**

| 尺寸 × 图层 | GPU 热 | GPU 冷（首次上传） | CPU 参考 | 加速比 |
|---|---|---|---|---|
| 1024² × 1 | 11.7 | 27.0 | 260 | 22.2× |
| 1024² × 4 | 7.0 | 56.0 | 944 | 134× |
| 1024² × 8 | 13.8 | 82.6 | 1905 | 138× |
| 2048² × 1 | 36.9 | 114.8 | 1051 | 28.5× |
| 2048² × 4 | 64.7 | 197.2 | 3799 | 58.7× |
| 4096² × 1 | 169.0 | 640.3 | 4244 | 25.1× |
| 4096² × 4 | 161.3 | 758.8 | 15134 | 93.8× |

- 说明：CPU 参考为未优化逐像素 float 累加（含函数调用/分支）；窗口 CPU 回退同算法。GPU 时间包含 RT 创建、上传（冷）、渲染与回读；实际编辑预览仅上传改动层。
- 显存预算：图层贴图预计 >2 GB（如 4096²×大量层）自动回退 CPU（SIf 14 s 导出即此路径）；不支持混合/GPU 不可用/异常自动回退；GPU 连续失败 3 次禁用。
- 未验证：URP/HDRP、NVIDIA/Intel 驱动、macOS/Linux/OpenGL/Vulkan、`ARGBHalf` 不支持设备的 8-bit 退化路径（代码存在但未实测）；实时预览为 GPU 合成 + 回读贴图（非 RT 直挂材质）。

---

## 5. 撤销 / 自动保存 / 场景锁 / 保存导出

- 撤销预算：默认 100 步 / 512 MB（`MaskPainterSettings` 常量与自检）；`UndoProbe` 见 §1；警告条/清理按钮截图见 §2；整层/选区/结构/变换/PSD 追加撤销路径均有探针覆盖；`Alt+Z` 真实按键撤销见 §2。
- 自动保存：默认 10 分钟；空闲才写；当前 `.mpmask` 自动更新保留 `.bak`、清除脏、显示 `自动保存 HH:mm:ss`；PSD 当前文件只写恢复点（PSD 哈希不变、仍脏）；未保存文档写恢复点；`ScanRecoveries`/加载为未保存脏文档/忽略删除；关闭窗口写恢复点逻辑在 `OnDisable`；定时器在 `OnEditorUpdate`；`FlowProbe` 逐项 PASS。未做真实等待 10 分钟实机测试（通过强制 `_lastAutoSaveTime` 触发 `PerformAutoSave` 验证）。
- 场景保存锁：临时可写配置（字母数字短名 `MPLock<时间><随机>`）继承当前快捷键，清空 `File/Save` 与 `Save As...`；解锁切回原配置并尝试删除临时配置；启动/重载/退出清理遗留；`FlowProbe` 绑定与生命周期 PASS；真实 Ctrl+S 测试 PASS；失败时界面显示“锁定不可用”。限制：仅快捷键；File 菜单/脚本/自动保存无法阻止；`ResetWindowFloating`/窗口关闭 → 恢复。
- 保存/另存/导出：`.mpmask`/PSD/PNG×4/JPEG 内容；`FlowProbe` 与 `ProjectProbe` 覆盖当前文件成为/不成为、`AsSaveAs`、覆盖确认（`SkipOverwriteConfirm` 探针路径）/默认路径/记住目录；导出弹窗/另存为实拍；`导出到电脑…` 默认 Downloads（代码路径/默认目录；未自动化系统文件框点击）。
- 导出弹窗/设置窗/导入确认窗按钮：通过回调/程序调用验证 + 截图；真实鼠标自动化对 utility 窗口不稳定，见 §2 如实说明。

---

## 6. 清理与交付检查

- 已删除：`Assets/Editor/MaskPainterDev/`（全部探针/演示菜单，`DEBUG/V0131/*` 消失）、测试产生的 `Assets/MaskPainter/Masks` 空目录、测试复制的 `Assets/MaskPainter/PSD/{fs1,123,23456,4,flat}.psd` 与 `Images/full_rgba.png`（用户 PSD `12345.psd`/`60.psd`/`表情参考.psd`、图片 `11.png`/`300.jpg`/用户 jpg 保留）、`MaskPainterProjects/` 原 autosave 内容未改（用户 `autosave_f124...未命名` 保留）；以及临时打包脚本 `MaskPainterPackageTmp.cs`（含 `.meta`）。
- **用户数据保护（v0.12.3）**：测试开始前整体备份用户原有 `MaskPainterProjects/`（含 `autosave_e1d63fe39731_1_tuned_195219.mpmask` 724,798 B：底图 `1_tuned_195219` + 空白 `图层 3`；`autosave_9079566dd8f2_1.mpmask` 828,101 B；`autosave_b1faca977c20_1_tuned_195219.mpmask` 724,798 B）与 `Assets/MaskPainter/`（用户图片 `白纸上的彩绘猫耳少女 doodle 拷贝.jpg`）；交付前已整体恢复并校验哈希；未修改用户贴图/材质/PSD/场景。测试期间曾因自动保存 tick 覆盖 `autosave_e1d63`，已还原；后续探针关闭自动保存（`AutoSaveMinutes=0`，结束恢复原值）。
- 已清理 `MaskPainter.v012.*` EditorPrefs（测试目录/设置残留与探针临时 `AutoSaveMinutes`）；旧 `MaskPainter.*` 未动；窗口位置偏好保留（不影响功能）。
- 清理后重新编译/刷新 0 error；旧自检 23 项 PASS、新自检 6 项 PASS；v0.12.3 探针与真实鼠标/界面验证在清理前完成；`v012_final_open.png`/`v012_final_paint.png`/`v012_final_undo.png`（v0.12.0）、`v0121_final_*.png`（v0.12.1）、`v0122_*.png`（v0.12.2）与 `v0123_ui_*.png`（v0.12.3）为实拍（内部证据，不随公开包分发）。
- 未保存场景：验证期间未执行 Unity 场景保存（`sceneDirty` 保持 True）；未改动 `用户已打开文档`（PS 验证只打开/关闭我们导出的文件；子代理证据称结束后仅原文档打开且未被改动）；未改用户贴图/材质/原始 PSD（PSD/图片导入均复制副本并哈希去重）。
- 打包：`Editor/` 源码与工程一致（42 个 `.cs` + shader + asmdef + `LICENSE.md` + `THIRD_PARTY_NOTICES.md` 打进 v0.12.13 unitypackage，共 46 文件 + `.meta`，49 pathname 条目）；公开 dist/zip 仅含源码、公开文档、许可声明与 unitypackage（**不含**截图、内部归档、内部证据清单、真实样例/参考源码）；zip 59 条目；SHA-256 清单见 dist `SHA256SUMS.txt`。
- 开源合规审核：详见 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)（发现并整改：公开包移除含第三方/用户素材的截图、重写并补齐第三方声明与完整许可文本、unitypackage 内置许可、文档脱敏、内部证据/归档移出、发布清单与 `.gitignore`）。

---

## 7. 已知限制与未验证项（如实）

1. **真实外部文件拖入**（资源管理器→窗口）未做 OS 级验证；按钮兜底可用；管理员权限差异会导致 UIPI 阻止拖入（UI 提示已说明）。窗口内图层拖拽由旧版与代码路径覆盖；本轮未自动化。
2. **真实鼠标点击 utility 弹窗按钮**（PSD 导入/导出/另存/设置）自动化不稳定；通过截图 + 回调探针验证；标准 IMGUI Button，无自定义输入劫持。真实鼠标画布拖拽/Alt+Z/Ctrl+S 系列已真实验证。
3. **真实拖动变换手柄/多选图层列表**未自动化；多图层/分组变换数学、实时预览、确认、撤销/取消、GPU/CPU 对照与界面实拍已验证（`V0121Probe` + `v0121_final_multi.png`）；**真实鼠标拖动钢笔锚点/最后段/重合点**已真实验证（§0.2）；**真实鼠标快速横滑画笔**与**真实鼠标点击贴图列表**已真实验证（§0.1/§0.3）。图片作为选中层底图的多选/空层/非空层/取消/撤销均由探针 + 界面实拍验证，未自动化文件选择对话框。
4. **PSD 保真**：文字/形状/智能对象以缓存像素栅格化；调整/效果烘焙为近似（未剪贴调整半透明交叠、阴影/辉光/描边 blend、部分未逐项 PS 夹具验证效果）；PatternOverlay/Bevel/Satin 等不支持；组效果扁平化；PSB/非 8-bit/非 RGB 拒绝；PS 重存丢底图标记；导出仅像素层+组。
5. **GPU**：仅本机 AMD/D3D11/Built-in 验证；非分离混合/超 2GB 贴图/异常回退 CPU；PSD 调整/效果/形状烘焙仍 CPU；实时预览回读贴图（非 RT 直挂）；URP/HDRP/NVIDIA/Intel/非 Windows 未测。
6. **HUD**：GPU/显存依赖 Windows PDH；RDP/VM 无计数器显示 `—`；进程 CPU/内存为整个 Unity 进程；首次 GPU 采样可能 N/A；未在 NVIDIA/Intel 实测（失败路径/超时/禁用由采样器独立测试覆盖）。
7. **撤销**：无重做；插件撤销键为 `Alt+Z`（`Ctrl+Z` 是 Unity 场景撤销）；不跨会话保存；撤销到保存点不清脏标记；结构操作/变换用整层快照；大图层整层快照可能快速占预算（有警告/淘汰/清理）。
8. **自动保存**：未真实等待 10 分钟；定时/空闲条件通过强制触发验证；关闭窗口写恢复点未单独自动化（代码路径 `OnDisable`）；`.bak`/恢复点异常恢复边界未穷举。
9. **场景锁**：仅禁用快捷键；依赖 Unity 临时可写配置可用；失败会提示；极端情况下（强制杀进程）下次启动/重载清理；临时配置删除在 Unity 中可能延迟（下次锁定时按前缀兜底清理）。
10. **旧版兼容**：v0.11.x PNG 蒙版需手动载入/设为底图；旧 `MaskPainterStorage`/`SaveMask()` 仍存在但非主路径；旧自检会创建空 `Assets/MaskPainter/Masks` 目录；未迁移旧设置。
11. **平台/版本**：仅 Unity 2022.3.22f1 / Windows 10 实测；更旧版本 API 兼容性未验证；无移动端/运行时支持。
12. **性能**：SIf 等超大图层集导出 PSD（GPU 预算外回退 CPU）可达十余秒；PSD 导入内存≈输出 RGBA 总和；4096²×124 层导入约 15 s；未做流式/分块 PSD 写。
13. **未实现**：PSD 保留文字/形状/调整/效果、PSB、16-bit、剪贴层 UI/蒙版编辑、图层合并/盖印、直方图/曲线调色、重做、RT 直挂实时预览、外部拖拽 WM_DROPFILES 兜底（仅按钮兜底）。
14. **v0.12.1 新增限制**：变换实时预览约 30ms 节流（松手/确认强制刷新；大图层/多图层时 CPU 回退可能低于 30fps）；隐藏的已选像素层仍参与变换但不在预览中显示；图片作为已有内容层底图时原内容保留在上层（重叠处图片被原内容遮挡；未做“替换内容”模式）；选中分组导入图片时按原逻辑在分组内新建图层；钢笔重合优先“最后/较高索引”锚点，未提供手动选择重合锚点列表；`.mpmask`/PSD 版本元数据字符串更新为 `0.12.1`，格式未变。
15. **v0.12.2 新增限制**：画笔拖动期间预览为脏区增量（CPU 区间重算），松手后约 40ms 全量 GPU 刷新；极长跳跃单次插值步数多（半径 24、跳 1600px 约 47ms）；画笔/橡皮擦写回仍为 CPU、未做 GPU 笔刷；钢笔“拖锚点=拉手柄、Ctrl+拖=移动”；路径段拖动仅对已闭合路径生效（未闭合路径点击仍加锚点）；无独立直接选择/转换点工具；选贴图后默认图层仍是空白透明层（不是把贴图复制进图层）；点击贴图切换会切到该贴图文档（缓存仅存图层，不存自定义导入底图）；`.mpmask`/PSD 版本元数据字符串更新为 `0.12.2`，格式未变。
16. **v0.12.3 新增限制/语义**：默认底图层（所选贴图/图片）进入图层合成后，**黑白蒙版/彩色图层/仅黑白/仅彩色预览与导出包含贴图内容**（用户确认接受）；`设为底图…` 会解除贴图关联；PSD 导入底图、自定义独立底图仍为独立底图（不出现在图层面板）；旧工程迁移仅在“底图=关联贴图且贴图可解析”时发生，迁移后标未保存；旧 v0.12.2 打开 v0.12.3 工程可显示/导出但不能识别 `isBaseLayer`（旧版另存后再用新版打开通过贴图像素匹配认领；若底图层被编辑过则无法匹配，再次点同贴图会新增默认层而非恢复标记）；删除默认底图层后保存 `baseIsLayer=true` 且无底图层（参考底图仍可重建）；图层缩略图/合成仅反映可见层；会话缓存不存独立底图；默认底图层为普通层，可被改名/移动/编组/隐藏/删除/复制（复制副本不是默认底图层）；`.mpmask` 新增 `baseIsLayer`/`isBaseLayer` 字段，格式向后兼容，版本元数据 `0.12.3`。
17. **v0.12.4 新增限制（UV 区域快速选择）**：仅对“有场景网格 UV0 引用”的贴图文档可用（UV 网格来自场景网格，不是从贴图图像猜线）；按 **UV 岛（子网格内按网格顶点边连通的三角形分量）** 选择——同一网格内相连且无 UV 缝合的多股发丝会一起选中（如验证贴图 Hair_Back 的 5,194 三角形大岛），需拆 UV/网格或改用颜色模式/画笔；同 UV 重叠的岛取面积最小并提示；空白处不选（3px 内吸附最近岛）；拖动不累计（逐次单击）；Alt 减选为硬移除（含 AA 边缘）；改选本身不进撤销栈（与旧快速选择/套索一致），填充/画笔/渐变等编辑照常撤销；UV 岛缓存随贴图切换/重新扫描/清空失效，网格 UV 修改后需重新扫描场景；大岛首次点击约 160ms（5,194 三角形/2048²，另加约 50ms 首次构建缓存）；`自动` 模式在有 UV 网格时优先 UV 区域，想按颜色选请切“颜色”；无 UV 文档自动回退颜色；`.mpmask`/PSD 格式与设置键未变，版本元数据 `0.12.4`。
18. **v0.12.5 界面/快速选择优化限制**：UV 靶标光标仅用于 UV 区域模式（颜色模式仍为画笔圆圈）；`边缘拓补` 只作用于快速选择生成/最近一次快速选择选区（0–32px；选区被其它工具替换后调滑杆不改当前选区，只作用于下一次快速选择）；拓补为 3-4 chamfer 距离变换（近似欧氏，非精确）；加选/减选后调拓补对整份未拓补选区统一外扩；选区改选/拓补本身不进撤销栈（与旧快速选择/套索一致），填充/画笔等编辑照常撤销；`载入已有蒙版/图片` 入口已移除（`LoadMaskCopy` 底层保留，旧 PNG 用 `设为底图…`/拖入）；实时预览采用精简 UI（方案一：未迁入设置窗，开关/模式随工程 `.mpmask` 保存；旧工程 per-document 语义不变）；UV 模式工具选项隐藏颜色笔刷/容差控件（切“颜色”显示）；`边缘拓补` 值不持久化（每次打开默认 0；可随时归零）；插件无 redo（与旧版一致）；真实鼠标拖动滑杆/真实 OS 拖入未自动化（同一处理函数/入口已由探针/截图覆盖）；`.mpmask`/PSD 格式与设置键未变，版本元数据 `0.12.5`。
19. **v0.12.6 新增/修复限制**：`FillEnclosedHoles` 只填“被选区完全包围”的内部空隙（外部空隙/相邻独立岛不合并；>64px 的深孔不做 fallback，仍需点边缘/内部岛）；UV 岛选中后其内部全部填实（包括被其它重叠岛占据的区域；重叠岛仍可直接点选、取面积最小并提示）；覆盖层每次 `RebuildSelectionOverlay` 都清空并只画当前边（10Hz 蚂蚁线多一次清空，开销可忽略）；`ExpandSelection` 始终从 `_quickExpandRawFinal` 计算；颜色快速选择不做孔洞填充；本轮未重测 v0.12.5 靶标/左栏/实时预览/拖入（源码未改，旧探针已清理）；`.mpmask`/PSD 格式与设置键未变，版本元数据 `0.12.6`。
20. **v0.12.7 新增限制**：调色器整数 HSL/RGB（#RGB/#RRGGBB，不透明）；“我的色号”保存在 `EditorPrefs`（不随工程/贴图迁移，最多 60）；打开调色器延迟 `delayCall`；调色器不改撤销栈，取消恢复原色；`前景`/`背景` 按钮只切换目标（点色块/顶部 hex 开调色器）；真实 OS 拖拽图层排序与真实键盘输入、真实点击“添加色号”未能在远程会话稳定自动化（分别用同一 `HandleLayerListMouse`/调色器应用方法验证；UI 实拍见 `v0127_ui_picker.png`）；`_loadMaskSource`/`MoveSelected`/底部设置按钮已移除；`.mpmask`/PSD 格式未变，版本 `0.12.7`，新增 `MaskPainter.v012.ColorSwatches`。
21. **v0.12.8 新增限制**：滑块仅单选像素图层（分组/多选禁用；分组不透明度不参与合成）；`填充`/`不透明度` 均按 alpha 比例（相乘；无图层样式时视觉等价）；PSD 无独立 fill（导出折算进不透明度，重导入 fill=255）；`.mpmask` 写入 `fill` 与 `layerFillVersion=1`（旧工程按 255）；调色器固定 780×630 逻辑像素、色域内部 HSV（HSL/RGB 数值精确显示/输入）、色域标记为方形十字；真实键盘逐字输入/真实点击确定取消未自动化（同一输入方法/色域/色块/添加色号/滑块为真实鼠标）；真实 OS 拖拽图层排序仍以同一 `HandleLayerListMouse` 合成事件验证；`.mpmask`/PSD 兼容旧文件；版本 `0.12.8`。
22. **v0.12.9 新增限制**：棋盘格仅文档范围、屏幕固定 8px 格（pasteboard 暗色；不随缩放放大）；mode3 由棋盘格承担透明显示；混合模式仅单选像素层（分组/多选禁用、分组混合不参与合成）；GPU 直接支持 20 分离模式，6 非分离回退 CPU；重做对像素/分块捕获整层快照（占内存，受预算淘汰）；选区改选仍未纳入撤销栈；新可撤销操作清空重做栈，新建/加载/清空文档清空两栈；真实鼠标点选 `EditorGUI.Popup` 混合菜单项未自动化（同一 `SetLayerBlendModeFromMenu` 由探针验证；真实键盘撤销/重做成功）；棋盘格缩放/平移以 `_zoom/_pan` 状态实拍；算法仅用公开标准公式自行实现（W3C/Adobe PDF），无新增依赖/代码复制（LICENSE_AUDIT §19）；版本 `0.12.9`。
23. **v0.12.10 新增限制**：拖入已有工程=新增顶层独立图层（默认自由变换；Enter 确认 / Esc 取消）；菜单“添加图片…”仍为选中层底图合并；空工程拖入=新工程。格式支持 PNG/APNG、JPG/JPEG/JPE/JFIF、TGA/TARGA、BMP、GIF、WEBP、TIFF、ICO、HEIC/HEIF、AVIF、JXL（Windows WIC；WEBP/HEIC/AVIF/JXL 依赖系统 WIC 解码器/图像扩展；GIF/APNG/TIFF 多帧取首帧；16-bit→8-bit；不自动应用 EXIF Orientation；色彩表 TGA/非 Windows WIC-only 明确报错）。仍不支持 SVG、EXR/HDR、相机 RAW（除非系统 WIC RAW 解码器且扩展名列入）、非 Windows WIC-only 格式、色彩表 TGA；拖入给出明确 `未导入/格式不支持` 或 `添加图片失败：…解码失败…`。OS 级资源管理器拖拽手势未自动化（同一 `ProcessDroppedFiles` 入口 + UI 实拍）；APNG/HEIC/AVIF/JXL 无实际样本；WIC 仅调用 Windows 系统 API（LICENSE_AUDIT §20）；版本 `0.12.10`。
24. **v0.12.11 新增限制**：`打开…`/Ctrl+O 现在接受 `.mpmask/.psd/.psb`（PSD/PSB 扩展名或 8BPS 文件头 → PSD 分层导入；其他扩展仍按 `.mpmask` 失败并附具体原因）；PSD 仍仅 8-bit RGB/灰度（CMYK/Lab/索引/16/32-bit/PSB v2 明确 `PSD 解析失败`）；扁平化 PSD（0 层记录）用合并图作底图（自动/最底层作底图）或 `PSD 合成` 像素层（全部作为图层/追加）；空且无合并图 PSD 明确失败；仅空组/调整层无像素叶有合并图时兜底；调整/文字/形状/智能对象按缓存像素烘焙、组效果近似（旧限制）；OS 级 `打开…` 文件框输入未自动化（`OpenOrImportSelectedFile` + 确认窗 `DoImport` 同路径验证）；真实 PSD 确认窗截图未新增；版本 `0.12.11`。
26. **v0.12.13 限制**：PSD 仅新增 16/32-bit RGB/Grayscale → 8-bit（精度不可恢复；32-bit 无 HDR 映射）；PSB/CMYK/Lab/索引色/其他位深明确拒绝；16/32 RLE 无真实 PS 样本、32 RLE 行计数启发式、16/32 Grayscale 仅合成样本、未测 16/32 导出；剪贴不支持分组/组 alpha、GPU 回退 CPU、仅基底像素 alpha、PSD 导入仍烘焙；移动无自动选择/跳过空层；选框 Shift 不再加选；真实自动化拖拽采样稀疏（精确位移由合成路径）、真实 Shift 鼠标选框未自动化；设置未逐控件真实点击；未重跑 v0.12.12 预览 PSNR（未改预览路径）。
25. **v0.12.12 清晰度限制**：画布预览按当前缩放自适应（长边 ≥768、≤1:1 源像素、上限 4096）；预览 bounds 长边 >4096（8192 画布/大量 canvas 外像素）按 4096 降采样并在工具栏显示 `预览降采样 x.xx×（上限 4096）`；缩放 >100% 为双线性放大（同 PS，不增细节）；PSD 智能对象/文字仅用缓存像素；烘焙近似（样本 PSNR 57.91/maxDiff 30）；实时预览上限 4096 并提示，目标贴图过滤/压缩影响观感（样本无 target 未做场景实拍）；HiDPI 按 pixelsPerPoint 采样；100% 预览可达数 MP（样本 2450×2052≈5M，约 20MB 纹理+20MB 像素），缩放 100ms 防抖，CPU 合成更慢；未验证 8192²+多层 100% 性能；版本 0.12.12。

---

## 8. 结论

v0.12.0 的核心规格均已实现并通过自动化/真实输入/真实样例/PS 打开验证；v0.12.1 完成四项交互/渲染修复；v0.12.2 完成画笔卡顿/间断优化、钢笔拖拽调曲线、选贴图底图修复；v0.12.3 完成“所选贴图=默认底图层”；v0.12.4 完成“快速选择按 UV 区域选发撮”；v0.12.5 完成界面/快速选择 5 项优化；v0.12.6 修复 UV 选区内部漏空与旧选区线残留；v0.12.7 完成界面优化与质量加固；v0.12.8 完成拾色器 PS 化重做/图层滑块/按钮尺寸；v0.12.9 完成画布棋盘格/混合模式/撤销+重做；v0.12.10 修复拖拽导入并扩展多格式；v0.12.11 修复 PSD 导入入口并补扁平化兜底；v0.12.12 修复 PSD 预览清晰度；v0.12.13 完成七项功能/PSD 16·32-bit：
- v0.12.13：
- 快捷键焦点根因（editingTextField 卡住）+ 滚动方向修复；向下剪贴（CPU 合成、GPU 回退、撤销/工程/PSD、UI↳、分组/底层拒绝）；移动工具 V（图层/组）+ 变换目标；选框 Shift 等边/不加选；设置卡片排版；PSD 16/32-bit Lr16/Lr32、raw/RLE/ZIP+预测、灰度、真实 16-bit、明确失败；`V0133V` 20 + `V0133P` 13 + 真实输入/截图 + 自检 23+6 PASS；
- v0.12.12：
- 根因：PSD 解析/图层/画布全分辨率（base 逐字节一致；全分辨率合成 vs 合并图 PSNR 57.91）；预览固定 768 上限（768×643/scale 0.3135，PSNR 24.57，梯度 0.582）+ GPU 负 bbox 原点 1px 偏移（GPU/CPU max 255、RMSE 12.03）；
- 修复：预览按 displayScale×pixelsPerPoint 自适应（≥768、≤1:1、≤4096）、100ms 防抖重建、超限提示；shader 负原点 floor；实时预览 4096；`V0132V` 13 项 + 自检 23+6 PASS；231% 实拍清晰（预览 2450×2052/PSNR 99）；
- v0.12.11：
- 根因：`打开工程失败：<PSD>` 来自 `OpenProjectDialog`/`LoadProjectFile` 的 MPK1 校验（先于 PSD 解析/底图/烘焙）；PSD 导入入口不依赖底图（12345/60/fs1/123/23456/4 多状态直接导入均成功）。`打开…` 已接受 PSD/PSB 并走 PSD 导入确认窗；无底图/新建图层同样追加烘焙；
- 扁平化/无像素叶 PSD：合并图作底图或 `PSD 合成` 层；CMYK/假 PSD/坏 mpmask/空 PSD 明确失败；`V0131V` 17 项 + 自检 23+6 PASS；用户 PSD/图片资产保留；
- v0.12.10：
- 拖入=已有工程新增顶层独立图层（原层签名/像素不变、隐藏顶层=原合成逐字节一致、独立不透明度生效）；空工程拖入=新工程；菜单“添加图片…”合并行为保留；多图层保存/读取一致；
- WEBP（有损/无损）、PNG（8-bit/16-bit/调色板）、TIFF（raw/LZW/Deflate）、GIF、ICO 真实解码 + 拖入；连续拖入 WEBP/PNG/TIFF 层数 2→5 且旧层不变；转存 PNG 资源；SVG/坏 WEBP 明确报错；`V0130` 20 项 + UI 4 层实拍；自检 23+6 PASS；
- v0.12.9：
- 画布白/浅灰棋盘格（仅 OnGUI 观察；导出逐字节不变、预览/mode3 alpha 保留；实拍含缩放/平移）；图层混合模式下拉 26 项（必需 6 模式数值=CPU 参考；全 26 模式 CPU/GPU 0 失配；复制/工程保存/旧默认正常）；撤销/重做（真实 Alt+Z/Ctrl+Shift+Z/Ctrl+Y；拖动排序/像素/不透明度/填充/混合撤销重做；新操作清重做、新文档清两栈）；`V0129` 13 项 + 自检 23+6 PASS；
- v0.12.8：
- 拾色器 PS 布局：色域+色相条、新的/当前、HSL/RGB/色号、默认色板+我的色号+添加/移除；真实点击色域/色块/添加色号验证；HSL/RGB/色号/添加/持久化/取消/取色绘制探针 PASS；
- 图层：按钮 `+ 图层/+ 分组/删除/解组/复制` 58/58/44/44/44 不裁切；不透明度/填充滑块接入 CPU+GPU 合成、结构/绘制/变换撤销、`.mpmask` 保存；真实拖动 255→71（28%）画布变暗；工程读写 180/90；取色画笔 208 像素；图层拖动排序+撤销；
- 保存面板 打开… 58 / 新建 48 完整显示；`V0128` 11 项 + 自检 23+6 PASS；真实 OS 拖拽图层/键盘逐字输入未自动化（如实 §0.3）；
- v0.12.7 界面/质量加固：
- 设置移至顶部工具栏（真实点击打开设置窗并保持主窗口数据）；移除图层 `↑/↓` 与 `MoveSelected`（拖动排序用同一 `HandleLayerListMouse` 合成事件验证：3,2,1→1,3,2→撤销恢复）；PS 式调色器（HSL/RGB/Hex/色号/我的色号持久化/确定取消/前景背景实际绘制）；文案精简与修正、冗余清理；`V0127ColorLayers` 16 项 + `V0127Selection` 8 项 PASS；生产自检 23+6 PASS；真实 OS 拖拽/键盘输入未稳定自动化（如实见 §0.3）；
- v0.12.6 修复：
- 大 UV 岛内部 6 个封闭孔洞由 `FillEnclosedHoles` 填实（非零 884,794→884,917；覆盖度 880,381→880,548；孔洞 0）；孔洞中心/深孔 fallback、孔内独立岛、重叠小岛均可点选；空白不选、相邻岛仍区分；
- 覆盖层每次重建先清空且引用/尺寸变化强制重算边：小岛→大岛→+2→+4→归零→快速 1..8 档→ants tick(false) 全部 `painted==expected/stale=0/missing=0`；归零==raw；拓补+2 填充仅选区内→Undo 恢复；`V0126Probe` 15 项 PASS；真实鼠标大岛 880,548→+2 908,920 像素、单轮廓无内圈；生产自检 23+6 PASS；
- v0.12.5 界面/快速选择优化：
- UV 模式快速选择改靶标光标（四角括号+中空十字准星+UV 标签，非圆圈；颜色模式仍圆圈）；图片/PSD 说明缩短；移除“载入已有蒙版/图片”分区（保留拖入与 `LoadMaskCopy`）；实时预览精简为 3 行（开关+刷新 / 内容 / 紧凑状态，随工程保存）；新增 `边缘拓补` 0–32px（默认 0、归零）；调整时实时重算选区/蚂蚁线覆盖层/像素统计，填充/绘制使用拓补后的选区；加选/减选后统一外扩；
- 实测：UV 高发撮 97,125 → +2px 100,766 像素；UV 拓补 0→1→3→0 选区逐字节==Expand、蚂蚁线 hash 变化；+2px 填充仅选区内（含 1,119 新像素）→Undo 逐字节恢复；`V0125Probe` 8 项 PASS；真实鼠标靶标光标/点击/拓补 2px 截图与 1818×1000 缩放布局；生产自检 23+6 PASS；
- v0.12.4 UV 区域快速选择：
- 贴图有场景网格 UV0 时，快速选择单击发撮→立即按 UV 边缘选中该位置所在 UV 岛（2×2 抗锯齿、内部无漏缝、区分相邻发撮）；Shift 加选 / Alt 硬减选 / 空白不选 / 3px 吸附；无 UV 自动回退颜色快速选择（颜色模式保留原拖动行为）；
- 1_tuned_195219：50 个 UV 岛/17,694 三角形；点击 17–19ms，最大岛 160ms；相邻岛 #2/#3 选区相交=0；选区填充只改选区内像素、Alt+Z 恢复；真实鼠标单击小发撮（#7，7,059 像素）与高发撮（#43，97,125 像素）→ 蚂蚁线贴合 UV 边缘；填充前景生成白色蒙版；真实 Alt+Z 撤销；`V0124Probe` 16 项 PASS；旧自检 23+6 保持 PASS；
- 画笔快速滑动：每事件 avg 48.4ms→3.7ms（≈13×）、最坏 38.4→6.3ms；真实鼠标快速横滑 1570px 连续 0 断点（旧版 2 点/1517px 空洞）；6 档跳跃连续性 40/40（旧版 1–5/40）；增量预览 vs 全量 GPU/CPU max=1；
- 钢笔：拖锚点/重合点=拉手柄（含最后一段）、Ctrl+拖=移动、拖路径段=弯曲线段、直线段自动拉出曲线、Esc 恢复；真实鼠标锚点/最后段/重合点均验证，undo 正常、不误新增锚点；
- 选贴图底图：点击贴图列表必以所选贴图为底图（同贴图恢复/缓存强制重读/导入底图被覆盖后恢复）；A→B→A 与编辑后切回 diff=0，图层保留；真实鼠标点击验证；
- 生产自检 23+6 项保持 PASS；v0.12.2 探针（Perf/Verify/Pen2）全 PASS；真实鼠标画笔快速横滑/钢笔/贴图切换均通过；
- v0.12.3 完成“所选贴图=默认底图层”：
- 选贴图/空文档图片/`设为底图` → 默认底图层=贴图/图片（图层面板缩略图=贴图、可画/擦/变换/撤销；空白默认层复用替换）；合成/导出/实时预览不重复叠独立底图；PSD 导出底图层作普通层；
- 旧 v0.12.2 工程（底图 1_tuned_195219 + 空白图层 3）迁移为默认层 `1_tuned_195219`；旧 v0.12.1 工程保留原图层并新增默认层；保存/加载往返无独立底图段、参考重建；A/B/A 缓存编辑保留；实时预览 GPU==CPU max=0；
- 真实鼠标旧 autosave 迁移后图层面板显示贴图层、在默认底图层绘制（undo 1）与真实 `Alt+Z` 撤销（像素恢复）；`V0123Probe` 20/20 PASS；生产自检 23+6 PASS；
- v0.12.1 回归项：
- 变换过程实时渲染：画布合成预览 + 场景模型实时预览（GPU LAYER pass 逆变换采样/CPU 回退；GPU==CPU max=0；实时贴图 changedPx=13,222）；
- 图片作为选中图层底图：空层直接成为该层图像、非空层铺在下方并保留原内容在上；其它层/其它已选层不动；取消恢复、确认后一步撤销；`LoadMaskCopy` 只作用选中层；
- 多选图层/分组同时自由变换：统一包围盒缩放/旋转/移动、各层独立重采样、未选层不动、一步撤销/取消、分组展开；
- 钢笔闭合后最后/重合锚点可拖动：命中优先级重写、闭合手势可拖最后锚点、撤销/重绘正常；真实鼠标验证通过；
- v0.12.0 生产自检（23+6）保持 PASS；v0.12.1 探针 26/26 PASS。
- PS 式可变边界与画布外像素保留、图层/组/混合/不透明度；
- 纯 C# PSD 导入/导出/回导（7 个真实样例：合成 mean 0.00–1.10、SIf 0、kipfel 0.259；回导 marker/层/组保持；PS 打开与 PS 夹具验证）；
- 工程保存/另存/导出、撤销预算与警告、自动保存/恢复、设置、场景锁（含真实按键）；
- GPU 合成/变换（相对 CPU 预览/可见/导出/变换 max ≤ 1；1–8 层加速 22–138×；回退与优先级验证）；
- 硬件 HUD（真实 GPU/显存/CPU/内存；设置可关）；
- 旧功能回归（旧自检 23 项 PASS）；测试残留清理与交付包校验完成。
- 开源合规：无 GPL/AGPL、无未声明第三方代码/素材随包；第三方参考完整归属/许可文本已随包；公开包已移除含用户/第三方素材的截图与内部证据；详见 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)。

未完成/未验证项已在 §7 逐条列明（真实外部拖入、真实变换手柄、部分弹窗鼠标自动化、部分 PSD 效果逐项 PS 验证、GPU 多硬件/管线等），不构成隐性遗漏。
