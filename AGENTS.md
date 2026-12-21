# AGENTS.md — RealTimeMaskPainter 仓库规范（面向自动化代理与贡献者）

本文件约束在本仓库（`VRChatCN-Kipfel/RealTimeMaskPainter`）内工作的人员与自动化代理。**每一轮操作开始与结束前，都必须先验证当前 git 变更与远端状态（issue、PR、是否落后/领先、标签/Release 等），再按本项目的结构、开发、验证、合规与发布规范执行。**

- 默认分支：`main`；默认远程：`origin`（`https://github.com/VRChatCN-Kipfel/RealTimeMaskPainter.git`）。
- 当前最新发布见 `CHANGELOG.md` 顶部与 GitHub Releases/tags（本仓库 v0.12.x 系列）。
- 许可：**MIT**；第三方声明见 `THIRD_PARTY_NOTICES.md` 与 `NOTICE`；合规审核见 `LICENSE_AUDIT.md`。

---

## 1. 每轮必做：远端状态验证（强制）

任何修改、提交、推送、发布前，先执行并记录以下检查（必须全部核对，不得假设）：

```bash
git fetch --prune --tags
git status -sb                                   # 期望：## main...origin/main，无 behind/ahead 标记
git status --porcelain                           # 当前未提交变更（开始时应为空或仅本轮预期改动；结束前必须清理或提交）
git diff --stat                                  # 本轮工作区改动概览
git diff --cached --stat                         # 暂存区改动概览
git log --oneline HEAD..origin/main              # 必须为空；若非空 = 落后，先同步
git log --oneline origin/main..HEAD              # 若非空 = 有本地提交未推送，先确认并推送
git rev-parse --abbrev-ref --symbolic-full-name @{u}   # 必须为 origin/main
git remote -v                                    # origin 必须指向 VRChatCN-Kipfel/RealTimeMaskPainter
gh auth status                                   # 必须为 TsumireNyaOfficial，Active
gh repo view VRChatCN-Kipfel/RealTimeMaskPainter --json nameWithOwner,visibility,defaultBranchRef,url,licenseInfo
gh issue list --repo VRChatCN-Kipfel/RealTimeMaskPainter --state open --limit 50
gh pr list --repo VRChatCN-Kipfel/RealTimeMaskPainter --state open --limit 50
gh release list --repo VRChatCN-Kipfel/RealTimeMaskPainter --limit 10
git tag -l
```

规则：
1. **落后（behind）**：先 `git pull --rebase origin main`（或 merge）同步；同步后重新编译并跑生产自检，再继续工作。
2. **领先（ahead）**：确认改动完整、测试通过、无敏感信息后再 `git push -u origin main`；推送后再次核对 `git status -sb`。
3. **issue / PR**：每轮至少读取一次 open issue/PR；涉及本次改动的 issue/PR 必须在提交信息或 PR 描述中说明处理情况（修复/未处理原因）。无 issue/PR 时在记录中写明“无”。
4. **Release/标签**：发布前用 `gh release view <tag>` 检查是否已存在；**打 tag、移动/删除 tag、创建/更新 Release 前必须先向仓库主人（owner/维护者）取得明确确认**（见规则 7）；已发布的 tag 不得随意移动；如需更正，按 §6 的流程在获得确认后显式说明并重打。
5. **工作区干净**：结束前 `git status --porcelain` 必须为空（或说明未提交的临时文件并清理）；不把 `work/`、测试素材、临时脚本带入仓库。
6. **禁止**：未经协调对 `main` 强制推送；不要删除他人分支/标签/Release；不要修改组织设置；不要把 token 写入命令行历史、仓库、日志或回复。
7. **提交与打 tag 的授权边界**：`commit`/`push` 可在需要时进行（按 §7 规范）；**`git tag`、`git push --tags`、`gh release create/edit/delete`（含移动/删除 tag、替换 Release 附件）必须先取得仓库主人确认**，未获确认时只提交/推送代码，不发布/不动 tag/Release。若在确认前已存在 tag/Release（例如规则生效前创建），须主动向主人说明并请其确认保留/撤销，不得自行删除。

> 本机若因网络需要代理，只在**仓库本地 `.git/config`** 或命令环境变量中设置 `http.proxy`/`HTTPS_PROXY`；**不要**把代理地址、token、本机路径写入仓库文件、提交信息或日志。代理参数属本机环境，不随仓库分发。

---

## 2. 项目结构（必须保持）

```
.
├─ AGENTS.md                      # 本文件（仓库规范）
├─ README.md                      # 项目主页/营销速览（亮点、截图、3 步开始、质量、贡献、许可）
├─ README_EN.md                   # English README（与 README.md/README_JP.md 顶部+底部互跳；内容同步）
├─ README_JP.md                   # 日本語 README（与 README.md/README_EN.md 顶部+底部互跳；内容同步）
├─ USER_GUIDE.md                  # 详细使用指南（原 README 全文；操作/格式/快捷键/限制/合规）
├─ CHANGELOG.md                   # 版本变更（顶部为最新版本）
├─ VALIDATION_REPORT.md           # 验证报告（自检/样例/真实输入/GPU/限制）
├─ OPTIMIZATION_ROUNDS.md         # 优化/迭代记录
├─ PSD_CODEC_REPORT.md            # PSD 编解码支持矩阵、样例成绩、PS 验证、限制
├─ LICENSE_AUDIT.md               # 开源许可审核（含各版本增量复核）
├─ PUBLISHING_CHECKLIST.md        # 发布前检查清单（敏感信息/素材/许可/Release）
├─ THIRD_PARTY_NOTICES.md         # 第三方归属与完整 MIT/BSD-3 许可文本 + 商标声明
├─ NOTICE                         # 归属摘要
├─ LICENSE                        # MIT 全文（根目录，GitHub 许可证识别依据）
├─ .gitignore                     # 禁止提交内部工作区/真实素材/截图/PSD 等
├─ docs/assets/                   # 自绘文档素材：banner.svg + 3 张自验合成测试图 + README（来源/权利/SHA）
└─ Editor/                        # Unity Editor 插件源码（随仓库分发；含 .meta）
   ├─ RealTimeMaskPainter.Editor.asmdef
   ├─ LICENSE.md / THIRD_PARTY_NOTICES.md
   ├─ RealTimeMaskPainterWindow*.cs        # 窗口/画布/工具/图层/变换/撤销/工程 IO/实时预览/UX（partial）
   ├─ MaskDocumentCore.cs / MaskBlend.cs / MaskGpuCompositor.cs / MaskGpuIntegration.cs
   ├─ MaskImageIo.cs / MaskPainterBrush.cs / MaskSelection.cs / MaskGradient.cs
   ├─ MaskPainterPsdBridge.cs / MaskPainterPsdImportWindow.cs / MaskPainterExportWindow.cs
   ├─ MaskPainterSettings.cs / MaskPainterSettingsWindow.cs / MaskPainterHud.cs
   ├─ HardwareSampler.cs / MaskPainterStorage.cs / MaskExportTypes.cs
   ├─ MaskPainterSelfTest.cs / MaskPainterV012SelfTest.cs
   ├─ Psd/                                  # 纯 C# PSD 编解码（11 文件，冻结哈希；改动须复核）
   └─ Shaders/MaskPainterCompose.shader     # Hidden/MaskPainterCompose（GPU 合成/变换）
```

- 仓库**只存**插件源码、`.meta`、公开文档、许可/合规文件。
- **不存**：真实 PSD/贴图/模型样例、截图、Unity 工程 `Assets/`/`Library/`、`work/` 内部工作区、参考源码副本（psd-tools、Unity PsdImporter 等）、PS 夹具、`.mpmask`/`.psd`/`.png` 素材、token/密钥。
- 发布产物（`RealTimeMaskPainter_vX.Y.Z.unitypackage`、`.zip`、`SHA256SUMS.txt`）走 **GitHub Releases**，不提交到 git 历史；`dist/` 源码目录与仓库文档保持一致。
- 内部验证/打包工具、样例与截图由作者工作区管理，**不进入仓库与 Release**。

---

## 3. 技术约束

- **运行环境**：Unity 2022.3 LTS 或更新（已验证 2022.3.22f1）；Windows 10 x64（HUD 依赖 Windows PDH/kernel32；其它平台自动 N/A）；**Built-in 渲染管线 + Linear** 已实测；URP/HDRP 未验证（GPU 异常应自动回退 CPU）。Editor-only，不进入运行时构建。
- **零第三方运行时依赖**：仅 Unity Editor API + .NET Standard 2.1 / `System.*` + Windows 系统 DLL P/Invoke。`Editor/Psd/` 纯 C#（`System.*`）；`HardwareSampler.cs` 纯 C# P/Invoke（`pdh.dll`/`kernel32.dll`/`dxgi.dll`）。
- **C# 约定**：C# 9 / .NET Standard 2.1；命名空间 `Yuwanovo.MaskPainter`（PSD：`Yuwanovo.MaskPainter.Psd`；HUD：`RealTimeMaskPainter.Hardware`）；窗口用 `partial class RealTimeMaskPainterWindow` 按功能拆分文件；4 空格缩进；UI/注释以中文为主。
- **架构边界**：
  - 文档/图层核心：`MaskDocumentCore` 的可变边界（画布坐标、左下原点、行 0=底部）、`MaskLayerNode{x,y,w,h,opacity,blendMode,pixels,pixelVersion}`；**画布外像素必须保留**，导出只取画布内。
  - 混合/合成：`MaskBlend`（W3C/PS 公式、预乘 float 累加、PSD 4 字符键）为 CPU 真值；GPU `Hidden/MaskPainterCompose` 必须与 CPU 同公式（半浮点中间 RT、单次量化、整数像素采样；非分离混合/超 2GB 贴图/异常回退 CPU）。任何合成改动必须同时跑 GPU↔CPU 对照（窗口预览/可见合成/彩色/灰度导出/变换，max ≤ 1~2）。
  - PSD：`Editor/Psd/` 11 文件为冻结 codec（`PsdReader/Writer/Rasterizer/Adjustments/Effects/Descriptor/Json/Blend/Binary/Types/Codec`）。改动必须复核全部样例（导入 vs 合并图、导出→回导 changedPixels=0、PS 2023 打开/夹具）、更新 `PSD_CODEC_REPORT.md` 与 `LICENSE_AUDIT.md`，并确认导出只含像素层+组（调整/效果已烘焙、文字/形状/智能对象缓存栅格化、不合并）。
  - 撤销/重做：64×64 tile 写时复制、默认 100 步 / 512 MB、超限淘汰最旧、`Alt+Z` 撤销 / `Ctrl+Shift+Z`、`Ctrl+Y` 重做（`Ctrl+Z` 仍归 Unity）；重做为逆向状态捕获（结构/像素/变换/钢笔）；新操作清空重做栈，新文档/加载清空两者；不要破坏“整层/选区/结构/变换/PSD 追加”各路径与警告条/清理逻辑。
  - 保存/自动保存：`.mpmask`（MPK1 + Deflate + SHA-256 + 原子写 + `.bak`）；自动保存默认 10 分钟且空闲才写；PSD/未保存仅写恢复点，绝不改原 PSD；`Ctrl+S`/`Ctrl+Alt+S`/`Ctrl+Shift+S` 语义不得退化。
  - HUD：`HardwareSampler` 后台线程 + 超时 + 缓存 + 降级；`MaskPainterHud` 1 秒采样、不拦截点击、可设置关闭；不得引入网络/外部进程。
  - 兼容：`.mpmask`/PSD 格式与设置键（`MaskPainter.v012.`）向后兼容；旧 `MaskPainterStorage` 兼容路径保留；旧快捷键/工具行为不无故改变。
- **性能/安全**：不长时间阻塞 Unity 主线程；大图层/大 PSD 有预算/回退；GPU 连续失败 3 次禁用；HUD `Sample` 有界（超时 25ms）；无内存/句柄泄漏（Dispose 清理）。

---

## 4. 开发规范（改动流程）

1. **同步远端**（§1）→ 明确本轮目标、涉及文件与版本号（是否需要 bump patch/minor）。
2. **修改代码**：保持模块边界与既有风格；新增第三方来源/算法参考前先做许可审查（§5）；不要直接引入 GPL/AGPL 代码。
3. **编译**：在本机 Unity 2022.3 / 内部编译脚本中 0 error；不得引入未处理警告（允许既有非阻断 warning，但不要新增）。
4. **验证**（见 §4.1）：
   - 必跑生产自检两套：`实时蒙版绘制/自检（不改材质）`（23 项）与 `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）`（6 项）。
   - 涉及变换/图层/图片/钢笔/PSD/GPU/撤销/自动保存/保存导出/场景锁/HUD 的改动，补对应探针/回归（开发期探针需在交付前清理）；至少真实验证键盘（`Ctrl+S`/`Ctrl+Shift+S`/`Ctrl+Alt+S`/`Alt+Z`）、真实鼠标绘画/撤销、`PS 2023` 导出打开（若涉及 PSD）。
   - 测试必须清理测试残留（`Assets/MaskPainter/`、`MaskPainterProjects/`、`MaskPainter.v012.*` 测试项、临时菜单脚本、`MaskPainterDev/`），不改场景/材质；结束时重新编译/刷新 0 error。
5. **文档同步**：`README.md` / `README_EN.md` / `README_JP.md`（三语互跳、内容同步：功能/快捷键/限制/许可/贡献；语言切换入口放顶部与底部；页内引用使用显式 `<a id="limitations"></a>` 锚点，如 `#limitations`）、`CHANGELOG.md`（顶部新增版本）、`VALIDATION_REPORT.md`（测试证据与未验证项）、`OPTIMIZATION_ROUNDS.md`、`PSD_CODEC_REPORT.md`（如涉 PSD）、`LICENSE_AUDIT.md`（增量复核 + 交付校验/哈希）、`AGENTS.md`（如规范变更）。真实样例名/内部路径/截图政策见 §5。
6. **打包**（作者内部流程）：同步 `Editor/` 与文档；导出 `unitypackage`（含 `Editor/LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md` 与 `.meta`；无样例/截图/DLL/PSD）；生成公开 `zip`（`Editor/` 源码 + 公开文档 + `.gitignore` + `unitypackage`；不含 `.meta`/截图/内部证据/`SHA256SUMS.txt`）；更新 `SHA256SUMS.txt` 与 `LICENSE_AUDIT.md` 校验值；对目录/zip/unitypackage 做敏感扫描；清理测试残留。
7. **发布（需主确认）**：先取得仓库主人对本次 tag/Release 的明确确认；获确认后执行 `git tag vX.Y.Z && git push origin vX.Y.Z`、`gh release create vX.Y.Z --title ... --notes-file ... --target main`，附 `unitypackage`、`zip`、`SHA256SUMS.txt`；核对 Release 资产 digest 与本地 SHA；Release notes 不放本机路径/凭证/真实样例文件。轻量/注释 tag 均可，但 tag 必须指向对应版本提交并与 Release 一致。未获确认时，代码可提交/推送，但不得打新 tag 或更新 Release。
8. **提交与推送（可按需）**：提交信息用 `feat/fix/docs/chore: <摘要>`（可含中文细节）；提交前 `git status --porcelain` 复核、敏感扫描；`git push -u origin main`；推送后 §1 再验证（`origin/main` 与本地一致、tracking 正常、无 behind/ahead、issue/PR 状态已读）。**打 tag/发 Release 需另获主人确认（§1 规则 7）**。

### 4.1 测试入口（Unity 菜单）

- `实时蒙版绘制/打开面板` — 打开插件窗口；`新建空白文档/添加图片…/添加 PSD…/设为底图…`.
- `实时蒙版绘制/自检（不改材质）` — 旧 23 项（画笔/颜色/线段/图层/保存/魔棒/选区/钢笔/填充/AA/清理等）。
- `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）` — 6 项（默认参数、26 混合键、PSD 往返、GPU 合成/变换 vs CPU、HUD）。
- GPU 对照：自检内已含；复杂改动另用内部 GPU 探针（探针不进入仓库；发布前删除）。
- PSD 样例对照：内部工作区（不随仓库分发）用 psd-tools 1.28 + Photoshop 2023 24.5.0 做独立验证；公开文档只保留统计结果，不附带样例文件/截图。

---

## 5. 许可、隐私与素材规范（红线）

- **本项目许可**：MIT（根 `LICENSE` 全文）。贡献即同意以 MIT 许可发布；不接受 GPL/AGPL 或未授权代码/素材。
- **允许参考**（仅格式/字段/算法行为参考，不复制源码、不随包分发）：psd-tools（MIT）、ag-psd（MIT）、Paint.NET PSD Plugin（MIT + 部分 BSD-3-Clause）、PhotoCraft（MIT OR Apache-2.0）、Adobe PSD 公开规范。任何新增参考/依赖/代码必须：
  1. 先确认许可（优先 MIT/BSD/Apache-2.0；**禁止 GPL/AGPL**）；
  2. 在 `THIRD_PARTY_NOTICES.md` 保留准确版权、完整许可文本与用途；Apache-2.0 代码另需 NOTICE/变更声明；
  3. 在 `LICENSE_AUDIT.md` 记录审核结论与残余风险；
  4. 更新 `Editor/THIRD_PARTY_NOTICES.md`/`Editor/LICENSE.md` 若包内声明受影响（重新导出 unitypackage）。
- **提交身份**：`user.name = TsumireNyaOfficial`，`user.email = 179639229+TsumireNyaOfficial@users.noreply.github.com`（GitHub noreply；与 `gh api user` 的 id/login 匹配；GitHub 应把 commit 的 `author.login`/`committer.login` 识别为 `TsumireNyaOfficial`）。不要使用他人身份或伪造邮箱；不要在仓库中配置 token。
- **禁止进入仓库/Release/公开文档**：
  - token、密码、私钥、API key、SSH 公钥/私钥、Bearer、Cookie、凭据文件；
  - 本机绝对路径（Windows 盘符绝对路径、Unix 用户目录路径等）、本机用户名/主机名/个人工程路径、QQ/微信/邮箱等联系方式（GitHub noreply 提交邮箱除外）；
  - 真实 PSD/贴图/模型样例、用户工程 `Assets/`、含其内容的截图、参考源码副本、内部证据清单/归档、PS 夹具；
  - 真实样例文件名在文档中仅可用于说明验证覆盖，且必须附“版权归原作者、不随包分发”；尽量使用匿名代号（如 Sample A–I）或只写统计。截图默认不随公开包分发；如必须公开，仅用自绘合成测试素材并逐张检查权利/路径。
- **Kipfel / VRChat 社区素材**：不得分发 Kipfel 或任何 VRChat 模型/贴图文件；插件仅为通用工具代码，不包含模型。遵守组织 `VRChatCN-Kipfel` 的 profile 提醒与创作者协议。
- **发布前敏感扫描**（强制）：对工作区、暂存内容、git 历史、zip、unitypackage、dist 做扫描（凭证/密钥/私钥/密码赋值/Token/Bearer/AWS/Slack/SSH 公钥/IPv4/联系账号/邮箱/绝对路径/用户名/主机名/个人工程名/内部路径/真实样例名）；**真实敏感命中必须为 0**；唯一允许的邮箱是 GitHub noreply 提交身份。
- **历史清洗**：若 git 历史（旧提交/合并/PR 引用）含敏感信息：先 `git log -p` / `git grep <pattern> $(git rev-list --all)` 定位；用 `git filter-repo`（优先）或 `git filter-branch` 重写；同时更新 tag/Release、通知协作者；强推用 `git push --force-with-lease`；已泄露的凭证必须立即轮换/撤销。新建仓库/无旧历史时，在提交前过滤并做提交后全量历史扫描；在报告中如实记录“无旧历史可改写/已前置过滤”。
- **截图/验证素材**：内部验证截图（含用户贴图/真实样例/本机路径）不随公开包分发；公开演示图仅可用自绘/自制、逐张核验无用户/第三方美术、无本机路径/用户名/联系方式/真实样例名的素材（当前 `docs/assets/` 的 3 张自绘合成测试图 + `banner.svg` 允许随仓库与 Release 公开；新增/替换须更新 `docs/assets/README.md`、`LICENSE_AUDIT.md`、`.gitignore` 放行规则并复扫）。
- **第三方素材测试**：真实 PSD 样例仅本地只读/复制副本验证，绝不提交；结束后清理 `Assets/MaskPainter/` 与 `MaskPainterProjects/`。

---

## 6. 版本、发布与校验规范

- **版本号**：`README.md` 标题、`CHANGELOG.md` 顶部、`VALIDATION_REPORT.md`、`LICENSE_AUDIT.md`、`OPTIMIZATION_ROUNDS.md` 同步；GitHub tag/Release 同名 `vX.Y.Z`（当前 `v0.12.10`）。`.mpmask`/PSD 格式或设置键有破坏性变化才升 minor；否则 patch。
- **CHANGELOG**：顶部新增 `## vX.Y.Z — 标题（YYYY-MM-DD）`；列修复/新增/验证/回归/已知限制；不写本机路径/凭证/真实样例文件内容。
- **Release assets**（固定）：
  - `RealTimeMaskPainter_vX.Y.Z.unitypackage`（含 `Editor/LICENSE.md`、`Editor/THIRD_PARTY_NOTICES.md`、`.meta`；无样例/截图/PSD/DLL）
  - `RealTimeMaskPainter_vX.Y.Z.zip`（`Editor/` 源码 + 公开文档 + `.gitignore` + unitypackage；不含 `.meta`/截图/内部证据/`SHA256SUMS.txt`）
  - `SHA256SUMS.txt`（列 pkg/zip 的 SHA-256；与 Release digest、dist 根/SHA 一致）
- **校验**：`LICENSE_AUDIT.md` 记录当前版本 pkg/zip 大小与 SHA-256、条目数、解包检查、文档与源一致性；Release 创建后 `gh release download` 复算 SHA 并与 asset `digest` 比对；`SHA256SUMS.txt` 资产本身 SHA 也应记录。
- **标签/Release 更正**：如发布后需更新资产/说明且 tag 必须移动，**先取得仓库主人确认**，再 `gh release delete <tag> --yes --cleanup-tag`，并在目标提交上重新 `gh release create`；记录原因；避免静默改 tag。
- **发布前检查**：按 `PUBLISHING_CHECKLIST.md` 逐项执行（仓库无敏感/无素材/无二进制；许可/声明/商标；`LICENSE` 识别 MIT；zip 条目与结构；Release 附件与 digest；AGENTS.md 在根；README 文档索引；`git status` 干净）。
- **发布后验证**：`gh repo view`、`gh release view`、`gh api repos/.../commits/main`（身份）、`gh issue list`/`gh pr list`（状态）、`git fetch --prune --tags` 后再确认 `git status -sb` 与 tag/追踪。

---

## 7. 提交（Commit）与 PR 约定

- 提交信息：`<type>: <摘要>`（`feat`/`fix`/`docs`/`chore`/`refactor`/`test`），正文说明改动、验证与影响；不写敏感信息。
- 小改动可直接在 `main` 提交（**需要时可提交**；保持线性历史、单个主题）；较大功能/破坏性变化优先开分支 + PR，按 `main` 保护规则合并；不要对他人分支强推。**打 tag / 创建或更新 Release 必须求主确认（§1 规则 7）**。
- 每轮结束前：`git fetch --prune`、核对 ahead/behind、推送、确认 `## main...origin/main`、issue/PR 已读、工作区干净；在本轮记录中写明远端状态结论（含无 issue/PR 的说明）。
- 不提交构建产物（`Library/`、`Temp/`、`obj/`、`*.csproj`、`*.sln`、`.mpmask`、`*.psd`、`*.png` 等；`.meta` 与源码 `.cs`/`.shader`/`.asmdef` 例外，随 `Editor/` 提交）。

---

## 8. 快速自检（提交前）

```bash
git fetch --prune --tags
git status -sb
git log --oneline HEAD..origin/main
gh issue list --repo VRChatCN-Kipfel/RealTimeMaskPainter --state open
gh pr list --repo VRChatCN-Kipfel/RealTimeMaskPainter --state open
git diff --cached --stat
# 敏感扫描（作者内部脚本；模式见 §5）：真实命中必须 0
# Unity：两套生产自检 PASS；编译 0 error；残留清理
# 文档/版本/校验：README、CHANGELOG、VALIDATION_REPORT、LICENSE_AUDIT、SHA256SUMS 同步
```

> 本文件本身随仓库与 Release zip 根目录分发；若修改本规范，需同步 `README.md` 文档列表、`LICENSE_AUDIT.md` 并重新打包/发布（按 §4–§6 流程），且记得把 `AGENTS.md` 加入 zip 根目录。
