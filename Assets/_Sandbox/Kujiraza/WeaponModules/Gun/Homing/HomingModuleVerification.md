# #170 ホーミングモジュール検証記録

最終更新日：2026-09-29

## 文書の位置づけ

本書は、#170 ホーミングモジュールと、同モジュールから使用する E-11 ホーミングレーザー軌跡の検証結果を記録する。

検証は `Assets/_Sandbox/Kujiraza/WeaponModules/Gun/Homing/HomingModuleGameplayTest.unity` を用いた Unity Editor の Play Mode で実施した。

コードのコンパイル、Editor 上のランタイム確認、描画確認、Quest 実機確認は別の確認層として記録する。

| 表記 | 意味 |
|---|---|
| 確認済み | 指定した条件で実行し、期待した結果を確認した。 |
| 静的確認 | ファイル、参照、設定、またはログを読み取り、実行結果とは別に確認した。 |
| 未確認 | 今回の検証条件では確認していない。 |
| 既知の制限 | 現在の実装仕様として未対応である。 |
| VISUAL_REVIEW_PENDING | 描画経路は確認したが、最終的な見た目の良し悪しは評価していない。 |
| DEVICE_UNVERIFIED | Quest 実機では確認していない。 |

## 現在の判定

### 確認済み

- Unity コンパイルは成功している。
- Production prefab の参照検証は 32 件すべて成功している。
- 10 秒間の連射数は 102 発で、指定範囲の 95〜105 発に収まっている。
- 連射を継続しても、ホーミング弾の総インスタンス数は 3 個から増加しない。
- 飛行中のホーミング弾は銃の子にならず、銃の移動に引きずられない。
- `G` による銃の無効化と `P` による Title 遷移の後に、弾と E-11 軌跡が残らない。
- 初回発射時の Overlap は、コンボ不可対象を含めて通常の命中経路へ接続されている。
- E-11 軌跡は飛行中の弾 1 発につき 1 本生成され、弾の終了後に解放されて非表示になる。
- 0.1 秒押下と 1 秒解除を繰り返した場合、押し始めは毎回 1 発になる。
- 見た目の確認では、弾頭、軌跡、銃口からの始点、終了後の残留なしを確認した。

### 未確認または一部確認

- 実際の VR コントローラーで手を振った場合の見た目は未確認である。
- Quest 実機での性能、描画、入力は未確認である。
- 最寄り対象の選択、再ロック、障害物による遮蔽切替は個別条件で未確認である。
- 描画経路は確認済みだが、エフェクトの最終的な美観は `VISUAL_REVIEW_PENDING` とする。

### 既知の制限

敵の出現演出中または死亡演出中を除外する判別は、利用可能な公開 API がないため未実装である。
この制限は別 Issue で対象 API を整備することを提案する。

## 組み込み内容

- E-11 の `HomingLaserEffect` を GunWeapon 所有の型付き Production prefab として組み込んだ。
- `HomingLaserEffect.prefab` を `EffectBuildValidator` の必須 Production prefab に登録した。
- 飛行中のホーミング弾を銃の子にせず、ワールド空間で移動させるようにした。
- 飛行中とプール待機中の弾を追跡し、無効化、破棄、フェーズ終了時に確実に掃除するようにした。
- 発射成功後にアクティブ弾を追跡し、掃除処理ではスナップショットを使って無限ループを防止した。
- 発射間隔の境界値で発射数が遅れないように浮動小数誤差を吸収した。
- 発射直後の対象内側判定を `OverlapSphere` で行い、通常の命中経路へ接続した。
- ホーミング弾の発射位置をモジュール位置ではなく `FireContext.Origin` に統一した。
- `HomingModule` prefab から不要な `MuzzlePoint` を削除した。
- `Homing.asset` の説明文を「最寄りの敵を追尾するホーミング弾を射出。」に変更した。

## 検証シーン

### 配線

`HomingModuleGameplayTest.unity` は、Kujiraza の既存武器モジュール Sandbox を基にした検証シーンである。

本番の `GameSystem`、`PlayerRig`、`GameManager.RequestUpgrade`、`WeaponModuleHost`、`PlayerInput`、`GunWeapon`、`IDamageable` を使用する。

発射操作は左クリックまたは左トリガーで行い、銃側の private メソッドや `PlayerInput` の状態は直接操作しない。

### 操作

| 操作 | 内容 |
|---|---|
| `U` | ホーミング強化を取得する。再取得は stack 経路を使用する。 |
| `L` | レーザー強化を取得する。 |
| `R` | 標的 HP と命中数をリセットする。 |
| `A` | 標的列を銃口へ整列する。 |
| `G` | 銃を無効化または再有効化する。 |
| `P` | Title と InStage を切り替える。Title 遷移では弾と強化をリセットする。 |
| `F9` | 状態を Console に記録する。 |

シーンには、正面の複数 Collider 標的、左右の標的、射程外標的を配置している。

## 操作手順

1. `HomingModuleGameplayTest.unity` を開いて Play Mode を開始する。
2. `U` でホーミング強化を取得する。
3. 左クリックまたは左トリガーで発射し、追尾、命中、HP、コンボの変化を確認する。
4. `L` でレーザー強化を取得し、E-11 軌跡の生成と解放を確認する。
5. `G` で銃を無効化して再有効化し、飛行中の弾と軌跡が残らないことを確認する。
6. `P` で Title に遷移し、飛行中の弾と軌跡が残らないことを確認する。
7. `F9` で Console の状態を採取する。

## 再実行可能な Editor 検証

検証コードは `Assets/_Sandbox/Kujiraza/WeaponModules/Gun/Homing/Editor/HomingModuleVerification.cs` にある。

1. `HomingModuleGameplayTest.unity` を開く。
2. Play Mode を開始する。
3. `U` でホーミング強化を取得する。
4. 自動検証を実行し、Console の `HomingModule` 結果を確認する。
5. `failures=0`、10 秒発射数、プール数、押し始めの発射数、初期 Overlap 命中数を記録する。
6. 自動検証終了後に Play Mode を停止し、Console のエラーを確認する。

## 確認項目と結果

| 確認項目 | 判定 | 記録 |
|---|---|---|
| 強化取得と発射体設定 | 確認済み | UpgradeData 経由で装着し、発射間隔、ダメージ、発射体設定を確認した。 |
| 10 秒間の発射数 | 確認済み | 102 発。許容範囲 95〜105 発。 |
| プールの増殖 | 確認済み | 継続連射前後で総インスタンス数 3 個から 3 個。 |
| ダメージと HitContext | 確認済み | 2 ダメージを観測した。 |
| 初期 Overlap | 確認済み | `BuildsCombo=false` の対象を含め、初期 Overlap 命中を観測した。 |
| `ShotSpec.Origin` | 確認済み | `FireContext.Origin` と誤差 1e-4 以内で一致した。 |
| 銃移動からの独立 | 確認済み | `GunWeapon` を 5 m 移動しても飛行弾が追従しなかった。実際の手振りは未確認。 |
| `G` 後の掃除 | 確認済み | 飛行中とプール待機中の弾、E-11 軌跡が残らなかった。 |
| `P` 後の掃除 | 確認済み | Title 遷移後に弾が残らず、軌跡は停止して非表示になった。 |
| E-11 軌跡の対応 | 確認済み | 飛行弾 1 発につき軌跡 1 本を確認した。 |
| E-11 軌跡の解放 | 確認済み | 弾の終了後に軌跡が解放され、非表示になった。 |
| E-11 軌跡の再利用 | 確認済み | 30 秒連続射撃で総インスタンス数 10。上限 32 以内で増加が止まった。 |
| 軌跡 prefab 未設定 | 確認済み | 意図的に参照を外した場合、エラー 1 回で発射は継続した。これは検証用の意図的エラーである。 |
| 押し直し時の初回発射 | 確認済み | 0.1 秒押下と 1 秒解除を 3 回繰り返し、`1,1,1` 発だった。 |
| 最寄り選択と再ロック | 未確認 | 個別の対象選択条件と再ロック条件は未確認である。 |
| 障害物命中 | 未確認 | 遮蔽切替を独立した条件では未確認である。 |
| 出現中または死亡演出中の敵の除外 | 既知の制限 | 判別用の公開 API がないため未実装である。 |

## 検証結果

### コンパイル

Unity 6000.4.2f1 で最終ソース変更後の再コンパイルに成功した。

`recompile_status` は `status=completed`、`failed=false`、`errors=[]` だった。

### ビルド前参照検証

`Tools/Effect Build Safety/Validate Production Prefab References` を実行した。

`[EffectBuildValidator] OK: 本番エフェクト関連 prefab 32 件の参照はすべて設定済みです。` を確認した。

### Play Mode

最終結果は `failures=0` だった。

記録値は `10sShots=102`、`pool=3->3`、`pulseShots=1,1,1`、`initialOverlapHits=11` である。

### Console

通常のコンパイル経路と通常のランタイム経路でエラーは発生しなかった。

軌跡 prefab 未設定テストでは、欠落参照を通知する意図的なエラーを 1 回記録した。

### 描画

単体プレビューとゲーム経路の両方で、弾頭、軌跡、銃口からの始点、弾終了後の残留なしを確認した。

最終的な見た目の良し悪しは評価していないため、判定は `VISUAL_REVIEW_PENDING` とする。

### Quest 実機

Quest 実機での確認は実施していないため、判定は `DEVICE_UNVERIFIED` とする。

## origin/integration 取り込み後の確認

2026-09-29 に `origin/integration` を `feat/170-homing-item` へマージした。

### コンパイル

Unity 6000.4.2f1 で再コンパイルし、`status=completed`、`failed=false`、`errors=[]` を確認した。

### ビルド前チェック

`Tools/Effect Build Safety/Validate Production Prefab References` を実行した。

`HomingLaserEffect.prefab` と `ShotgunMuzzleEffect.prefab` を含む 34 件の参照検証に成功した。

### ホーミングの Play Mode

`HomingModuleGameplayTest.unity` の自動検証を再実行し、`failures=0` を確認した。

記録値は `10sShots=102`、`pool=3->3`、`pulseShots=1,1,1`、`initialOverlapHits=11` である。

### ショットガンの Play Mode

`ShotgunModuleGameplayTest.unity` の自動検証を実行し、`[ShotgunVerification] PASS` を確認した。

ペレット 8 発の命中、ペレットごとのダメージ、コンボ、`OnHit`、E-9 銃口エフェクトの再利用、無効化時の掃除、レーザー併用を確認した。

### 両モジュールの併用

ショットガン強化とホーミング強化を同時に取得した状態で `GunWeapon.Fire` を実行した。

発射間隔 `0.25` 秒が返り、例外なく処理が完了した。

### Console

検証後に Console の Error 件数は 0 件だった。

SRP と Oculus Haptics に関する既存の Warning は出力されたが、今回のマージによる例外、コンパイルエラー、Shader エラーは確認されなかった。

### 描画

E-9 銃口エフェクトはショットガン自動検証内で生成、再利用、無効化時の掃除を確認した。

マージ後のホーミング弾と E-11 軌跡については、既存の描画確認結果を引き継ぐ。

Quest 実機と実際の VR 手振りによる描画確認は未実施である。

## E-11 軌跡エフェクトのプレビュー例外

`HomingLaserEffect` は `internal void ApplyEditorPreview(float progress)` を実装せず、共通の `EffectPreviewReplayButton` にも対応しない。
これは `docs/effects/effect-rules.md` §6 の例外である。

理由は、飛行中の弾の Transform を毎フレーム追従して軌跡を伸ばすエフェクトであり、進行度 0〜1 だけでは見た目を再現できないためである。

単体の確認には `Assets/_Sandbox/Kujiraza/Effects/E-11/Preview/HomingLaserPreview.unity` を使用する。
ゲーム経路の確認には `HomingModuleGameplayTest.unity` を Play して使用する。

ルール文書は今回改訂しない。
同じ種類の追従型エフェクトが増えた時点で、§6 への例外追記を検討する。

## 未確定事項と次回の確認

- Quest 実機で弾の軌道、軌跡の視認性、性能、入力を確認する。
- 実際の VR 手振りで、飛行弾が銃の動きに引きずられないことを確認する。
- 最寄り対象の選択、再ロック、障害物による遮蔽切替を個別条件で確認する。
- 出現演出中と死亡演出中の敵を除外するための公開 API を別 Issue で検討する。
- `VISUAL_REVIEW_PENDING` の見た目評価を実施する。

## 参照

- `Assets/_Sandbox/Kujiraza/WeaponModules/Gun/Homing/HomingModuleGameplayTest.unity`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Gun/Homing/Editor/HomingModuleVerification.cs`
- `Assets/_Project/Scripts/Player/Modules/HomingModule.cs`
- `Assets/_Project/Prefabs/Player/Module/HomingModule.prefab`
- `Assets/_Project/Prefabs/Effects/Gun/HomingLaserEffect.prefab`
- `Assets/_Sandbox/Kujiraza/Effects/E-11/Preview/HomingLaserPreview.unity`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Gun/ChainLightning/ChainLightningGameplayVerification.md`
- `docs/effects/effect-rules.md`
