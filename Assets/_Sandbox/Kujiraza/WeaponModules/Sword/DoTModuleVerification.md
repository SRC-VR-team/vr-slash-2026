# DoTModule 検証記録

## 概要

- Issue: #165 継続ダメージ（裂傷）モジュール
- ブランチ: `feat/165-laceration-item`
- 剣の命中で、5%の確率で敵に裂傷（継続ダメージ）を付与する。
- 裂傷が成功した命中だけ、斬撃エフェクト（E-1/E-2）を出さずにE-6（裂傷エフェクト）に置き換える。失敗した命中は通常どおりE-1/E-2。
- 確認環境: Unity 6000.4.2f1 のEditor Play Mode。Quest実機は未確認。

## 仕様

| 項目 | 値 |
|---|---|
| 対象武器 | Sword（Gunでは付与しない） |
| 装着ソケット | `grip` |
| 発動確率 | 命中ごとに5%（`_activationChance` = 0.05） |
| 1 Tick | 5ダメージ |
| Tick間隔 | 1.5秒 |
| 持続時間 | 12秒（8 Tick・合計40ダメージ） |
| 再付与 | スタックしない。即時Tickせず、Tickの刻みを保ったまま終了時刻を再付与時点から12秒へ延長 |
| `OnStack` | スタック倍率が未確定のため、何もしない |

- 撃破済みの敵、障害物、`IStatusReceiver` 非対応の対象では抽選しない。斬撃エフェクトも置き換えない。
- E-6は裂傷を受け付けた瞬間（初回・再付与）に1回再生し、約0.8秒で止まる。Tickごとには再生しない。
- E-6は命中点ではなく、標的の視点側の面の少し手前に置き、視点（`Camera.main`）へ向ける。命中点は標的の内部になることがあり、そのままだと深度で隠れるため。

## 実装の要点

斬撃エフェクトは `SwordWeapon.Resolve` 内で、モジュールの `OnHit` より先に再生される。
そのため置き換えるかどうかを、エフェクト側から先に問い合わせる形にしている。

1. `SwordSlashEffectPlayer` が命中時に、装着中モジュールの `ISlashEffectReplacer.ReplacesSlashEffect(target)` を呼ぶ。
2. `DoTModule` はここで抽選し、結果を「同じフレーム・同じ標的」に限って保持する。
3. 置き換える場合、`SwordSlashEffectPlayer` はE-1/E-2を出さずに `EffectReplaced` を通知して終わる。
4. 続く `DoTModule.OnHit` は保持した結果を使う。成功なら `ApplyStatus` し、`EnemyHealth` がE-6を再生する。

問い合わせがない経路（エフェクトプレイヤーなし等）では、`OnHit` の時点で抽選する。

### 変更ファイル

本番（`Assets/_Project`）

| ファイル | 内容 |
|---|---|
| `Scripts/Player/Modules/DoTModule.cs` | 新規。抽選・付与・置き換え判定 |
| `Scripts/Core/ISlashEffectReplacer.cs` | 新規。斬撃エフェクトを置き換えるモジュールのインターフェース |
| `Scripts/Core/IStatusReceiver.cs` | `IStatusAcceptor`（状態異常を今受け付けられるか）を追加 |
| `Scripts/Enemy/EnemyHealth.cs` | 裂傷の受け付け・Tick・再付与・E-6再生、`IStatusAcceptor` 実装 |
| `Scripts/Combat/SwordSlashEffectPlayer.cs` | 置き換え問い合わせと `EffectReplaced` イベントを追加（**剣の共有部品**） |
| `Scripts/Combat/LacerationEffectPlayer.cs` | 新規。E-6のプール再生と、標的手前への配置 |
| `Scripts/Effects/Enemy/Laceration/`、`Scripts/Shaders/Laceration.shader` | E-6本体（Sandboxから本番へ移動） |
| `Prefabs/Effects/Enemy/LacerationEffect.prefab` | E-6 Prefab |
| `Prefabs/Player/Module/DoTModule.prefab`、`Data/Upgrades/DoT.asset`、`Catalogs.asset` | モジュールPrefabとUpgrade登録 |
| `Prefabs/Player/PlayerRig.prefab` | `LacerationEffectPlayer` を追加 |
| `Editor/Effects/EffectBuildValidator.cs` | E-6をビルド前チェックに追加 |

Sandbox（`Assets/_Sandbox/Kujiraza`）

| ファイル | 内容 |
|---|---|
| `WeaponModules/Sword/DoT/` | DoT検証シーン、コントローラー、Editor verifier |
| `WeaponModules/Shared/Templates/WeaponModuleTestTarget.cs` | 障害物フラグ `IsObstacle`、状態異常の受け付け、`IStatusAcceptor` 実装（**全モジュール共通の標的**） |
| `WeaponModules/Sword/Templates/`・`Drain/`・`Revenge/`・`SlashEffect/` の各シーン、`RevengeModuleSceneBuilder.cs` | Target 6に `IsObstacle=true` を設定 |
| `Effects/E-6/` | E-6の本番移動に合わせてRuntimeを削除し、プレビューを本番参照へ変更 |

## 検証シーン

- シーン: `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/DoT/DoTModuleGameplayTest.unity`
- 起点: `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Templates/SwordModuleGameplayTest_Template.unity`
- コントローラー: `DoTModuleGameplayTestController`
- Editor verifier: `DoT/Editor/DoTModuleVerification.cs`
- 標的: 6体。Target 1〜5は敵、Target 6は障害物（`IsObstacle=true`、`BuildsCombo=false`）。
- 標的の配列順: Target 4, Target 1, Target 2, Target 5, Target 3, Target 6（自動検証の表の列順）

### 操作

| キー | 内容 |
|---|---|
| F1〜F8 / Tab | 録画モーションの区間再生 |
| `[` / `]` | 区間移動 |
| Space / Enter | 再生 / 全区間再生 |
| L / Pause / Backspace | ループ / 一時停止 / リリース |
| U | `GameManager.RequestUpgrade()` 経由でDoTを装着 |
| R | 標的をリセット |
| T | 標的の表示切替 |
| G | Swordの有効・無効切替 |
| P | Title / InStage切替 |
| F9 | Snapshot出力 |

## 自動検証

Play Mode中に `Tools > Weapon Modules > Verify DoT Module (Play Mode)` を実行する。
確率は検証の中で0 / 1 / 0.3に固定するため、`_activationChance` の設定値（0.05）は結果に影響しない。

結果: **PASS**（2026-10-09、E-6の配置変更後に再実行）

| 区分 | 確認内容 | 結果 |
|---|---|---|
| 装着経路 | InStageで、公開Upgrade経路（`U` 相当）からDoTを装着 | OK |
| Tick | 1.5秒間隔・5ダメージを8回、12秒後に合計40ダメージで終了。8 Tickでコンボ+8 | OK |
| 再付与 | 即時Tickなし、Tickの刻みを維持して延長（延長分込み合計45ダメージ） | OK |
| 武器フィルタ | Swordのみ付与、Gunでは付与なし | OK |
| 障害物 | Target 6は直接付与・全区間とも付与0、確率1でも置き換えなし | OK |
| 発動確率 | 確率0で付与・置き換えなし、確率1で両方あり | OK |
| 確率の分布 | 確率0.3・シード固定400回で成功116回（0.29）、置き換え判定と実際の付与の不一致0 | OK |
| 斬撃置き換え（録画） | TriggerHold 8区間＋Swing 27区間を確率1で2周、確率0で1周。確率1では全区間で置き換え数＝DoT付与数、敵標的のE-1は0、障害物はE-1。確率0では同じ命中数でE-1のみ・付与0 | OK |
| E-6 | 付与時・再付与時に再生し0.8秒後に停止、プール数不変 | OK |
| 寿命 | 対象の無効化・再有効化でDoT解除、DoTで撃破後に停止、対象破棄後に参照解放 | OK |
| 重複・再初期化 | 同じUpgrade再適用・Sword再有効化でモジュール1個のまま。GameOver→Titleで解除され、再開後に再装着可 | OK |
| 決定性・増殖 | 確率1の2周で命中表が一致、周ごとのシーンオブジェクト数一致、PlayerRig不動 | OK |

静的確認

- `Catalogs.asset` にDoTを登録し、`DoT.asset` が `DoTModule.prefab` を参照している。
- `PlayerRig.prefab` の `LacerationEffectPlayer` が本番の `LacerationEffect.prefab` を参照している。
- コンパイル成功、コンソールエラー0。

E-6の深度隠れ（作業者の描画確認）

- Play Mode中に同じ条件で撮影して比較した。旧配置ではE-6が標的の箱に埋もれ、外にはみ出た部分だけが見えた。新配置では標的の手前に表示される（Target 1：手前面 z=0.895、E-6 z=0.858）。

## レビュワー確認依頼（見た目）

見た目の最終判断はレビューで行う。

1. 検証シーンをPlayし、`U` でDoTを装着して録画区間を再生する。
2. 確率5%では置き換えがほとんど出ないので、Play中にHierarchyで `DoTModule(Clone)`（剣の `grip` ソケット配下）を検索して選び、Inspectorで `_activationChance` を1にする（Play終了で元に戻る）。
3. 次の点を確認する。
   - 敵標的（Target 1〜5）への命中でE-1/E-2が出ず、E-6だけが出ること
   - 障害物（Target 6）への命中ではE-1/E-2が出ること
   - E-6が標的に隠れず手前に見えること
   - E-6の大きさ（現状、幅は約1.5m。0.25mの標的をほぼ覆う）と向きが妥当か

## 未確認・非対象

- Quest実機・実コントローラーでの動作と見え方
- 剣の共有部品（`SwordSlashEffectPlayer`、`WeaponModuleTestTarget`）を変更した後の、Drain・Revenge・SlashEffect各シーンの自動検証の再実行
- `DoTModule.prefab` の仮ビジュアル（Renderer/MeshFilterなし。E-6はPlayerRig側で再生）
- DoTで撃破したときの切断表示
- DoTのスタック倍率
- `Main.unity` と `ProjectSettings/EditorBuildSettings.asset`

## 参照

- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/DoT/`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Templates/`
- `Assets/_Project/Scripts/Player/Modules/DoTModule.cs`
- `Assets/_Project/Scripts/Combat/SwordSlashEffectPlayer.cs`
- `Assets/_Project/Scripts/Combat/LacerationEffectPlayer.cs`
- `Assets/_Project/Scripts/Enemy/EnemyHealth.cs`
- `Assets/_Project/Data/Upgrades/DoT.asset`
