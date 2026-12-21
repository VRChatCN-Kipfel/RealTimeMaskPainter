<div align="center">
  <img src="docs/assets/banner.svg" alt="RealTimeMaskPainter — Unity Editor real-time mask painter" width="100%">
</div>

# RealTimeMaskPainter · 实时蒙版绘制

<p align="center">
  <b>简体中文</b> · <a href="README_EN.md">English</a> · <a href="README_JP.md">日本語</a>
</p>

> **像在 Photoshop 里一样画蒙版，像在 Unity 里一样实时看到结果。**

**一个为 VRChat / 角色 / 贴图创作者与 Unity 工具开发者打造的 Editor-only 插件**：直接在 Unity 编辑器里画蒙版、管理 PS 式图层、做自由变换与钢笔曲线，边画边看场景模型实时效果，并可与 PSD 双向互通。**MIT 开源 · 零第三方运行时依赖 · 不改原贴图/原材质 · 不调用 Photoshop。**

![License](https://img.shields.io/badge/license-MIT-22c55e.svg)
![Unity](https://img.shields.io/badge/Unity-2022.3%20LTS%2B-111827.svg?logo=unity&logoColor=white)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20x64-0ea5e9.svg)
![Editor-only](https://img.shields.io/badge/Editor--only-yes-8b5cf6.svg)
![Runtime deps](https://img.shields.io/badge/runtime%20deps-0-ffb86b.svg)
![Version](https://img.shields.io/badge/version-v0.12.13-7c5cff.svg)
![GitHub](https://img.shields.io/badge/GitHub-VRChatCN--Kipfel%2FRealTimeMaskPainter-181717.svg?logo=github&logoColor=white)

**[详细使用指南](USER_GUIDE.md) · [更新日志](CHANGELOG.md) · [验证报告](VALIDATION_REPORT.md) · [PSD 互通报告](PSD_CODEC_REPORT.md) · [仓库规范](AGENTS.md) · [许可审核](LICENSE_AUDIT.md)**

---

## ✨ 为什么值得一试

**在 PS 里画蒙版 → 导出 PNG → 切回 Unity → 看模型效果 → 不对再回 PS** ——这是很多 VRChat 衣服、贴图、模型创作者熟悉的循环。

RealTimeMaskPainter 把这个循环搬进了 Unity 编辑器：

- 🎯 **所画即所见**：在插件画布里画，场景模型（Scene 视图）同步实时渲染；支持 `原图 + 彩色叠加 / 仅黑白蒙版 / 原图 + 半透明叠加`，不改原材质/原贴图。
- 🖼️ **选贴图 = 默认底图层**：在左侧“贴图”列表选一张贴图，它就出现在图层面板里作为默认底图层（缩略图=贴图、名称=贴图名），可直接画/擦/填充/变换/撤销；旧工程自动迁移；不再有独立底图叠加。
- 🪄 **快速选择 = 发撮一键选**：贴图带 UV 网格时，用快速选择单击某一撮头发，立即按 UV 边缘选中该位置所在 UV 区域（UV 岛），直接生成可继续填充/绘制的蒙版选区；相邻发撮可区分（Shift 加选/Alt 减选），无 UV 时自动退回颜色快速选择。
- 🎯 **UV 快速选择更好用**：UV 区域模式改为点击靶标光标（四角括号+十字准星+UV 标签，不再是大圆圈）；左栏精简（图片/PSD 说明缩短、实时预览 3 行、移除载入蒙版入口，拖入仍可用）；快速选择新增 `边缘拓补`（0–32px，默认 0，可归零），拖动时实时外扩选区并同步蚂蚁线/像素统计；UV 岛内部空隙自动补实（无漏空/内圈蚂蚁线），覆盖层每次重绘只显示当前选区边缘。
- 🎨 **PS 式调色器 + 更顺手的面板**：点击前景/背景色块打开调色器（HSL / RGB / 色号输入，默认 12 色 + “我的色号”可添加/移除并本机持久化）；`设置` 移到顶部工具栏；图层面板移除上下移箭头，统一用拖动排序；多处面板长说明已精简、文案已校正。
- 🎨 **拾色器参照 PS 重做 + 图层填充/不透明度**：调色器新增左侧色域（饱和度×明度）与竖向色相条，右侧新的/当前预览、HSL/RGB/色号输入，底部默认色板 + 我的色号；图层面板新增不透明度/填充滑块（接入 CPU/GPU 合成、撤销与 `.mpmask`，拖动实时反映画布）；图层与保存按钮尺寸修正不再裁切。
- ♟️ **透明棋盘格 + 图层混合模式 + 撤销/重做**：画布透明/半透明区域显示白/浅灰棋盘格（仅观察，不参与导出/保存/选区）；图层面板新增 26 种混合模式下拉（正常/正片叠底/滤色/叠加/变暗/变亮…），真实参与 CPU/GPU 合成；补齐重做（Ctrl+Shift+Z / Ctrl+Y，菜单/工具栏/工具条按钮），混合模式/不透明度/填充/排序/像素等均可撤销重做。
- 🖼️ **拖入图片=独立图层 + WEBP/TIFF 等多格式**：已有工程时从资源管理器拖入图片会新增顶层独立图层（不再合并/覆盖当前选中层；空工程仍以图片新建工程）；新增 Windows WIC 解码，支持 PNG/APNG、JPG、TGA、BMP、GIF、WEBP（有损/无损）、TIFF、ICO、HEIC/HEIF、AVIF、JXL 等；不支持的格式给出明确提示，非原生格式转存 PNG 资源。
- 📂 **“打开…”支持 PSD / PSD 导入不再依赖预选底图**：保存栏“打开…”/Ctrl+O 现在可直接选择 `.psd/.psb` 进入分层烘焙导入（不再误报“打开工程失败”）；PSD 追加不要求先选底图，无底图/新建图层均可；扁平化（0 图层记录）PSD 用合并合成图兜底为底图或 `PSD 合成` 图层；CMYK/空 PSD/坏文件给出明确失败原因。
- 🔍 **PSD 清晰度修复**：画布预览不再固定 768——按当前缩放以物理屏幕像素采样（长边 ≥768、≤4096，100% 及以上 1:1 源像素；缩放/窗口变化 100ms 防抖重建；超限时工具栏显示降采样倍率）；修复 GPU 合成在负 bbox 原点时的 1px 偏移（文字/边缘不再偏软）；实时预览上限 1024→4096。样本 `表情参考.psd` 预览 PSNR 24.57→99.00、GPU/CPU 最大差 255→1。
- 🆕 **v0.12.13 七项迭代**：PSD 支持 16/32-bit RGB/Grayscale（`Lr16/Lr32`、raw/RLE/ZIP+预测；转 8-bit 明示精度损失；CMYK/PSB/非法位深明确失败）；修复图层名输入框抢占焦点导致快捷键失效（Ctrl+T/Ctrl+Enter 等）；修复图层面板滚轮方向（可上下滚动，保留拖动排序/滚动条）；新增**向下剪切（剪贴蒙版）Ctrl+Alt+G**（CPU 合成、GPU 回退、撤销/工程/PSD 原生标记、↳ 标记）；新增**移动工具 V**（移动图层/移动组，Shift 轴锁）；**选框 Shift 拖拽=等像素等边正方形**（不再加选）；设置面板卡片分组排版。
- 🧱 **不只是单层蒙版**：PS 式图层、分组、不透明度、26 种混合模式、**画布外像素保留不裁切**，以及多图层/分组同时自由变换。
- 🔄 **PSD 双向互通**：纯 C# 编解码（不调用 Photoshop）；导入分组/隐藏/剪贴/调整/效果/文字缓存/智能对象缓存/蒙版，导出像素层+组+隐藏层+合并图+底图标记，并可回导验证。
- ⚡ **为 2K/4K 贴图设计**：GPU 合成（GPU 优先 / 自动 / CPU 优先，自动回退）+ CPU 参考真值；2048² 多图层合成从秒级降到毫秒级。
- 🧰 **完整工作流**：撤销预算（100 步/512 MB）、自动保存/崩溃恢复、工程 `.mpmask`、PNG/JPEG/PSD 导出、PS 式保存快捷键、场景保存锁定、硬件 HUD、两套可重跑自检。

> 目标不是"替代 Photoshop"，而是把**蒙版绘制/迭代**这一步留在引擎里，并把 PSD 作为可交换的中间格式。PSD 中的文字/形状/智能对象会按缓存像素栅格化，调整/效果会烘焙为像素；需要无损编辑请保留原始 PSD（本插件只读原件/复制副本）。详见 [已知限制](#limitations)。

---

## 🚀 核心能力

| 能力 | 你能得到什么 |
|---|---|
| **PS 式图层系统** | 多图层、分组/解组、拖拽排序、显隐、不透明度、20 种分离混合 + 6 种非分离混合（色相/饱和度/颜色/明度/较暗颜色/较亮颜色）；画布外像素**保留不裁切**并压暗显示。**v0.12.3：选贴图/图片时默认底图层=贴图/图片（图层面板可见、可直接编辑）**；PSD 导入底图/自定义独立底图仍兼容旧语义。 |
| **PSD 导入 / 导出** | 8-bit RGB/RGBA/灰度 PSD；组、隐藏层、剪贴、不透明度、混合键、蒙版；文字/形状/智能对象用缓存像素栅格化；调整/填充/效果按影响范围烘焙；导出不合并图层，带组、隐藏层、负/超画布 bounds、RLE、合并合成图与 `0x4D50` 底图标记。 |
| **图片导入** | PNG/JPG（Unity 解码）+ TGA/BMP（纯 C#）；拖入/添加/设为底图；复制到工程并按 SHA-256 去重；点贴图列表→所选贴图作为默认底图层（可编辑）；空文档/设为底图→图片作为默认底图层；已有文档→图片作用于选中图层。 |
| **自由变换** | 四角/边缩放（Shift 等比）、框外旋转（Shift 15°）、框内移动、`−90°/+90°/重置`；多图层/分组统一变换；**变换过程中画布与场景实时预览**；确认时半浮点 GPU 或 CPU 双线性重采样（alpha 预乘）。 |
| **钢笔曲线** | 贝塞尔锚点/手柄；闭合后仍可拖动最后/重合锚点；拖动锚点/重合点拉对称手柄；拖动闭合路径任意段直接弯曲线；`Ctrl` 移动锚点、`Alt` 单侧/收回手柄、`Esc` 取消；一步撤销。 |
| **快速选择（UV 区域/发撮 + 边缘拓补）** | 贴图有场景网格 UV0 时，单击发撮→立即按 UV 边缘选中所在 UV 岛（2×2 抗锯齿、区分相邻发撮；Shift 加选 / Alt 硬减选；空白不选、3px 吸附）；靶标式 UV 光标；**边缘拓补 0–32px（默认 0、可归零）**实时外扩并更新蚂蚁线/像素统计；无 UV 时自动退回颜色快速选择（同样支持拓补）；选区可填充/绘制/渐变，绘制照常撤销。 |
| **GPU 合成** | 自写 `Hidden/MaskPainterCompose`（Built-in，半浮点中间 RT、整数像素映射），覆盖画布预览、实时预览、导出、PSD 合并图与变换重采样；与 CPU 参考 **max ≤ 1**（预览/导出/变换）；1–8 层加速约 **22–138×**；不支持混合/超预算/异常自动回退 CPU。 |
| **撤销预算** | 64×64 分块写时复制（tile）；默认 **100 步 / 512 MB**；超限自动淘汰最旧；≥75%/≥95% 警告条 + `清理旧撤销`；`Alt+Z` 撤销（`Ctrl+Z` 留给 Unity 场景撤销）。 |
| **保存 / 自动保存** | `.mpmask`（MPK1 + Deflate + SHA-256、原子写 + `.bak`）；`Ctrl+S` 覆盖当前、`Ctrl+Alt+S`/`Ctrl+Shift+S` 另存为；默认 10 分钟空闲自动保存；PSD/未保存仅写恢复点（**不动原 PSD**）；下次打开底部 `恢复/忽略`。 |
| **导出与交付** | 工程 `.mpmask`、PSD、PNG（黑白蒙版/彩色图层/含底图合成/当前图层）、JPEG（4 内容 + 质量）；`导出到电脑…` 默认 Downloads；覆盖确认、默认路径、记住目录、内联反馈。 |
| **实时预览 + 硬件 HUD** | 场景模型材质副本实时预览（关闭/保存/切图自动恢复）；画布右下角常驻 `CPU · 内存 · GPU · 显存`（1 秒采样、不点击、可关闭；Windows PDH，失败显示 `—`）。 |
| **工程质量** | 两套生产自检（旧 23 项 + v0.12 6 项）；真实 PSD 样例/PS 2023 打开/回导验证、GPU↔CPU 对照与基准；[验证报告](VALIDATION_REPORT.md) 与 [许可审核](LICENSE_AUDIT.md) 公开可查。 |

---

## 🖼️ 界面速览

> 以下截图使用**本项目自绘合成测试图案**（条纹/圆环/渐变/色带），不含任何用户/第三方美术、真实 PSD 样例或本机信息；素材来源与校验见 [docs/assets/README.md](docs/assets/README.md)。

### 多图层 / 分组自由变换 · 实时预览

![多图层自由变换与实时预览](docs/assets/transform-preview.png)

*选中多个图层/分组后 `Ctrl+T`：统一包围盒、实时变换预览，画布外内容压暗保留；右侧图层可拖动排序/分组。*

### 图片作为选中图层底图

![图片作为选中图层底图](docs/assets/image-layer.png)

*给选中图层换图/加图：空层直接成为图像；已有内容时图片铺在下方、原内容保留在上层；仅该层变化，其它图层不动。*

### 钢笔闭合锚点 · 拖拽调曲线

![钢笔曲线编辑](docs/assets/pen-curve.png)

*闭合后仍可编辑任意锚点/手柄；拖动锚点或重合点拉出对称手柄，拖动段弯曲线；撤销/取消完整。*

---

## ⚡ 三步开始

**环境**：Unity **2022.3 LTS+**（已验证 2022.3.22f1）、Windows 10 x64、Built-in 渲染管线 + Linear；Editor-only，不进运行时包。

```bash
git clone https://github.com/VRChatCN-Kipfel/RealTimeMaskPainter.git
# 或 GitHub 页面 Code → Download ZIP
```

1. **安装**：把仓库的 `Editor/` 整个目录复制到你的 Unity 工程 `Assets/Editor/RealTimeMaskPainter/`（仓库已含 `.meta`，便于升级）；若从维护者处获得 `RealTimeMaskPainter_vX.Y.Z.unitypackage`，也可直接导入。
2. **打开**：菜单 `实时蒙版绘制/打开面板`。
3. **开始画**：左侧选贴图（或 `新建空白文档` / `添加图片…` / `添加 PSD…`）→ 中间画布绘制 → 右侧图层/颜色/混合；底部固定 `保存/导出`；底部右侧常驻硬件 HUD。

**先跑自检**（不改材质/场景）：

- `实时蒙版绘制/自检（不改材质）` — 旧 23 项（画笔/颜色/线段/图层/保存/魔棒/选区/钢笔/填充/AA/清理）。
- `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）` — 6 项（默认参数、26 混合键、PSD 往返、GPU 合成/变换 vs CPU、HUD）。

> 维护者发布 `unitypackage`/`zip` Release 前，以源码安装为准；发布/打包需按 [AGENTS.md](AGENTS.md) 取得仓库主人确认。

---

## ⌨️ 常用快捷键

| 操作 | 快捷键 |
|---|---|
| 保存当前文件（无当前文件时按默认格式/另存为） | `Ctrl+S` |
| 另存为（工程 / PSD / PNG / JPEG） | `Ctrl+Alt+S`、`Ctrl+Shift+S` |
| 打开工程 | `Ctrl+O` |
| 撤销（插件撤销栈；无重做） | `Alt+Z` 或菜单 `实时蒙版绘制/撤销`；`Ctrl+Z` 是 Unity 场景撤销 |
| 自由变换 / 确认 / 取消 | `Ctrl+T`；`Enter` 确认、`Esc` 取消（`Ctrl+Enter` 钢笔路径转选区） |
| 适应窗口 / 100% | `Ctrl+0` / `Ctrl+1` |
| 平移 / 缩放 | `空格+左键` 或中键拖动；滚轮；`-`/`=` |
| 工具 | 画笔 `B`、橡皮 `E`、快速选择 `Q`、套索 `L`、选框 `M`、魔棒 `W`、钢笔 `P`、渐变 `G`、吸管 `I`；`U` UV 网格 |
| 笔刷大小 / 复制图层 / 颜色 | `[` `]`；`Ctrl+J`；`X` 前景背景交换、`D` 默认 |

完整操作、图层/选区/魔棒/快速选择/钢笔/渐变/吸管/调色板/保存与自动保存细节见 **[USER_GUIDE.md](USER_GUIDE.md)**。

---

## 🧪 质量、验证与"不吹不黑"

**已验证（本机 + 自动化）**

| 项目 | 结果 |
|---|---|
| 生产自检 | 旧 `自检（不改材质）` **23 项 PASS**；`自检 v0.12（PSD/GPU/HUD/混合）` **6/6 PASS** |
| 版本回归 | v0.12.2：`V0122PerfProbe` / `V0122VerifyProbe` / `V0122Pen2Probe` / `V0122BreakProbe` PASS + 真实鼠标快速横滑/拖锚点/拖段/重合点/切图验证（探针已从仓库清理） |
| PSD 样例 | 7 个真实样例（含 4096²、124 层、54 调整、19 组）：导入重合成 vs PSD 合并图 **mean 0.00–1.10 / 255**；导出→回导 changedPixels=0；PS 2023 (24.5.0) 打开与 PS 生成调整层夹具验证通过（非全部效果逐项 PS 验证，见限制） |
| GPU vs CPU | 画布预览 / 可见合成 / 彩色/灰度导出 / 变换重采样 **max ≤ 1**；20 种混合叠加压力用例 max ≤ 3；1–8 层加速 22–138×（RX 6900 XT / D3D11） |
| 真实输入 | 真实鼠标绘画/撤销；真实 `Ctrl+S`/`Ctrl+Alt+S`/`Ctrl+Shift+S`/`Alt+Z`；场景保存锁定真实验证；PSD 导入确认窗/设置窗/导出窗实拍 |
| 清理与安全 | 测试残留/探针/EditorPrefs 清理；场景未保存；用户 PSD 未动；敏感扫描真实命中 0；无 GPL/AGPL |

**未验证 / 有边界**（详见 [VALIDATION_REPORT.md](VALIDATION_REPORT.md) 与 [PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md)）：

<a id="limitations"></a>

- URP/HDRP、NVIDIA/Intel、macOS/Linux、移动端未测；GPU 仅 AMD RX 6900 XT / D3D11 / Built-in 实测（异常自动回退 CPU；可用「CPU 优先」强制）。
- 外部文件拖入依赖 Unity 的 `DragAndDrop`；Unity 以管理员运行而资源管理器非管理员时 Windows UIPI 可能阻止外部拖入——请用左栏 `添加图片…/添加 PSD…` 按钮。
- 真实鼠标点击 utility 弹窗按钮自动化不稳定；变换手柄真实拖拽未自动化（数学/预览/确认/撤销/GPU-CPU 对照已覆盖）。
- PSD 不是无损分层编辑器：文字/形状/智能对象栅格化；调整/效果近似烘焙；PatternOverlay/Bevel/Satin 等不支持；PSB/16-bit/CMYK 等拒绝；PS 重存会丢底图标记；导出仅像素层+组。
- 无重做；撤销到保存点不自动清除"未保存"；HUD 的 GPU/显存依赖 Windows PDH（RDP/VM 显示 `—`）；自动保存未真实等待 10 分钟（强制触发验证）。

---

## 🧭 适合谁

- **VRChat 服饰/贴图/模型创作者**：在 Unity 里直接画遮罩、调图层、看模型效果，减少 PS ↔ Unity 来回。
- **Unity 美术 / 独立开发者**：需要一个 PS 式、可脚本化（MIT 源码）、不引入运行时依赖的贴图蒙版工具。
- **PSD 工作流用户**：已有 PSD 分层素材，想在 Unity 里继续编辑/变换/合并预览；或需要把 Unity 里的图层导出成 PSD 交给美术继续处理。
- **工具开发者/贡献者**：插件结构清晰（编辑器模块 + 纯 C# PSD codec + GPU shader + Windows HUD 采样器），可扩展、可审计。

---

## 🏗️ 技术一览

- **Editor-only C# (Unity 2022.3 LTS / C# 9 / .NET Standard 2.1)**；命名空间 `Yuwanovo.MaskPainter`（PSD：`Yuwanovo.MaskPainter.Psd`；HUD：`RealTimeMaskPainter.Hardware`）。
- **`Editor/`**：43 个代码文件 + `Editor/LICENSE.md` + `Editor/THIRD_PARTY_NOTICES.md` + `.meta`（含 `Psd/` 11 文件、`Shaders/MaskPainterCompose.shader`、两套自检、HUD 采样器）。
- **`Editor/Psd/`**：原创纯 C# PSD 编解码/Rasterizer/调整/效果（约 7.1k 行，零第三方运行时依赖）。
- **GPU**：`MaskGpuCompositor` + `Hidden/MaskPainterCompose`（4 pass：BASE/LAYER/COPY/TRANSFORM；`ARGBHalf` 中间 RT + 单次量化；层贴图按 `(id,version,ref,bounds)` 缓存；>2 GB 贴图预算回退 CPU）。
- **HUD**：`HardwareSampler`（Windows PDH `\GPU Engine(*)\Utilization Percentage` 的 3D+High Priority 3D、`\GPU Adapter Memory(*)\Dedicated Usage`、`K32GetProcessMemoryInfo`、DXGI 显卡名；后台线程 + 25 ms 超时 + 缓存；无网络/无外部进程）。
- **验证**：两套生产自检；开发期 9 个探针（Core/Project/Image/Undo/Flow/GPU/PSD/PSD-Ext/Dialog）与 v0.12.1/v0.12.2 回归探针（交付前清理）；PS 2023 仅用于测试夹具/打开验证，运行时不调用 Photoshop。
- **文档索引**：[USER_GUIDE.md](USER_GUIDE.md)（完整使用）、[VALIDATION_REPORT.md](VALIDATION_REPORT.md)、[PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md)、[OPTIMIZATION_ROUNDS.md](OPTIMIZATION_ROUNDS.md)、[CHANGELOG.md](CHANGELOG.md)、[LICENSE_AUDIT.md](LICENSE_AUDIT.md)、[PUBLISHING_CHECKLIST.md](PUBLISHING_CHECKLIST.md)、[AGENTS.md](AGENTS.md)、[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)、[NOTICE](NOTICE)、[LICENSE](LICENSE)。

---

## 🤝 贡献与仓库规范

- 欢迎 Issue / PR：提交前请阅读 **[AGENTS.md](AGENTS.md)**——它要求**每轮操作先验证 git 变更与远端状态（issue/PR/是否落后/ahead/tag/Release）**，并定义项目结构、开发/验证流程、许可/隐私红线与发布流程。
- **提交（commit/push）可按需进行**；**打 tag、移动/删除 tag、创建或更新 Release 必须取得仓库主人确认**。
- 禁止引入 GPL/AGPL 或未授权素材/代码；第三方参考须更新 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) 与 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)。
- 不允许把真实 PSD/贴图/模型样例、用户素材截图、本机路径/用户名/凭据/联系方式带入仓库；截图仅可用自绘合成测试素材（见 [docs/assets/README.md](docs/assets/README.md)）。
- 本项目遵守 **VRChatCN-Kipfel** 社区约定：不包含、不分发任何 VRChat 模型/贴图文件；尊重 Kipfel 等创作者的原始用户协议。

---

## ⚖️ 许可与致谢

- **本项目**：**MIT License**（[LICENSE](LICENSE)）；欢迎使用、修改、分发与商用，保留版权与许可声明即可。
- **第三方参考**（仅格式/字段/算法行为参考，**未复制源码、不随包分发、无运行时依赖**）：psd-tools（MIT）、ag-psd（MIT）、Paint.NET PSD Plugin（MIT + 部分 BSD-3-Clause）、PhotoCraft（MIT OR Apache-2.0）、Adobe PSD 公开规范。完整版权与许可文本见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) 与 [NOTICE](NOTICE)。
- **文档素材**：`docs/assets/` 全部为本项目自绘 SVG/自拍合成测试图（见 [docs/assets/README.md](docs/assets/README.md)）；不含真实 PSD/贴图/模型样例或截图。
- **商标与免责**：Adobe、Photoshop、PSD 是 Adobe Inc. 的商标；Unity 是 Unity Technologies 的商标；VRChat 是 VRChat Inc. 的商标；Paint.NET、PhotoCraft 等归其各自权利人。本项目为社区独立开源工具，**与上述公司/项目无关联、未获其赞助或背书**。软件按 "AS IS" 提供；重要 PSD 请保留原件并备份。
- **社区**：由 [VRChatCN-Kipfel](https://github.com/VRChatCN-Kipfel) 社区维护的开源工具之一。感谢所有创作者与开源作者。

---

## English (short)

**RealTimeMaskPainter** is an MIT-licensed, Editor-only Unity plugin for painting texture masks in-engine. It brings a Photoshop-style workflow to Unity: layered masks with off-canvas pixels preserved, groups, opacity and 26 blend modes; pure-C# PSD import/export (no Photoshop required at runtime); PNG/JPG/TGA/BMP import; multi-layer free transform with live preview; Bézier pen curve editing; GPU compositing with CPU fallback (max diff ≤ 1/255); a 100-step / 512 MB tile-based undo budget; `.mpmask` projects, PNG/JPEG/PSD export, autosave & crash recovery; and a always-on hardware HUD (CPU / memory / GPU / VRAM). Verified on Unity 2022.3.22f1 / Windows 10 x64 / Built-in / Linear; no third-party runtime dependencies; no GPL/AGPL. See [USER_GUIDE.md](USER_GUIDE.md), [VALIDATION_REPORT.md](VALIDATION_REPORT.md), [PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md), and [AGENTS.md](AGENTS.md) for repository rules. PSD layers are rasterized/baked as documented; keep original PSDs for lossless editing.

Full English README: [README_EN.md](README_EN.md) · 日本語版: [README_JP.md](README_JP.md)

<div align="center">

**用代码为 Kipfel 猫猫与更多创作者搭建更好的工具 🐾**

`MIT · Unity 2022.3 LTS+ · Editor-only · Zero runtime deps · Made with care`

</div>

<p align="center">
  <b>简体中文</b> · <a href="README_EN.md">English</a> · <a href="README_JP.md">日本語</a>
</p>
