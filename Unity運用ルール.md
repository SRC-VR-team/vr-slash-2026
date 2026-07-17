# Unity チーム開発 運用ルール

VRゲーム（銃・剣で敵を倒す / 3ステージ＋休憩区間 / Meta Quest 3 専用）
プログラマ2・3Dモデラー2・BGM1・UI1 の6人開発
Unity 6000.4.2f1

## 中心となる考え方

メインシーンを機能ごとの Prefab に分け、各 Prefab に1人のオーナーを固定する。
全員が別々のファイルを触ることでコンフリクトを構造的に防ぐ。
Prefab 同士は直接参照せず、GameManager（シングルトン）とイベントを介して疎結合に繋ぐ。

---

# Part 1. 運用ルール

## 1. 環境・前提（初日に全員そろえる）

- Unity のバージョンをパッチ単位でそろえる（6000.4.2f1）。
  `ProjectSettings/ProjectVersion.txt` をコミットして担保。
  バージョン変更は1人が実施して単独コミット→全員pull。
- Git が全員入っていて使える。`git lfs install` を各PCで1回実行
  （忘れると生バイナリを破壊的にコミットする）。
- Asset Serialization を Force Text、Version Control を Visible Meta Files に設定
  （バイナリだと `.unity` がマージ不可になる）。
- Window > Rendering > Lighting にある Generate Lighting ボタンを押さないこと。
- `.gitignore` を設定・動作確認
  （`Library/`, `Temp/`, `Logs/`, `obj/`, `Build/`, `UserSettings/`, `*.csproj`, `*.sln` を除外。Unity公式のものを使う）。
- `.gitattributes` を設定・push（内容は Part 2 に記載）。
- UnityYAMLMerge を各PCの `.git/config` に手動設定し、動作確認済み
  （設定は共有されないので各自必須。1人でも漏れるとその人のマージでシーンが壊れる）。
- Active Input Handling は Input Manager (Old) で固定。入力は OVRInput で組む。
  XR Interaction Toolkit は入れない。
  初日に `ProjectSettings.asset` をpushし、以後この設定は誰もいじらない。

## 2. シーン構成

- ワンシーン構成（`Main.unity`）。ゲーム開始から終了、再開までシーン移動しない。
- タイトル画面は同一シーン内の状態として扱う。
  タイトルUIは `UIManager.prefab` の中の1状態にして、ルート直下には置かない
  （SceneRoots を増やさない）。
- 3ステージ・休憩区間・パススルーは、ワンシーン内で `SetActive` 切り替え。
  シーン遷移させない（VRでの暗転・酔いを防ぐ）。
- 最後まで到達したら現実世界をパススルー表示
  （Camera Clear Flags をアルファ0、仮想環境を `SetActive(false)`、`OVRPassthroughLayer` 有効化。フルスクリーンのポストエフェクト＝ビネット等は強制OFF）。

### SceneRoots の凍結

ルート直下に空の親コンテナを最初に並べて固定。以後ルート直下は変化させない。

```
Main.unity のルート:
├─ ---SYSTEM---   GameSystem.prefab   (遥太)
├─ ---PLAYER---   PlayerRig.prefab    (遥太)
├─ ---STAGE---    Stage.prefab        (モデラー + プログラマ)
├─ ---ENEMY---    EnemySystem.prefab  (プログラマB)
├─ ---UI---       UIManager.prefab    (UI担当)
└─ ---AUDIO---    AudioManager.prefab (音楽担当)
```

- ルート直下への Prefab 配置・SceneRoots の変更は、メインシーンをロックした Main 担当だけが行う。
- 開発中に各自がルートへ何かを足すのは禁止。

## 3. Prefab 運用

- メインシーンのルート直下に、機能ごとに分けた Prefab を置く。
- 1 Prefab = 1オーナー。各 Prefab に事前に担当者を決め、自分の担当のみ触る。
- 編集は Prefab Mode で開いて行う
  （シーン上のインスタンスをいじると `.unity` に override が書き込まれ競合するため）。
- シーン上のインスタンスへの override は「配置座標」「意図的な個体差」だけに限定。
- Animator（`.controller`）・ScriptableObject（`.asset`）も、関連する Prefab の担当者が管理し、その人以外は触らない（特に `.controller` はマージ不能）。

### Prefab をどう分けるか（判断基準）

「同じ人が、同じ頻度で触るか」を基準にする。違うなら分ける。
同じファイルに入れると衝突しやすくなるため。

- **敵はステージと分ける**：触る人（モデラー vs プログラマ）、変更頻度（低 vs 高）、依存が違うため。同じ `Stage.prefab` に入れるとオーナーが2人になり並行作業が殺される。
- **破壊可能オブジェクトはステージ側でよい**：静的・低頻度・ロジックが軽く地形に近い性質。ただし `Destructible.prefab` としてネストPrefab化し、中身は Prefab Mode で単独編集（Stage を汚さない）。当たり判定は武器側で取り、当たった相手のタグ（Enemy / Destructible）で処理を分岐する。

### ネストPrefab の注意

- 子Prefabの大元を変えたい → 子を単独で開いて編集（全インスタンスに反映）。
- この親の中だけ変えたい → 親の中で override（意図的なときだけ）。
- パンくず表示で「今どの階層を編集しているか」を常に確認。
- Apply 時は「大元に適用」か「この親だけに適用」かを読んでから押す（大元に適用すると全インスタンスに波及）。

### フォルダ構成

```
Assets/
├─ _Project/                 ← チーム本体（機能で整理）
│   ├─ Scenes/  Main.unity   ← ロック対象
│   ├─ Scripts/  Core/ Player/ Combat/ Enemy/ UI/ Audio/
│   ├─ Prefabs/  Player/ Enemy/ System/ UI/ Stage/ Audio/
│   ├─ Materials/  Models/  Audio/  Data/
├─ _Incoming/                ← 生素材の納品置き場（メンバー名で分ける）
│   ├─ 名前/
├─ _Sandbox/                 ← 機能テスト用（BuildSettingsに絶対入れない）
│   ├─ 名前/
└─ (Meta XR SDK 等の外部パッケージ)
```

- スクリプト・Prefab は「機能名」フォルダに置く（人名フォルダにしない。担当は運用で決める）。
- 生素材（fbx / png / wav）だけ `_Incoming/メンバー名/` に置く（取り込み前の納品置き場）。

## 4. 素材の受け渡し

- モデラーは `.fbx` とテクスチャを `_Incoming/メンバー名/` に入れる。
- UI担当は `.png` / `.jpg` を `_Incoming/メンバー名/` に入れる。
- BGM担当は `.wav` / `.mp3` を `_Incoming/メンバー名/` に入れる。
- Prefab化・マテリアル設定・シーンへの組み込みは、プログラマ（Prefabオーナー）が行う。
- FBX のインポート設定は Preset で統一（`.meta` のインポート設定衝突を防ぐ）。

## 5. スクリプト（.cs）運用

### ブランチ構成（3層）

feat を直接 main にマージせず、間に `integration`（統合ブランチ）を挟む。
「軽い機能ブランチで作る → integration に集めて結合検証する → うまく行ったら main に上げる」の流れで、main が壊れる事故を構造的に防ぐ。

| ブランチ | 役割 |
|----------|------|
| `main` | 常に安定・リリース可能・ビルド可能な状態だけを置く。**壊さない。** 検証済みの `integration` からのみ更新する。 |
| `integration`（統合ブランチ） | 各自の `feat` を集約して結合検証する場。ここで「うまく行った」ものだけを main へ昇格させる。 |
| `feat/機能名` | 軽い・短命な機能ブランチ。`integration` から切って `integration` に戻す。触るのは基本 `.cs` のみ。 |

`integration` は初日に main から1本だけ作って共有し、以後は消さず使い続ける。

```bash
git checkout main
git checkout -b integration
git push -u origin integration
```

### 基本ルール

- `.cs` は最もマージしやすいファイル。厳格なロックは不要。
- スクリプトは `_Project/Scripts/機能名/` に置く。`.cs` と `.cs.meta` は必ずセットでpush。
- `.cs` の機能追加は `integration` から `feat/機能名` を切り、pushしたら **`integration` 向けに** Pull Request を送る（main には直接PRしない）。
- ブランチで触るのは基本 `.cs` のみ。Prefab / シーンをブランチに混ぜない。
- ブランチは短命に（1～2日で `integration` に戻す）。
- `integration` に集めたら結合結果を検証（コンパイル・1回Play・Consoleエラー無し）。**うまく行かなければ main には触らない。**
- `main` は常にコンパイルが通る・リリース可能な状態を保つ（検証済みの `integration` からのみ更新。壊れたコードを push しない。最低限push前にエラーがないか確認）。
- クラス名・スクリプト名の変更は参照を壊す（Missing）。
  `[SerializeField]` のフィールド名変更は保存値を飛ばす（`[FormerlySerializedAs]` で救済）。
- 巨大クラス（GameManager等）は機能ごとにファイル分割 or partial class で衝突を回避。

### ブランチのマージ手順

```bash
# 1. integration の最新から機能ブランチ（軽いブランチ）を切る
git checkout integration && git pull
git checkout -b feat/機能名

# 2. コードを書いてコミット
git push -u origin feat/機能名

# 3. GitHubで Pull Request を作成（feat/機能名 → integration）→ レビュー → Merge

# 4. integration で結合結果を検証（＝「うまく行ったか」の確認）
git checkout integration && git pull
#    Unityで開いて コンパイル / 1回Play / Console にエラーが無いか確認

# 5. うまく行ったら integration を main に統合（main は検証済みだけを受け取る）
git checkout main && git pull
git merge --no-ff integration          # または PR: integration → main
git push

# 6. 使い終わった機能ブランチを消す
git branch -d feat/機能名
```

> **ポイント**：`feat` は integration に対して短命に回す。main への昇格（手順5）は「integration が動く状態になったタイミング」でまとめて行う。うまく動かない間は main を一切触らないので、`git pull` で誰かの main が壊れることがない。

## 6. 設計ルール（疎結合）

Prefab 同士を直接 Inspector ドラッグで参照させない（override で `.unity` が汚れる）。
GameManager（シングルトン）とイベントを介して繋ぐ。

### GameManager に集約するデータ

スコア / 経験値 / レベル / HP / コンボ / 強化リスト / ゲーム状態（フェーズ）

### つなぎ方

- **「今の値が欲しい」→ シングルトン参照（pull）**：`GameManager.Instance.Score`
- **「変化した瞬間に反応したい」→ イベント（push）**：
  `OnLevelUp`, `OnHpChanged`, `OnComboChanged`, `OnUpgradeApplied`, `OnEnemyDefeated`

### 具体パターン

- **敵撃破 → スコア**：敵が `GameManager.Instance.OnEnemyDefeated()` を呼ぶ。敵はUIもScoreの中身も知らない。
- **武器強化**：UIが `GameManager.ApplyUpgrade()` に投函 → 武器が `OnUpgradeApplied` を購読して反映。UIと武器は互いを知らない。
- **敵の追跡**：敵は `GameManager.Instance.PlayerTransform` でプレイヤー位置を取得。敵はPlayer Prefabを知らない。
- **SpawnPoint**：Stage側のマーカーが起動時に名簿（Registry）へ自己登録。EnemySystem は名簿を見るだけで Stage を知らない。

### 疎結合の検証

「相手の Prefab を丸ごと消したら、自分はコンパイルエラーになるか？」
→ ならなければ疎結合。

### 神クラス対策

GameManager は窓口のみ。実処理は ScoreSystem / HpSystem / ComboSystem / UpgradeSystem / PhaseManager に分割
（1つの巨大 `GameManager.cs` に全員が書くと衝突するため）。

## 7. セーブデータ（コンフィグ・ランキング）

- コンフィグ（ビネット強度・クロスヘアON/OFF・BGM・SE音量）は PlayerPrefs で保存。
- スコアランキングは JSON（`Application.persistentDataPath` 配下）で保存。
- これらはローカル生成で Git 管理対象外（`Assets/` 配下に保存しない。ビルド後書き込めない）。
- デフォルト値は ScriptableObject で定義してもよい。
- セーブ/ロード処理のオーナーは System 担当（遥太）。
- Firestore 等クラウドは使わない
  （1台稼働・ネット依存・SDK導入コストに見合わず、「git+LFSだけ」の方針を維持）。

## 8. その他の共有ファイル

- パッケージ追加は担当を1人に決める。追加したら `manifest.json` と `packages-lock.json` を両方コミット、報告後に全員pull（同時追加は lock 衝突）。バージョンは固定（`^` や最新追従にしない）。
- メインシーンの最終調整は担当者を決め、メインシーンを排他ロックする。
- ロックは作業直前に取り、終わったら即 unlock。`git lfs locks` で誰がロック中か確認。
- 機能テストは `_Sandbox/` にシーンを作って行う。`_Sandbox/` は BuildSettings に絶対追加しない（Mainを実験で汚さない、ビルド起動シーンの事故を防ぐ）。
- push 前に `git diff` で身に覚えのない変更を確認（Play Mode中のScriptableObject書き込み、保存し忘れ、意図しない override を防ぐ）。

## 9. 担当と責務の対応表

| 機能 | Prefab | オーナー | つなぎ方 |
|------|--------|----------|----------|
| ゲーム進行・遷移・パススルー | GameSystem | （仮） | 状態を GameManager に集約 |
| スコア/経験値/レベル/HP/コンボ | GameManager | （仮） | シングルトン + イベントで公開 |
| プレイヤー・武器・強化反映 | PlayerRig | （仮） | `OnUpgradeApplied` を購読 |
| ステージ地形・休憩・破壊obj | Stage | （仮） | SpawnPoint自己登録、破壊はネストPrefab。モデラーは素材納品のみ、Prefabは作成しない |
| 敵の出現・追跡・攻撃 | EnemySystem | （仮） | GameManager経由で位置、撃破をpush |
| UIウィンドウ群 | UIManager | （仮） | データ参照 + イベント購読 |
| BGMマネージャー群 | AudioManager | （仮） | データ参照 + イベント購読 |

> UIは量が多い（経験値・強化選択・スコア・強化リスト・HP・コンボ・クロスヘア・タイトル・ビネット）。ボトルネック化しやすいので、必要ならウィンドウ単位で Prefab を分けて複数人で分担。各UIはデータ参照とイベント購読のみで、ゲームロジックは持たない。VRワールドスペースUIは通常UIと勝手が違うので早期に検証。

> オーナー割り当ては仮置き。実際のメンバーの得意分野に合わせて調整すること。

## 10. 事故ったときの対処法

### シーン / Prefab がコンフリクトした

当人同士でどちらを採用するか決める。
原則、変更量が多い方を採用、少ない方を切り捨てて手で作り直す。

```bash
git checkout --ours <file>     # 自分の版を残す場合
git checkout --theirs <file>   # 相手の版を残す場合
# ※merge中とrebase中で --ours/--theirs の意味が逆になる点に注意
git add <file> && git commit
```

### マージは通ったのに、オブジェクトが消えた / Missing (Script) / マテリアルがピンク

- `.meta` が変わっている・消えている場合は `.meta` を元に戻す。
- `.meta` を戻すときは、必ず Unity を閉じてから `git checkout` する（開いたまま戻すと Unity が再生成して GUID が変わる）。
- どうにもならないときは、その1ファイルだけ事故前のコミットに戻す。

```bash
git checkout <良かったコミット> -- <file>
```

### ロックを取り忘れて2人が同時にメインシーンを変えた

変更した人同士で話し合い、変更量が少ない方が多い方を採用し、もう一度作業しなおす。

### Library/ など無視すべき物をコミットしてしまった

```bash
git rm -r --cached Library Temp Logs obj
# .gitignore に追加
git commit -m "Remove auto-generated files"
```

### 巨大バイナリを LFS に乗せ忘れて普通にコミットした

- 直近のコミットなら `git rm --cached` で外して LFS track 後に再コミット。
- かなり前の履歴なら `git lfs migrate`。履歴が大きく変わるので事前に全員へ確認。

### 大原則

- 事故に気づいたら、まず慌ててコミット・pushしない（傷を広げない）。
- マージ・pull後は必ず目視確認：Hierarchy の欠け / Missing / ピンク / Console のエラー / 1回Play。
- 戻れる正常なコミットを常に持つ（こまめにpush、main を壊さない、大きな変更前にタグを切る）。

---

# Part 2. .gitattributes と .git/config

## .gitattributes（初日に必ず設定・push）

```gitattributes
# ===== テキスト強制（改行コードの事故防止）=====
* text=auto

# ===== Unity YAMLファイル：マージはUnityYAMLMergeに任せる =====
*.unity      merge=unityyamlmerge eol=lf
*.prefab     merge=unityyamlmerge eol=lf
*.asset      merge=unityyamlmerge eol=lf
*.mat        merge=unityyamlmerge eol=lf
*.controller merge=unityyamlmerge eol=lf
*.anim       merge=unityyamlmerge eol=lf

# ===== メインシーンだけロック可能にする =====
Assets/_Project/Scenes/Main.unity lockable

# ===== バイナリはLFS（マージ不可なので触らせない）=====
*.fbx  filter=lfs diff=lfs merge=lfs -text
*.png  filter=lfs diff=lfs merge=lfs -text
*.jpg  filter=lfs diff=lfs merge=lfs -text
*.wav  filter=lfs diff=lfs merge=lfs -text
*.mp3  filter=lfs diff=lfs merge=lfs -text
*.tga  filter=lfs diff=lfs merge=lfs -text
```

> **【重要】** `.unity` / `.prefab` に `filter=lfs` を付けてはいけない（LFSバイナリ化して Force Text と UnityYAMLMerge が無効になる）。シーン・Prefab には `merge` と `lockable` だけ付ける。

## .git/config（各PCで手動設定・共有されない）

```bash
# Windows
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver '"C:/Program Files/Unity/Hub/Editor/6000.4.2f1/Editor/Data/Tools/UnityYAMLMerge.exe" merge -p %O %B %A %A'

# Mac
git config merge.unityyamlmerge.name "Unity SmartMerge"
git config merge.unityyamlmerge.driver '"/Applications/Unity/Hub/Editor/6000.4.2f1/Unity.app/Contents/Tools/UnityYAMLMerge" merge -p %O %B %A %A'
```

---

# 配布用チートシート（Discord固定 or 印刷）

## 毎日の基本

- 作業前：`git pull`
- 作業後：`git status` で確認 → `git add` → `git commit` → `git push`

## ブランチの基本（プログラマ）

- 機能開発は `integration` から `feat/機能名` を切る
- できたら PR は **integration 宛て**（main には直接投げない）
- integration で動作確認できたら integration → main に上げる
- main は「動く状態」だけ。壊れたら全員が困る

## 鉄則

- アセットの追加/移動/リネームは必ずUnity上で（エクスプローラ禁止）
- 生素材は `_Incoming/自分の名前/` に入れる
- Mainシーンを触るときは `git lfs lock`、終わったら `git lfs unlock`
- 自分の担当Prefab以外は触らない
- 困ったら勝手に直さず、まず声をかける

## ロックコマンド

- 取得：`git lfs lock Assets/_Project/Scenes/Main.unity`
- 確認：`git lfs locks`
- 解除：`git lfs unlock Assets/_Project/Scenes/Main.unity`
