<div align="center">
  <img src="docs/assets/banner.svg" alt="RealTimeMaskPainter — Unity Editor リアルタイムマスクペインター" width="100%">
</div>

# RealTimeMaskPainter · Unity でリアルタイムにマスクを描く

<p align="center">
  <a href="README.md">简体中文</a> · <a href="README_EN.md">English</a> · <b>日本語</b>
</p>

> **Photoshop でマスクを描くように、Unity で結果をリアルタイムに確認。**

**VRChat の衣装・テクスチャ・モデル制作者、および Unity ツール開発者向けの Editor-only プラグイン**：Unity エディター内で直接マスクを描き、Photoshop ライクなレイヤーを管理し、自由変形やベジェペンで編集し、描きながらシーンモデルのリアルタイム表示を確認、さらに PSD と双方向に連携できます。**MIT ライセンス · サードパーティのランタイム依存ゼロ · 元のテクスチャ/マテリアルを変更しない · 実行時に Photoshop を呼び出さない。**

![License](https://img.shields.io/badge/license-MIT-22c55e.svg)
![Unity](https://img.shields.io/badge/Unity-2022.3%20LTS%2B-111827.svg?logo=unity&logoColor=white)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20x64-0ea5e9.svg)
![Editor-only](https://img.shields.io/badge/Editor--only-yes-8b5cf6.svg)
![Runtime deps](https://img.shields.io/badge/runtime%20deps-0-ffb86b.svg)
![Version](https://img.shields.io/badge/version-v0.12.6-7c5cff.svg)
![GitHub](https://img.shields.io/badge/GitHub-VRChatCN--Kipfel%2FRealTimeMaskPainter-181717.svg?logo=github&logoColor=white)

**[詳細ユーザーガイド（中国語）](USER_GUIDE.md) · [変更履歴](CHANGELOG.md) · [検証レポート](VALIDATION_REPORT.md) · [PSD 連携レポート](PSD_CODEC_REPORT.md) · [リポジトリ規約](AGENTS.md) · [ライセンス監査](LICENSE_AUDIT.md)**

> [!NOTE]
> 詳細な [USER_GUIDE.md](USER_GUIDE.md) は現在中国語で書かれています。この README では日本語で要点をまとめています。中国語版は [README.md](README.md)、英語版は [README_EN.md](README_EN.md) をご覧ください。エディター内の UI とメニュー名も現在中国語表記です（下記では実際のメニュー表記をそのまま記載し、日本語の補足を添えています）。

---

## ✨ おすすめポイント

**PS でマスクを描く → PNG を書き出す → Unity に戻ってモデルを確認 → 違っていたら PS に戻る** —— VRChat の衣装・テクスチャ・モデル制作でよくあるループです。

RealTimeMaskPainter は、このループを Unity エディターの中に移します：

- 🎯 **描いたものがそのまま見える**：プラグインのキャンバスで描くと、シーンモデル（Scene ビュー）がリアルタイムに描画されます。`元画像 + カラーオーバーレイ / 白黒マスクのみ / 元画像 + 半透明オーバーレイ` に対応し、元のマテリアル/テクスチャは変更しません。
- 🖼️ **テクスチャを選ぶ = 既定のベースレイヤー**：左の「テクスチャ」一覧で選択すると、レイヤーパネルに既定のベースレイヤーとして表示されます（サムネイル=テクスチャ、名前=テクスチャ名）。そのまま描画・消去・塗りつぶし・変形・Undo が可能。旧プロジェクトは自動移行され、独立したベース画像は重ね合わせなくなりました。
- 🪄 **クイック選択 = ひと房をワンクリック**：テクスチャに UV グリッドがあるとき、クイック選択で髪のひと房をクリックすると、その位置の UV 島（領域）が UV エッジに沿って即座に選択され、そのまま塗りつぶし・描画できるマスク選択範囲になります。隣り合う房も区別（Shift 加算 / Alt 減算）、UV がない場合は色ベースのクイック選択へ自動フォールバック。
- 🎯 **UV クイック選択が使いやすく**：UV モードは大きなブラシ円ではなくクリック用ターゲットカーソル（四隅ブラケット + 十字 + UV タグ）に。左パネルはスリム化（画像/PSD 説明短縮、リアルタイムプレビュー 3 行、ロード入口削除でもドラッグインは利用可）。クイック選択に **エッジ拡張**（0–32px、既定 0、リセット可）を追加し、選択範囲をリアルタイム拡張してアリの行列/ピクセル数を同期更新。UV 島内部の隙間は自動補完（穴・内側アリなし）、オーバーレイは再描画ごとにクリアされ現在の選択範囲の輪郭のみ表示。
- 🧱 **単一レイヤーのマスクツールではない**：Photoshop ライクなレイヤー、グループ、不透明度、26 種のブレンドモード、**キャンバス外ピクセルを切り取らず保持**、さらに複数レイヤー/グループの一括自由変形。
- 🔄 **PSD 双方向連携**：純 C# のコーデック（実行時に Photoshop を呼び出しません）。グループ/非表示レイヤー/クリッピング/調整レイヤー/効果/テキストキャッシュ/スマートオブジェクトキャッシュ/マスクを読み込み、ピクセルレイヤー + グループ + 非表示レイヤー + 合成画像 + ベースレイヤーマーカーを書き出し、再読み込みで検証。
- ⚡ **2K/4K テクスチャ向け設計**：GPU 合成（GPU 優先 / 自動 / CPU 優先、自動フォールバック）と CPU 参照実装を併用。2048² の多レイヤー合成が秒単位からミリ秒単位へ。
- 🧰 **一通り揃ったワークフロー**：Undo 予算（100 ステップ / 512 MB）、自動保存・クラッシュ復旧、`.mpmask` プロジェクト、PNG/JPEG/PSD 書き出し、Photoshop 風の保存ショートカット、シーン保存ロック、ハードウェア HUD、再実行可能な 2 系統のセルフテスト。

> 目的は「Photoshop の代替」ではなく、**マスクの描画・試行錯誤**という工程をエンジン内に残し、PSD を交換フォーマットとして扱うことです。PSD 内のテキスト/図形/スマートオブジェクトはキャッシュされたピクセルからラスタライズされ、調整レイヤー/効果はピクセルにベイクされます。非破壊編集が必要な場合は元の PSD を保管してください（本プラグインは元ファイルを上書きせず、プロジェクト内のコピーを読み書きします）。詳しくは [既知の制限](#limitations) をご覧ください。

---

## 🚀 主な機能

| 機能 | できること |
|---|---|
| **Photoshop ライクなレイヤー** | 複数レイヤー、グループ化/解除、ドラッグ並べ替え、表示/非表示、不透明度、分離系 20 種 + 非分離系 6 種のブレンドモード（色相/彩度/カラー/明度/暗い色/明るい色）。キャンバス外ピクセルは**切り取らず保持**し、暗く表示。 |
| **PSD の読み込み / 書き出し** | 8-bit RGB/RGBA/グレースケール PSD。グループ、非表示レイヤー、クリッピング、不透明度、ブレンドキー、マスク。テキスト/図形/スマートオブジェクトはキャッシュピクセルをラスタライズ。調整/塗りつぶし/効果は影響範囲に応じてベイク。書き出しはレイヤーを統合せず、グループ、非表示レイヤー、負/キャンバス外の bounds、RLE、合成画像、`0x4D50` ベースレイヤーマーカーを保持。 |
| **画像の読み込み** | PNG/JPG（Unity のデコーダー）+ TGA/BMP（純 C#）。ドラッグ/追加/ベースに設定。プロジェクトへコピーし SHA-256 で重複排除。空のドキュメント → 画像をベースにした新規プロジェクト。既存ドキュメント → 選択レイヤーに画像を適用。 |
| **自由変形** | 四隅/辺の拡縮（Shift で等比）、ボックス外の回転（Shift で 15° 刻み）、ボックス内の移動、`−90°/+90°/リセット`。複数レイヤー/グループの一括変形。**変形中もキャンバスとシーンをリアルタイムプレビュー**。確定時はハーフフロート GPU または CPU のバイリニア再サンプル（アルファはプリマルチプライド）。 |
| **ペンツール** | ベジェのアンカー/ハンドル。閉じた後も最後/一致するアンカーをドラッグ可能。アンカーや一致点をドラッグすると対称ハンドルを引き出し、閉じたパスの任意の区間をドラッグすると曲線を曲げられる。`Ctrl` でアンカー移動、`Alt` で片側調整/ハンドル収納、`Esc` でキャンセル。1 回の Undo で戻せます。 |
| **GPU 合成** | 独自の `Hidden/MaskPainterCompose`（Built-in、ハーフフロート中間 RT、整数ピクセルマッピング）がキャンバスプレビュー、リアルタイムプレビュー、書き出し、PSD 合成画像、変形リサンプルを担当。CPU 参照と **max ≤ 1**（プレビュー/書き出し/変形）。1〜8 レイヤーで約 **22〜138 倍**高速。非対応ブレンド/予算超過/例外時は CPU に自動フォールバック。 |
| **Undo 予算** | 64×64 タイルのコピーオンライト。既定で **100 ステップ / 512 MB**。超過時は古い履歴から自動削除。≥75%/≥95% の警告バー + `清理旧撤销`（古い Undo を整理）。`Alt+Z` で Undo（`Ctrl+Z` は Unity のシーン Undo に割り当て）。 |
| **保存 / 自動保存** | `.mpmask`（MPK1 + Deflate + SHA-256、原子的書き込み + `.bak`）。`Ctrl+S` で上書き、`Ctrl+Alt+S`/`Ctrl+Shift+S` で名前を付けて保存。既定で 10 分のアイドル自動保存。PSD/未保存ドキュメントは復元ポイントのみ書き込み（**元の PSD は変更しない**）。次回起動時に下部で `恢复/忽略`（復元/無視）を表示。 |
| **書き出しと受け渡し** | `.mpmask` プロジェクト、PSD、PNG（白黒マスク/カラーレイヤー/ベース込み合成/現在のレイヤー）、JPEG（4 種類 + 品質）。`导出到电脑…` は既定でダウンロードフォルダーへ。上書き確認、既定パス、フォルダー記憶、インライン通知。 |
| **リアルタイムプレビュー + ハードウェア HUD** | シーンモデルのマテリアルコピーによるリアルタイムプレビュー（閉じる/保存/テクスチャ切替で自動復元）。キャンバス右下に常時表示の `CPU · メモリ · GPU · VRAM` HUD（1 秒間隔、クリック透過、非表示可。Windows PDH を使用、失敗時は `—`）。 |
| **エンジニアリング品質** | 本番セルフテスト 2 系統（旧 23 項目 + v0.12 6 項目）。実 PSD サンプル/PS 2023 での開いて再読み込み検証、GPU↔CPU 比較とベンチマーク。[検証レポート](VALIDATION_REPORT.md) と [ライセンス監査](LICENSE_AUDIT.md) を公開。 |

---

## 🖼️ 画面イメージ

> 下記のスクリーンショットは**本プロジェクトが自ら描いた合成テストパターン**（ストライプ/リング/グラデーション/帯）を使用しています。ユーザーや第三者のアート、実 PSD サンプル、ローカル環境の情報は含まれていません。素材の出典とチェックサムは [docs/assets/README.md](docs/assets/README.md) に記載しています。

### 複数レイヤー / グループの自由変形・リアルタイムプレビュー

![複数レイヤーの自由変形とリアルタイムプレビュー](docs/assets/transform-preview.png)

*複数レイヤーまたはグループを選択して `Ctrl+T`：共通のバウンディングボックスでリアルタイムに変形プレビュー。キャンバス外は暗く表示され保持されます。右側でレイヤーの並べ替え/グループ化が可能。*

### 選択レイヤーのベース画像

![選択レイヤーのベース画像](docs/assets/image-layer.png)

*選択中のレイヤーに画像を差し替え/追加：空のレイヤーはそのまま画像に。既に内容がある場合は画像を下に敷き、元の内容を上に保持します。変更はそのレイヤーのみで、他のレイヤーは動きません。*

### ペン：閉じたパスのアンカーと曲線を編集

![ペンの曲線編集](docs/assets/pen-curve.png)

*パスを閉じた後もアンカー/ハンドルを編集可能。アンカーや一致点をドラッグすると対称ハンドルを引き出し、区間をドラッグすると曲線を曲げられます。Undo/キャンセルも完備。*

---

## ⚡ 3 ステップで開始

**動作環境**：Unity **2022.3 LTS 以降**（2022.3.22f1 で検証済み）、Windows 10 x64、Built-in レンダリングパイプライン + Linear。Editor-only で、ランタイムビルドには含まれません。

```bash
git clone https://github.com/VRChatCN-Kipfel/RealTimeMaskPainter.git
# または GitHub の Code → Download ZIP
```

1. **インストール** — リポジトリの `Editor/` フォルダーを Unity プロジェクトの `Assets/Editor/RealTimeMaskPainter/` へコピーします（リポジトリに `.meta` が含まれるため、アップグレードもスムーズ）。メンテナーから `RealTimeMaskPainter_vX.Y.Z.unitypackage` を受け取った場合は、そのままインポートできます。
2. **開く** — メニュー `实时蒙版绘制/打开面板`（パネルを開く）。
3. **描く** — 左側でテクスチャを選択（または `新建空白文档`（新しい空のドキュメント）/ `添加图片…`（画像を追加…）/ `添加 PSD…`（PSD を追加…））→ 中央のキャンバスで描画 → 右側でレイヤー/色/ブレンドを操作。`保存/导出`（保存/書き出し）は下部に固定、ハードウェア HUD は右下に常時表示されます。

**まずセルフテストを実行**（マテリアル/シーンは変更しません）：

- `实时蒙版绘制/自检（不改材质）`（セルフテスト：マテリアルを変更しない）— 旧 23 項目（ブラシ/色/線分/レイヤー/保存/自動選択/選択範囲/ペン/塗りつぶし/AA/クリーンアップ）。
- `实时蒙版绘制/自检 v0.12（PSD/GPU/HUD/混合）`（v0.12 セルフテスト：PSD/GPU/HUD/ブレンド）— 6 項目（既定値、26 ブレンドキー、PSD 往復、GPU 合成/変形 vs CPU、HUD）。

> メンテナーが `unitypackage`/`zip` の Release を公開するまでは、ソースからのインストールが基本です。パッケージ化とリリースには [AGENTS.md](AGENTS.md) に従いリポジトリ所有者の確認が必要です。

---

## ⌨️ 主なショートカット

| 操作 | ショートカット |
|---|---|
| 現在のファイルを保存（未保存時は既定形式/名前を付けて保存） | `Ctrl+S` |
| 名前を付けて保存（プロジェクト / PSD / PNG / JPEG） | `Ctrl+Alt+S`、`Ctrl+Shift+S` |
| プロジェクトを開く | `Ctrl+O` |
| Undo（プラグインの Undo スタック。Redo なし） | `Alt+Z` またはメニュー `实时蒙版绘制/撤销`。`Ctrl+Z` は Unity のシーン Undo |
| 自由変形 / 確定 / キャンセル | `Ctrl+T`、`Enter` で確定、`Esc` でキャンセル（`Ctrl+Enter` でペンパスを選択範囲に変換） |
| ウィンドウに合わせる / 100% | `Ctrl+0` / `Ctrl+1` |
| パン / ズーム | `Space + 左ドラッグ` または中ボタンドラッグ、ホイール、`-`/`=` |
| ツール | ブラシ `B`、消しゴム `E`、クイック選択 `Q`、なげなわ `L`、矩形/楕円選択 `M`、自動選択 `W`、ペン `P`、グラデーション `G`、スポイト `I`、`U` UV グリッド |
| ブラシサイズ / レイヤー複製 / 色 | `[` `]`、`Ctrl+J`、`X` 前景/背景の入れ替え、`D` 既定色に戻す |

レイヤー/選択範囲/自動選択/クイック選択/ペン/グラデーション/スポイト/カラーパレット/保存と自動保存の詳細は **[USER_GUIDE.md](USER_GUIDE.md)**（中国語）をご覧ください。

---

## 🧪 品質・検証・「誇張なし」

**検証済み（本機 + 自動化）**

| 項目 | 結果 |
|---|---|
| 本番セルフテスト | 旧 `自检（不改材质）` **23 項目 PASS**、`自检 v0.12（PSD/GPU/HUD/混合）` **6/6 PASS** |
| バージョン回帰 | v0.12.6：`V0126Probe` **15 PASS**（大 UV 島の内部穴埋め 884,917 px/閉鎖穴 0、旧穴クリック、小島→大島→+2→+4→リセット→連続→ants tick のオーバーレイ輪郭が完全一致、リセット==raw、隣接島が非重複、+2 塗りつぶし/Undo、合成リング深穴フォールバック、孔内独立島/重複島クリック可）+ 実マウス大島 880,548→+2 908,920 px；v0.12.5：`V0125Probe` **8 PASS**（ExpandSelection r0/r1/r2、UV 選択のリアルタイム拡張+アリの行列/ピクセル数同期、拡張後選択の塗りつぶし+Undo、加算/減算後の全体拡張、カラー選択の拡張、コンテキスト無効化、リアルタイム切替/モード永続化、ロード UI 削除でもドラッグイン経路が動作）+ 実マウスでのターゲットカーソル/房クリック/+2px 拡張スクリーンショット + 1818×1000 レイアウト；v0.12.4：`V0124Probe` **16 PASS**（UV 島構築 50 島、クリック選択=島ラスタライズ、最大島 5,194 三角形/160ms、隣接島が重ならない、空白クリックで非選択、3px スナップ、Shift 加算、Alt ハード減算、塗りつぶし+Undo、カラーモード、UV なしフォールバック、512² テクスチャ）+ 実マウスで小/高房クリック・マスク塗りつぶし・実 Alt+Z。v0.12.3：`V0123Probe` **20/20 PASS** + 実マウス移行/描画/Alt+Z。v0.12.2：`V0122PerfProbe` / `V0122VerifyProbe` / `V0122Pen2Probe` / `V0122BreakProbe` PASS + 実マウス高速ドラッグ/アンカードラッグ/区間ドラッグ/一致点/テクスチャ切替検証（プローブは納品前に削除） |
| PSD サンプル | 実サンプル 7 件（4096²、124 レイヤー、調整 54、グループ 19 を含む）：再合成 vs PSD 合成画像 **mean 0.00〜1.10 / 255**、書き出し→再読み込み changedPixels=0。PS 2023（24.5.0）での開いて検証、PS 生成の調整レイヤー治具も検証（全効果の個別 PS 検証ではない。制限参照） |
| GPU vs CPU | キャンバスプレビュー / 可視合成 / カラー・グレースケール書き出し / 変形リサンプル **max ≤ 1**。20 種ブレンドの負荷テスト max ≤ 3。1〜8 レイヤーで 22〜138 倍高速（RX 6900 XT / D3D11） |
| 実入力 | 実マウスでの描画/Undo、実 `Ctrl+S` / `Ctrl+Alt+S` / `Ctrl+Shift+S` / `Alt+Z`、シーン保存ロックの実検証、PSD インポート確認/設定/書き出しダイアログの撮影 |
| クリーンアップと安全 | テスト残骸/プローブ/EditorPrefs を清掃。シーンは未保存のまま。ユーザーの PSD は未変更。機密スキャンの実ヒット 0。GPL/AGPL なし |

**未検証・制限**（詳細は [VALIDATION_REPORT.md](VALIDATION_REPORT.md) と [PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md)）：

<a id="limitations"></a>

- URP/HDRP、NVIDIA/Intel、macOS/Linux、モバイルは未検証。GPU は AMD RX 6900 XT / D3D11 / Built-in のみで実測（異常時は CPU に自動フォールバック、「CPU 優先」で強制可）。
- 外部ファイルのドラッグ＆ドロップは Unity の `DragAndDrop` に依存。Unity を管理者権限で、エクスプローラーを非管理者で実行している場合、Windows の UIPI により外部ドロップがブロックされることがあります。その場合は左側の `添加图片…/添加 PSD…` ボタンをご利用ください。
- ユーティリティダイアログのボタンを実マウスで自動操作するのは不安定です。変形ハンドルの実ドラッグは自動化していません（数式/プレビュー/確定/Undo/GPU-CPU 比較は検証済み）。
- PSD は非破壊のレイヤー編集ツールではありません：テキスト/図形/スマートオブジェクトはラスタライズ、調整/効果は近似ベイク、PatternOverlay/Bevel/Satin などは非対応、PSB/16-bit/CMYK などは拒否、PS で再保存するとベースマーカーが失われます。書き出しはピクセルレイヤー + グループのみ。
- Redo なし。保存地点まで Undo しても「未保存」は自動解除されません。HUD の GPU/VRAM は Windows PDH に依存（RDP/VM では `—`）。自動保存は 10 分の実待機ではなく強制トリガーで検証。

---

## 🧭 こんな方におすすめ

- **VRChat の衣装・テクスチャ・モデル制作者**：Unity 内で直接マスクを描き、レイヤーを調整し、モデルの表示を確認。PS ↔ Unity の往復を減らせます。
- **Unity アーティスト / インディー開発者**：Photoshop ライクでスクリプト可能（MIT ソース）、ランタイム依存を増やさないテクスチャマスクツール。
- **PSD ワークフローのユーザー**：既存のレイヤー付き PSD を Unity で編集/変形/合成プレビューしたい方、または Unity のレイヤーを PSD として書き出してアーティストに渡したい方。
- **ツール開発者 / コントリビューター**：エディターモジュール + 純 C# PSD コーデック + GPU シェーダー + Windows HUD サンプラーという分かりやすい構成で、拡張・監査しやすい。

---

## 🏗️ 技術概要

- **Editor-only C#（Unity 2022.3 LTS / C# 9 / .NET Standard 2.1）**。名前空間は `Yuwanovo.MaskPainter`（PSD：`Yuwanovo.MaskPainter.Psd`、HUD：`RealTimeMaskPainter.Hardware`）。
- **`Editor/`**：コード 43 ファイル + `Editor/LICENSE.md` + `Editor/THIRD_PARTY_NOTICES.md` + `.meta`（`Psd/` 11 ファイル、`Shaders/MaskPainterCompose.shader`、2 系統のセルフテスト、HUD サンプラーを含む）。
- **`Editor/Psd/`**：独自の純 C# PSD リーダー/ライター/ラスタライザー/調整/効果（約 7.1k 行、サードパーティのランタイム依存なし）。
- **GPU**：`MaskGpuCompositor` + `Hidden/MaskPainterCompose`（4 パス：BASE/LAYER/COPY/TRANSFORM。`ARGBHalf` 中間 RT + 1 回の量子化。レイヤーテクスチャは `(id, version, ref, bounds)` でキャッシュ。2 GB を超えるテクスチャ予算では CPU にフォールバック）。
- **HUD**：`HardwareSampler`（Windows PDH の `\GPU Engine(*)\Utilization Percentage` から 3D + High Priority 3D、`\GPU Adapter Memory(*)\Dedicated Usage`、`K32GetProcessMemoryInfo`、DXGI のアダプター名。バックグラウンドスレッド + 25 ms タイムアウト + キャッシュ。ネットワーク/外部プロセスなし）。
- **検証**：本番セルフテスト 2 系統。開発用プローブ 9 種（Core/Project/Image/Undo/Flow/GPU/PSD/PSD-Ext/Dialog）と v0.12.1/v0.12.2/v0.12.3/v0.12.4/v0.12.5/v0.12.6 の回帰プローブ（納品前に削除）。PS 2023 はテスト治具/開いての確認のみに使用し、実行時には呼び出しません。
- **ドキュメント**：[README.md](README.md)（中国語）· [README_EN.md](README_EN.md)（英語）· [USER_GUIDE.md](USER_GUIDE.md)（詳細ガイド、中国語）· [VALIDATION_REPORT.md](VALIDATION_REPORT.md) · [PSD_CODEC_REPORT.md](PSD_CODEC_REPORT.md) · [OPTIMIZATION_ROUNDS.md](OPTIMIZATION_ROUNDS.md) · [CHANGELOG.md](CHANGELOG.md) · [LICENSE_AUDIT.md](LICENSE_AUDIT.md) · [PUBLISHING_CHECKLIST.md](PUBLISHING_CHECKLIST.md) · [AGENTS.md](AGENTS.md) · [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) · [NOTICE](NOTICE) · [LICENSE](LICENSE)。

---

## 🤝 コントリビューションとリポジトリ規約

- Issue / PR を歓迎します。参加前に **[AGENTS.md](AGENTS.md)** をお読みください——**各ラウンドの開始時に git の変更とリモート状態（issue/PR/遅れ/ahead/tag/Release）を確認すること**を求め、プロジェクト構成、開発/検証フロー、ライセンス/プライバシーのレッドライン、リリース手順を定義しています。
- **`commit`/`push` は必要に応じて可能**です。**tag の作成/移動/削除、Release の作成/更新にはリポジトリ所有者の確認が必要**です。
- GPL/AGPL や未許諾の素材/コードを持ち込まないでください。サードパーティ参考を追加する場合は [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) と [LICENSE_AUDIT.md](LICENSE_AUDIT.md) を更新してください。
- 実 PSD/テクスチャ/モデルのサンプル、ユーザー素材を含むスクリーンショット、ローカルパス/ユーザー名/認証情報/連絡先をリポジトリに持ち込まないでください。スクリーンショットは自ら描いた合成テスト素材のみ使用可能です（[docs/assets/README.md](docs/assets/README.md) 参照）。
- 本プロジェクトは **VRChatCN-Kipfel** コミュニティの規約に従います：VRChat のモデル/テクスチャファイルを一切含まず、配布しません。Kipfel など各クリエイターの元の利用規約を尊重してください。

---

## ⚖️ ライセンスとクレジット

- **本プロジェクト**：**MIT License**（[LICENSE](LICENSE)）。使用・改変・配布・商用を歓迎します。著作権表示とライセンス表示を保持してください。
- **サードパーティ参考**（フォーマット/フィールド/アルゴリズムの挙動のみを参考。**ソースのコピーなし、同梱なし、ランタイム依存なし**）：psd-tools（MIT）、ag-psd（MIT）、Paint.NET PSD Plugin（MIT + 一部 BSD-3-Clause）、PhotoCraft（MIT OR Apache-2.0）、Adobe PSD 公開仕様。完全な著作権/ライセンス文は [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) と [NOTICE](NOTICE)。
- **ドキュメント素材**：`docs/assets/` のすべては本プロジェクトが自作した SVG / 自撮影の合成テスト画像です（[docs/assets/README.md](docs/assets/README.md) 参照）。実 PSD/テクスチャ/モデルのサンプルやスクリーンショットは含みません。
- **商標と免責**：Adobe、Photoshop、PSD は Adobe Inc. の商標、Unity は Unity Technologies の商標、VRChat は VRChat Inc. の商標、Paint.NET、PhotoCraft などは各権利者に帰属します。本プロジェクトは独立したコミュニティのオープンソースツールであり、**これらの企業/プロジェクトとは提携・後援・承認関係にありません**。ソフトウェアは "AS IS" で提供されます。重要な PSD は元ファイルとバックアップを保管してください。
- **コミュニティ**：[VRChatCN-Kipfel](https://github.com/VRChatCN-Kipfel) コミュニティがメンテナンスするオープンソースツールの一つです。すべてのクリエイターとオープンソースの作者に感謝します。

<p align="center">
  <a href="README.md">简体中文</a> · <a href="README_EN.md">English</a> · <b>日本語</b>
</p>

<div align="center">

**Kipfel 猫ちゃんと、より多くのクリエイターのために 🐾**

`MIT · Unity 2022.3 LTS+ · Editor-only · Zero runtime deps · Made with care`

</div>
