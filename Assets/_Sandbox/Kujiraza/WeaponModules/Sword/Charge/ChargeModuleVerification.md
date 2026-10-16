# #167 チャージ斬撃モジュール検証

## 対象

- Issue: #167
- Branch: `feat/167-charge-slash-item`（`integration` 起点）
- 検証シーン: `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Charge/ChargeModuleGameplayTest.unity`
- UpgradeData: `Assets/_Project/Data/Upgrades/Charge.asset`
- Module prefab: `Assets/_Project/Prefabs/Player/Module/ChargeModule.prefab`
- Projectile prefab: `Assets/_Project/Prefabs/Player/Module/ChargeSlashProjectile.prefab`
- Editor verifier: `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Charge/Editor/ChargeModulePlayModeVerification.cs`
- 関連Effect: E-3（飛翔斬撃）、E-10（チャージ中・発射時の表示）

仕様の根拠は Issue #167、Issue #51、ユーザーからの追加説明、および `docs/M1実装設計ガイド.md` とする。

## 仕様

| 項目 | 仕様 |
|---|---|
| 対象武器 / socket | Sword / `grip`。Gunには装着しない |
| 入力 | 右トリガーを保持してチャージする |
| 発射契機 | チャージ後、剣のスイングが始まったとき |
| Stage 0 | 1秒未満。チャージ斬撃を発射しない |
| Stage 1 | 1秒以上2秒未満。40ダメージ、射程20m |
| Stage 2 | 2秒以上。80ダメージ、射程30m |
| 飛翔 | `PlayerRig.transform.forward` 方向、速度30m/s、判定半径1m |
| 斬撃面 | 剣を振った方向に合わせる |
| ダメージ | `IDamageable` に `DamageType.Sword` で適用し、対象ごとに1回 |
| コンボ | `BuildsCombo == true` の対象だけ加算する |
| Stack | 効果量は未確定。同じUpgradeの再取得では既定の `OnStack` no-op |

## 検証シーン

- シーンはSwordの録画モーション用テンプレートをUnity Editor APIで複製して作成した。
- コントローラーにはChargeのUpgradeDataを設定し、Charge入力の録画注入を有効にしている。
- 標的は `WeaponModuleTestTarget` を使う。自動検証では敵扱いの標的1体を有効にし、スイング起点から `PlayerRig.forward` へ4mの位置に移動する。
- 検証は `GameManager.RequestUpgrade()`、`WeaponModuleHost`、`SwordWeapon`、実録画スイング、`IDamageable.TakeDamage()` を通す。
- 自動検証は `Swing#4` を再生する。ChargeHeldを検証中保持し、最大チャージ秒数をStage 1用に10秒、Stage 2用に2秒へ設定する。

## 操作一覧

| 操作 | 内容 |
|---|---|
| 右トリガー | ChargeHeld入力。Editorでは右マウスボタンでも入力可能 |
| `U` | Charge Upgradeを適用。再取得はStack経路 |
| `R` | 標的HPと命中数をリセット |
| `T` | 標的の表示切替 |
| `G` | Swordの有効・無効切替 |
| `P` | Title / InStage切替 |
| `F9` | 状態SnapshotをConsoleへ出力 |
| `F1`〜`F8`、`Tab`、`[` / `]` | 録画区間の選択・切替 |
| `Space` / `Enter` | 区間再生 / 全区間再生 |
| `L` / `Pause` / `Backspace` | ループ切替 / 一時停止 / 再生解除 |

## 再現手順

1. `ChargeModuleGameplayTest.unity` を開いてPlay Modeに入る。
2. `Tools > Weapon Modules > Verify Charge Module (Play Mode)` を実行する。
3. 検証中は手動キーや録画再生操作を入力しない。
4. Consoleの `[ChargeModuleVerification] PASS` と `%TEMP%/ChargeModuleVerification/verification.txt` を確認する。
5. 検証後にPlay Modeを停止する。

手動で確認する場合は、`U` でUpgradeを適用し、右トリガーを保持してから録画スイングを再生する。期待値はStage 1で40、Stage 2で80のダメージ、1秒未満では飛翔斬撃なし。チャージ時間の境界と1秒未満の不発は未確認。

## 自動検証項目

検証入口は `ChargeModulePlayModeVerification.Run(outputDirectory)`。検証結果は `%TEMP%/ChargeModuleVerification/verification.txt` に書き出す。

| 区分 | 確認内容 |
|---|---|
| Phase | `GameManager` が `InStage` であること |
| Upgrade | 公開Upgrade経路で適用し、ChargeModuleがSwordに装着されること |
| 武器種 | GunにはChargeModuleが装着されないこと |
| Swing start | `SwordSwingDetector.OnSwingStarted` が発火すること |
| 飛翔斬撃 | スイング起点、`PlayerRig.forward`、標的位置のSphereCast診断と飛翔体生成 |
| Stage 1 | 実標的へのダメージが40、`DamageType.Sword` であること |
| Stage 2 | 実標的へのダメージが80、`DamageType.Sword` であること |
| 後処理 | 入力注入、録画再生、`Time.captureDeltaTime`、`Application.runInBackground` を復元すること |

## 確認結果

Unity 6000.4.2f1で再コンパイル後、Charge専用Play Mode検証を実行した。自動検証の最終結果は `PASS`。

| 確認項目 | 判定 | 観測結果 |
|---|---|---|
| 再コンパイル | 確認済み | `failed=false`、コンパイルエラーなし |
| Upgrade / Sword装着 | Play Mode確認済み | ChargeModuleを確認 |
| Gunへの非装着 | Play Mode確認済み | ChargeModuleなし |
| スイング開始・飛翔体生成 | Play Mode確認済み | Swing startイベントと飛翔体を確認 |
| Stage 1 | Play Mode確認済み | 標的へ40ダメージ、`DamageType.Sword` |
| Stage 2 | Play Mode確認済み | 標的へ80ダメージ、`DamageType.Sword` |
| 飛翔方向・標的判定 | Play Mode確認済み | `PlayerRig.forward` 前方のSphereCastで標的を検出 |
| 最終Snapshot | Play Mode確認済み | `InStage`、ChargeModule装着、標的HP 99920 |
| E-3 / E-10の描画 | 未確認 | 実行時画像比較は未実施 |
| Quest / 実コントローラー | 未確認 | 実機では未検証 |

検証ログでは、Swing#4の起点が `(-0.01, 1.36, -0.27)`、`PlayerRig.forward` が `(0, 0, 1)`。標的を前方4mに置いたSphereCastが成功し、Stage 1 / Stage 2の実ダメージを確認した。

Unityへの検証起動要求はPipelineの5秒メインスレッド制限でタイムアウトしたが、Editor上で開始済みの検証は継続し、Stage 1、Stage 2、最終 `PASS` を記録した。この起動要求に対応するPipelineエラーがConsoleに1件ある。検証コードの例外とは区別して扱う。

## 未確認・非対象

- 1秒・2秒ちょうどの境界、1秒未満の不発。
- 無チャージ時の通常スイング、1回の飛翔体が複数標的・複数Colliderへ与えるダメージと重複抑止。
- 障害物（`BuildsCombo == false`）へのダメージとコンボ加算方針。
- Upgrade再取得、Phase/session reset、Sword無効化・再有効化、繰り返し再生時の状態とEffect数。
- E-3の飛翔斬撃とE-10のチャージ表示。斬撃面が録画スイング方向に一致するかの画像比較。
- Stackの効果量は仕様未確定。
- #204の `RightTriggerHeld` は対象外。Charge入力は `ChargeHeld` として扱う。

## 参照

- Issue #167「ため攻撃モジュール」
- Issue #51「モジュールの装着と発動」
- `docs/M1実装設計ガイド.md`
- `Assets/_Project/Scripts/Player/Modules/ChargeModule.cs`
- `Assets/_Project/Scripts/Combat/ChargeSlashProjectile.cs`
- `Assets/_Project/Scripts/Combat/SwordWeapon.cs`
- `Assets/_Project/Scripts/Player/PlayerInput.cs`
- `Assets/_Project/Data/Upgrades/Charge.asset`
- `Assets/_Project/Prefabs/Player/Module/ChargeModule.prefab`
- `Assets/_Project/Prefabs/Player/Module/ChargeSlashProjectile.prefab`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Shared/MotionPlayback/ControllerRecordingPlayer.cs`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Templates/SwordModuleGameplayTest_Template.unity`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Charge/Editor/ChargeModulePlayModeVerification.cs`
