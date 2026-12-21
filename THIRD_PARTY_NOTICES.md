# Third-Party Notices / 第三方声明 — RealTimeMaskPainter v0.12.13

本文件随插件源码与 unitypackage 一并分发（`Editor/THIRD_PARTY_NOTICES.md`）。  
This file is distributed with the plugin source and the unitypackage (`Editor/THIRD_PARTY_NOTICES.md`).

**Summary / 摘要**

- 本插件（`Editor/` 下全部源码、`Shaders/`、`HardwareSampler.cs`、`Psd/*.cs`）为原创实现，**运行时不依赖任何第三方库**（仅 Unity Editor API、.NET Standard 2.1 `System.*`、Windows 系统 DLL 的 P/Invoke）。**不包含 GPL/AGPL 代码，不包含第三方二进制、图片、字体或 PSD 样例。**
- 开发期参考了下列 **MIT / BSD / MIT OR Apache-2.0** 开源项目的格式文档、字段语义与算法行为；**未复制其源码，也未随包分发其代码或测试素材**。为合规与可追溯，以下保留完整版权与许可文本。
- 测试使用的真实 PSD/贴图/模型素材**不随包分发**；样例文件名仅用于说明验证覆盖，版权归各自作者所有。
- 详见 [LICENSE_AUDIT.md](LICENSE_AUDIT.md)（开源许可证审核报告）与 [PUBLISHING_CHECKLIST.md](PUBLISHING_CHECKLIST.md)（GitHub 发布检查清单）。

---

## 1. 本项目许可 / Project License

**RealTimeMaskPainter** — MIT License，Copyright (c) 2026 RealTimeMaskPainter contributors。完整文本见 [LICENSE](LICENSE)（包内 `Editor/LICENSE.md`）。

## 2. PSD 编解码（`Editor/Psd/*.cs`）与选区抗锯齿 / PSD codec & selection AA

`Editor/Psd/*.cs` 为原创纯 C# 实现（11 文件约 7.1k 行；无运行时第三方依赖）。开发期参考了以下项目与公开规范（**只读参考，未拷贝源码**）：

### 2.1 psd-tools — MIT

- Project: https://github.com/psd-tools/psd-tools （开发期使用 1.28.0）
- Reference used: 二进制结构/字段语义（layer records、tagged blocks、descriptor、adjustment blocks、effects 行为、合并图 un-matte、blend 公式等）；算法在 C# 中重新实现。
- Files informed: `PsdAdjustments.cs`、`PsdEffects.cs`、`PsdBlend.cs`、`PsdReader.cs`、`PsdRasterizer.cs`、`PsdWriter.cs`。
- 说明：psd-tools 源码与依赖（NumPy/SciPy/Pillow/aggdraw 等）仅用于开发期安装与独立验证，**不随插件分发**。

```
The MIT License (MIT)

Copyright (c) 2019 Kota Yamaguchi

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

> psd-tools 1.28.0 包元数据作者：Mikhail Korobov、Kota Yamaguchi；许可证文件版权行为 `Copyright (c) 2019 Kota Yamaguchi`（以该版本 LICENSE 为准）。

### 2.2 ag-psd — MIT

- Project: https://github.com/Agamnentzar/ag-psd
- Reference used: 仅文档/README 中的字段语义与导出规则（layer records、groups、adjustment/fill descriptors、effects descriptors、`luni` 等）；**未使用其源码**。
- ag-psd 的输出/许可附注：其仓库中的图片/笔刷文件不在 MIT 覆盖范围；`src/psdReader.ts` 的 CMYK→RGB 系数来自 pdf.js（Apache-2.0）。**本插件未复制/使用这些图片、笔刷或 pdf.js 代码，且 PSD 编解码不支持 CMYK**，因此不包含 Apache-2.0 代码；如未来引入需另行遵守 Apache-2.0。

```
The MIT License (MIT)

Copyright (c) 2016 Agamnentzar

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### 2.3 Paint.NET PSD Plugin / PhotoshopFile（PsdPlugin）— MIT + BSD-3-Clause（部分）

- Project: https://github.com/PsdPlugin/PsdPlugin （历史地址 http://psdplugin.codeplex.com/）
- Local reference: `com.unity.2d.psdimporter` 包中内嵌的只读副本（开发期参考）。
- Reference used: 仅字段布局、tagged block padding、PackBits RLE 行布局与行为观察；**未复制其 C# 源码**。
- 注意：该代码在 Unity 包中内嵌；Unity 的 `com.unity.2d.psdimporter` 整体受 **Unity Companion License** 约束（https://unity3d.com/legal/licenses/unity_companion_license）。我们没有复制/分发该 Unity 包或其代码，仅将其中 MIT/BSD 的 PsdPlugin 作为格式参考；下面保留 PsdPlugin 的 MIT 与 BSD-3-Clause 归属（若未来复用任何代码，需完整遵守两者）。

```
Photoshop PSD FileType Plugin for Paint.NET
http://psdplugin.codeplex.com/

Copyright (c) 2006-2007 Frank Blumenberg
Copyright (c) 2010-2016 Tao Yue

MIT License: http://www.opensource.org/licenses/mit-license.php

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

Portions of the software have been adapted from Yet Another PSD Parser:
  http://www.codeproject.com/KB/graphics/PSDParser.aspx
These portions are provided under the BSD License (BSD-3-Clause).
```

```
BSD 3-Clause License (portions from Yet Another PSD Parser)

Copyright (c) 2006, Jonas Beckeman
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

    * Redistributions of source code must retain the above copyright
      notice, this list of conditions and the following disclaimer.
    * Redistributions in binary form must reproduce the above copyright
      notice, this list of conditions and the following disclaimer in the
      documentation and/or other materials provided with the distribution.
    * Neither the name of Jonas Beckeman nor the names of its contributors
      may be used to endorse or promote products derived from this software
      without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY JONAS BECKEMAN AND CONTRIBUTORS ``AS IS'' AND ANY
EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL JONAS BECKEMAN AND CONTRIBUTORS BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND
ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

### 2.4 PhotoCraft（storytold/photocraft）— MIT OR Apache-2.0（双许可）

- Project: https://github.com/storytold/photocraft （开发期查阅 tag `v0.24.2`）
- Reference used:
  - PSD 调整块布局（`crates/io/src/adjust_map.rs`：`mixr`/`curv`/`hue2`/`levl`/`blnc`/`expA` 等字段偏移）仅作格式交叉核对；
  - 选区魔棒/快速选择**边界抗锯齿思路**（`Editor/MaskSelection.cs` 注释引用；实现为原创：只向选区外侧 1px 加覆盖度渐变，不改内侧）。
- **未复制其源码**。该仓库为 **MIT OR Apache-2.0 双许可**，GitHub API 元数据默认显示 Apache-2.0；我们按 MIT 选项保留归属与许可文本（含完整 MIT 文本）。若未来复制其代码，需同时遵守所选许可（Apache-2.0 需保留 NOTICE/变更声明；本项目当前未使用 Apache-2.0 代码）。
- 注意：PhotoCraft 项目/商标归其作者所有；本项目与其无关联、未获其背书。

```
MIT License

Copyright (c) 2026 ArtCraft Team and the PhotoCraft contributors

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

### 2.5 Adobe Photoshop File Formats Specification（公开规范）

- https://www.adobe.com/devnet-apps/photoshop/fileformatashtml/
- 用于 header、color mode、image resources、layer/mask info、channel compression、descriptor 等格式；**规范文本本身未随包分发**，仅使用其中的公开格式事实。
- “Adobe”“Photoshop”“PSD” 是 Adobe Inc. 的商标；本项目与 Adobe 无关联、未获其背书。

## 3. HUD 硬件采样器（`Editor/HardwareSampler.cs`）

- 原创纯 C# 实现（约 81 KB；`RealTimeMaskPainter.Hardware` 命名空间），**无第三方代码、无外部库依赖**。
- 仅 P/Invoke Windows 系统 DLL：`pdh.dll`（PDH 计数器：GPU 利用率/显存、系统 CPU）、`kernel32.dll`（`GetSystemTimes`、`K32GetProcessMemoryInfo`）、`dxgi.dll`（可选，仅显卡名称显示）。非 Windows 自动 N/A。
- 计数器路径/语义参考 Microsoft 公开的 PDH、GPU Engine/Adapter Memory 与任务管理器口径；未复制第三方代码。测试用的 `typeperf` 为 Windows 自带工具（仅开发期对照，不随包分发）。

## 4. 测试/验证工具（均不随包分发、非运行时依赖）

| 工具/素材 | 许可/性质 | 用途 | 是否随包分发 |
|---|---|---|---|
| psd-tools 1.28（+ NumPy BSD-3、SciPy BSD-3、Pillow HPND、aggdraw） | MIT / 各自许可 | 独立校验导出/导入 PSD、合并图/像素对照 | 否 |
| Adobe Photoshop 2023 24.5.0（COM） | 商业软件（用户自装） | 生成调整/效果夹具、打开验证导出 PSD | 否 |
| Unity 2022.3.22f1 / Unity MCP 桥 | Unity 许可 / 开发工具 | 编译、编辑器内验证 | 否 |
| 真实 PSD 样例（如 `paizi1`、`Nemu_Neko_sailor_Tex`、`qigai`、`hc_src`、`SIf_*`、`kipfel_outfit02`、`sw12` 等） | 版权归各自作者；仅本机测试 | 导入/导出/合成对照 | **否**（仅文件名出现在验证文档中；未分发内容） |
| 用户工程贴图/模型/PSD（含 `用户已打开文档` 等） | 用户/原作者所有 | 功能测试 | **否**（未复制进包；验证截图亦不随公开包分发） |
| 自制测试图（`test_image_*` 等） | 本项目自制 | 图片/变换测试 | 否（开发期临时文件） |

> 真实样例与用户素材仅在本机只读/复制副本测试；**交付包与 unitypackage 内没有任何 `.psd`、图片、模型、测试夹具或参考源码**。公开截图请使用自制素材重新拍摄；本包不含含第三方/用户素材的验证截图。

## 5. 旧版（v0.11.2 及更早）

- 旧版代码同样为原创 MIT 实现；历史文档与验证记录作为内部归档保存，不随公开包分发（旧文档中可能提及本机工程/素材名）。旧版未新增第三方运行时依赖。

## 6. 商标与免责声明 / Trademarks & Disclaimer

- Adobe、Photoshop、PSD 是 Adobe Inc. 的商标；Unity 是 Unity Technologies 的商标；Paint.NET、PhotoCraft 等名称归其各自权利人。本项目与上述公司/项目**无关联、未获其赞助或背书**。
- 本软件按“AS IS”提供，不附带任何明示或暗示担保；详见 MIT 许可文本。PSD 解析/烘焙为近似实现，重要文件请保留原件并备份。

## 7. 合规联系 / Compliance

若您是权利人或发现归属/许可遗漏，请通过项目仓库 Issue 联系；我们会在下一版本更正并保留更新记录。本文件最后更新：2026-12-20（v0.12.0 开源合规审核后；v0.12.1/v0.12.2/v0.12.3/v0.12.4/v0.12.5/v0.12.6/v0.12.7/v0.12.8/v0.12.9/v0.12.10/v0.12.11/v0.12.12/v0.12.13 未新增第三方代码/素材，声明内容不变，仅版本号同步）。

*Last updated: 2026-12-20 (after v0.12.0 open-source license audit; v0.12.1/v0.12.2/v0.12.3/v0.12.4/v0.12.5/v0.12.6/v0.12.7/v0.12.8/v0.12.9/v0.12.10/v0.12.11 add no third-party code/assets — version label only).*
