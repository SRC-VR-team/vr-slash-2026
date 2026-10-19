# #166 SwordExplosion モジュール検証

## 対象

- Issue: #166「剣の爆発モジュール」
- Branch: `feat/166-explosion-slash-item`（`integration` 起点）
- 検証シーン: `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Explosion/SwordExplosionGameplayTest.unity`
- UpgradeData: `Assets/_Project/Data/Upgrades/SwordExplosion.asset`
- Module prefab: `Assets/_Project/Prefabs/Player/Module/SwordExplosionModule.prefab`
- Editor verifier: `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Explosion/Editor/SwordExplosionModuleVerification.cs`

## 仕様

| 項目 | 仕様 |
|---|---|
| 対象武器 / socket | Sword / `grip` |
| 爆発の基礎値 | 直撃120、範囲40、半径2m、クールダウン3秒 |
| 発動 | クールダウン終了後、剣のスイング中に最初の敵へ直撃したとき1回 |
| ダメージ補正 | HP低下時の倍率を直撃・範囲の両方に適用。HP20%ではRevengeの1.5倍 |
| 範囲対象 | 直撃対象以外のDamageableレイヤー上の対象。複数Colliderは対象ごとに1回 |
| ダメージ種別 | 剣の直撃はSwordWeapon経由。範囲ダメージは `DamageType.Explosion` |
| 空振り / cooldown | 空振りでは発動・消費しない。発動した命中から3秒間は通常斬撃 |
| 重複取得 | 同じ強化の再取得で効果を加算せず、モジュールも増やさない（ユーザー決定） |
| 見た目 | E-5 `GunExplosionEffect` を剣の命中点で再生し、ゲームプレイと同じ半径を渡す |
| 仮パーツ | 赤い `ExplosionCore` はPrefabに残して非表示 |

仕様の根拠は Issue #166、Issue #51、`docs/M1実装設計ガイド.md` §7、およびユーザー確認事項とする。

## 検証シーン

- Sword共通テンプレートから作成した録画モーション検証シーンを使用する。
- `GameManager.RequestUpgrade()` から `WeaponModuleHost` を通してUpgradeDataを適用する。
- Target 1〜5は敵、Target 6は障害物（`BuildsCombo=false`）。Target 2には追加Colliderがある。
- HP20%に設定し、Revengeを先に取得してからSwordExplosionを適用する。SwordExplosionを再取得し、単一インスタンスを確認する。

### 操作

| キー | 内容 |
|---|---|
| F1〜F8 / Tab | 録画区間を選択・切替 |
| `[` / `]` | 区間移動 |
| Space / Enter | 区間再生 / 全区間再生 |
| L / Pause / Backspace | ループ切替 / 一時停止 / 再生解除 |
| U | SwordExplosionを本番Upgrade経路で取得 |
| R / T | 標的リセット / 表示切替 |
| G / P | 剣の有効切替 / Title・InStage切替 |
| F9 | SnapshotをConsoleへ出力 |

## 再現手順

1. `SwordExplosionGameplayTest.unity` を開いてPlay Modeに入る。
2. `U` でSwordExplosionを取得し、剣の `grip` への装着を確認する。
3. 録画区間を再生し、HP20%・Revenge装着時の直撃180、範囲60を確認する。
4. 再取得してもSwordExplosionModuleが1個のままであることを確認する。
5. `Tools > Weapon Modules > Verify Sword Explosion Module (Play Mode)` を実行する。
6. `[SwordExplosionVerification] PASS` と撮影された爆発フレームを確認する。

## 自動検証

全録画区間を2周し、ダメージ・範囲攻撃・エフェクト再生・決定性を確認する。

| 区分 | 確認内容 |
|---|---|
| 装着 | 公開Upgrade経路、Swordのsocket、同一Upgrade再取得後の単一インスタンス |
| ダメージ | HP20%・Revenge適用下で直撃180、範囲60。直撃対象以外への範囲ダメージ |
| 発動条件 | クールダウン中は通常ダメージ、空振りではダメージ・爆発エフェクトともに発生しない |
| 対象処理 | 直撃と範囲の重複上限、複数Colliderの重複抑止、障害物のコンボ方針 |
| エフェクト | 命中点・半径の一致、再生中であること、同一インスタンスの再利用 |
| Prefab | 仮赤パーツ `ExplosionCore` が非表示であること |
| 決定性・寿命 | 2周の命中表一致、周回間のシーンオブジェクト数不変、PlayerRig位置不変 |

## 確認結果

Unity 6000.4.2f1で再コンパイル後にPlay Mode自動検証を実行し、最終結果は **PASS**。

| 確認項目 | 判定 | 観測結果 |
|---|---|---|
| UpgradeData適用・再取得 | Play Mode確認済み | 本番経路で適用、SwordExplosionModule 1個 |
| HP低下時ダメージ | Play Mode確認済み | 直撃180、範囲60（Revengeの1.5倍） |
| 爆発・クールダウン | Play Mode確認済み | 有効命中で発動、クールダウン中は通常ダメージ、空振りで未発動 |
| 直撃・範囲対象 | Play Mode確認済み | SwordWeaponの直接ヒットと、範囲のExplosionダメージを確認。追加Colliderの二重適用なし |
| 爆発エフェクト | Play Mode確認済み | 通知時に再生中、命中点・半径一致、同じインスタンスを再利用 |
| 仮赤パーツ | 静的・Play Mode確認済み | `ExplosionCore` は非表示 |
| 決定性・オブジェクト数 | Play Mode確認済み | 全区間2周の命中表一致、周回間のオブジェクト数不変 |
| 描画 | Editor Game View確認済み | 爆発中の画面をTempへ撮影し、E-5表示を確認 |
| Prefab / UpgradeData / Catalog | 静的確認済み | PlayerRigのE-5参照、モジュールPrefab、UpgradeData、Catalog登録 |
| 再コンパイル / Console | 確認済み | コンパイルエラーなし、検証開始後の新規Console errorなし |
| Quest実機・実コントローラー | 未確認 | 実機では未検証 |

## 未確認・非対象

- `OnStack` はユーザー決定により空実装。重複取得で効果を加算しない。
- サウンド、Quest実機での表示・入力、他モジュールとの併用は未確認。
- 検証画像・ログはTemp出力であり、リポジトリには含めない。

## 参照

- Issue #166「剣の爆発モジュール」
- Issue #51「モジュールの装着と発動」
- `docs/M1実装設計ガイド.md` §7
- `Assets/_Project/Scripts/Player/Modules/SwordExplosionModule.cs`
- `Assets/_Project/Scripts/Combat/SwordExplosionEffectPlayer.cs`
- `Assets/_Project/Scripts/Combat/SwordWeapon.cs`
- `Assets/_Project/Scripts/Player/WeaponModuleHost.cs`
- `Assets/_Project/Data/Upgrades/SwordExplosion.asset`
- `Assets/_Project/Data/Upgrades/Catalogs.asset`
