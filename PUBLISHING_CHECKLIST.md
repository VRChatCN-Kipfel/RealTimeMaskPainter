# 开源发布检查清单（GitHub / Release）— RealTimeMaskPainter v0.12.2

> 配套 [LICENSE_AUDIT.md](LICENSE_AUDIT.md) / [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。发布前逐项勾选；**本机 `work/`、Unity 工程素材、真实 PSD/贴图/模型、含其内容的截图一律不进公开仓库**。

## 1. 建议的公开仓库结构

```
RealTimeMaskPainter/
├─ LICENSE                       # MIT 全文（必需，GitHub 据此识别）
├─ NOTICE                        # 项目 + 第三方归属摘要
├─ THIRD_PARTY_NOTICES.md        # 完整第三方版权/许可文本（含 MIT/BSD-3/双许可说明/商标）
├─ LICENSE_AUDIT.md              # 本次审核报告
├─ PUBLISHING_CHECKLIST.md       # 本清单
├─ AGENTS.md                     # 仓库/自动化代理规范（每轮远端状态验证、结构、开发/验证、许可与发布红线）
├─ README.md                     # 项目主页/营销速览（亮点、截图、3 步开始、质量、贡献、许可）
├─ README_EN.md                  # English README（与 README.md/README_JP.md 互跳）
├─ README_JP.md                  # 日本語 README（与 README.md/README_EN.md 互跳）
├─ USER_GUIDE.md                 # 详细使用指南（原 README 全文）
├─ CHANGELOG.md / VALIDATION_REPORT.md / OPTIMIZATION_ROUNDS.md / PSD_CODEC_REPORT.md
├─ docs/assets/                  # 自绘文档素材（banner.svg + 3 张自验合成测试图 + README）；禁止用户/第三方素材/真实样例
├─ Editor/                       # 插件源码（含 Psd/、Shaders/、LICENSE.md、THIRD_PARTY_NOTICES.md）
└─ .gitignore
```

- 不要提交：`work/`、`research/`（psd-tools、Unity PsdImporter、ag-psd 参考副本）、`work/psd_codec/psd_samples/`、PS 夹具、`v012_test/`、`MaskPainterProjects/`、`Library/`、`Temp/`、`Logs/`、`obj/`、用户 Unity 工程 `Assets/`、真实 PSD/贴图/模型、含此类内容的验证截图、内部历史归档（含本机路径/素材名）、内部证据清单。
- 源码文件可保留 `.meta`（若作为 Unity 插件源码分发，保留 GUID 更利于升级）；至少包含 `Editor/` 全部 43 个代码文件 + `LICENSE.md` + `THIRD_PARTY_NOTICES.md`。

## 2. `.gitignore` 模板（放在仓库根）

```gitignore
# Unity project / generated
[Ll]ibrary/
[Tt]emp/
[Oo]bj/
[Bb]uild/
[Bb]uilds/
[Ll]ogs/
[Uu]ser[Ss]ettings/
*.csproj
*.sln
*.user
*.pidb
*.booproj
*.svd
*.pdb
*.mdb
*.opendb
*.VC.db

# Plugin runtime outputs / user projects
MaskPainterProjects/
Assets/MaskPainter/
Screenshots/

# Author internal workspace / evidence / reference copies / test samples
work/
research/
psd_samples/
v012_test/
tmp_ps/
*.psd
*.psb
*.psd.bak
*.mpmask
*.mpmask.bak

# Never commit real/third-party assets or screenshots containing them
*.png
*.jpg
*.jpeg
*.tga
*.bmp
*.tif
*.tiff
*.exr
*.fbx
*.glb
*.gltf
*.blend
# 如需提交自制截图/图标，请显式取消忽略（!screenshots/xxx.png）并逐张确认权利
```

> 注意：`.gitignore` 中的 `*.psd`/`*.png` 等通配为保守策略；若仓库需要自制测试图/图标，使用 `!path/to/owned-asset.ext` 精确放行，并在 `THIRD_PARTY_NOTICES.md`/`LICENSE_AUDIT.md` 记录来源。

## 3. 发布前检查（命令）

- [ ] `git status --short` 与 `git ls-files` 人工复核，确认无 `work/`、无 `.psd/.psb`、无真实素材/截图、无个人工程文件名、无本机绝对路径。
- [ ] 本机隐私扫描（排除 `.git`）应为空：`grep -RInE "[A-Za-z]:[\\\\/]|/Users/|/home/|<本机用户名>|<本机主机名>|<个人工程文件名>" .`（按本机实际情况替换 `<...>` 占位符；不要把真实值写进仓库）。
- [ ] `grep -RInE "GPL|AGPL|Copyright \(c\) 20(0[0-9]|1[0-9]|2[0-5])" Editor/` 仅应命中 `THIRD_PARTY_NOTICES.md`/归属注释；无第三方源码头。
- [ ] `git ls-files | grep -iE "\.(dll|so|dylib|exe|py|psd|psb|png|jpg|jpeg|tga|bmp|ttf|otf)$"` 应仅包含明确自制的测试/截图（当前公开包：无）。
- [ ] 根目录存在 `LICENSE`（MIT 全文）、`NOTICE`、`THIRD_PARTY_NOTICES.md`（含 psd-tools/ag-psd/PsdPlugin MIT+BSD-3/PhotoCraft MIT OR Apache-2.0 全文与版权、Unity Companion 说明、商标声明）。
- [ ] 根目录存在 `AGENTS.md`（要求每轮验证远端 issue/PR/落后/Release 状态，并定义项目结构、开发/测试规范、许可/隐私红线与发布流程）；Release zip 根目录同样包含。
- [ ] 已确认发布授权：**打 tag / 创建或更新 Release 前已取得仓库所有者（主）明确确认**；未获确认时只提交/推送代码，不动 tag/Release。已存在 tag/Release 如为授权前创建，已向主人说明并请其确认保留/撤销。
- [ ] `docs/assets/` 素材仅自绘/自制并逐张核验（无用户/第三方美术、无本机路径/用户名/真实样例名、PNG 无 tEXt/EXIF 等元数据）；`docs/assets/README.md` 记录来源/权利/SHA；`.gitignore` 仅放行 `docs/assets/*.png`；`banner.svg` 为自写 SVG（无外链图片/字体）。
- [ ] README 为营销落地页（banner/徽章/亮点/截图/3 步开始/质量/限制/贡献/许可）且相对链接/锚点有效；详细使用说明保留在 `USER_GUIDE.md`；不宣称不存在/未确认的 Release 或特性。
- [ ] 三语 README（`README.md` / `README_EN.md` / `README_JP.md`）内容同步且顶部+底部互相跳转（简体中文 ↔ English ↔ 日本語）；页内引用锚点有效（如 `#limitations`）；`USER_GUIDE.md`/`docs/assets/README.md` 语言入口一致。
- [ ] unitypackage / zip 内包含 `LICENSE.md`/`THIRD_PARTY_NOTICES.md`（当前包已内置）；重新导出后核对包内 `pathname`。
- [ ] 无 GPL/AGPL 文件/依赖；未从 ImageMagick/GIMP 等 GPL 项目复制代码。
- [ ] 真实 PSD/贴图/模型样例未被复制进仓库或截图；如保留样例名，已声明版权与未分发。
- [ ] 商标声明存在（Adobe/Photoshop/PSD、Unity、Paint.NET、PhotoCraft 等）；未使用其 Logo/图标。
- [ ] 提交信息/作者邮箱不含隐私；本机路径/用户名已脱敏。
- [ ] Release 附件：`RealTimeMaskPainter_v0.12.2.unitypackage`、`RealTimeMaskPainter_v0.12.2.zip`、`SHA256SUMS.txt`；资产生成方式/自检说明在 README。
- [ ] 可选：`CONTRIBUTING.md` 要求原创/兼容 MIT、不接受 GPL 代码与未授权素材；`SECURITY.md`；Issue/PR 模板；DCO/CLA；CI 许可证扫描（`reuse`/`licensee`/`scancode` 或 GitHub Dependency Review）。
- [ ] 可选：GitHub Release 说明链接 `LICENSE_AUDIT.md`、`THIRD_PARTY_NOTICES.md`；开启 GitHub 的 License 识别（根 `LICENSE`）。

## 4. 后续维护规则

1. 引入任何第三方代码/素材/依赖前：确认许可证（优先 MIT/BSD/Apache-2.0；禁止 GPL/AGPL 进 MIT 项目）、记录来源/版本/版权与用途、更新 `THIRD_PARTY_NOTICES.md` 并附完整许可文本；代码复制需保留文件头归属与变更声明（Apache 另需 NOTICE）。
2. 新增参考项目（即使未复制代码）：更新 `THIRD_PARTY_NOTICES.md` 与 `LICENSE_AUDIT.md`。
3. 每次发布重新执行本清单与 `LICENSE_AUDIT.md` 审核；版本号/日期更新。
4. 权利人来函/归属更正：及时响应并在下一版记录。

*Last updated: 2026-12-19 (v0.12.2).*
