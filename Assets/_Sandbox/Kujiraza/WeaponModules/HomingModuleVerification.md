# #170 ホーミングモジュール Sandbox 検証

## 環境と経路

- シーン: `HomingModuleGameplayTest.unity`（爆発モジュールSandboxを複製して作成）
- `GameSystem` / `PlayerRig` の本番Prefab、`GameManager.RequestUpgrade`、`WeaponModuleHost`、`PlayerInput`、`GunWeapon`、`IDamageable` を使用する。
- 左クリックまたは左トリガーで射撃。銃側の private メソッドや PlayerInput の状態は直接操作しない。

## 操作

- `U`: ホーミング強化を取得（再取得はstack経路）
- `L`: レーザー強化を取得
- `R`: 標的HPと命中数をリセット
- `A`: 標的列を銃口へ整列
- `G`: 銃を無効化／再有効化
- `P`: Title／InStage切替（Title移行で弾・強化をリセット）
- `F9`: 状態をConsoleへ記録

シーンには正面の複数Collider標的、左右の標的、射程外標的を含む。Game Viewの操作表示、各標的のHP・命中数、ConsoleのSnapshotを観測する。

## 検証記録

| 項目 | 状態 | 結果 |
|---|---|---|
| シーンの本番経路・操作コントローラー | 作成 | Kujirazaの既存武器モジュールSandbox構成を複製し、Homing用に操作を差し替え |
| 強化取得・発射体Prefab設定 | PASS | 2026-09-28、Play Mode自動検証。UpgradeData経由の装着、10/s、ダメージ2、発射体Colliderなしを確認 |
| 10秒発射数 | PASS | 2026-09-28、Play Mode自動検証で102発（許容範囲95〜105） |
| プール増殖 | PASS | 2026-09-29、Play Mode自動検証で10秒連射後から継続連射後まで3→3個（飛行中＋待機中の総インスタンス数） |
| ダメージ・HitContext・非コンボ対象の初期Overlap | PASS | 2026-09-28、`Input.SimulateTouch`経由で2ダメージを観測。`BuildsCombo=false`の対象への初期Overlap命中も14回観測 |
| 発射位置（`ShotSpec.Origin`） | PASS | 2026-09-29、既知の`FireContext.Origin`を直接渡した`OnFire`で全ShotSpecが誤差1e-4以内に一致。銃口から離れたモジュール位置でも一致 |
| 銃移動からの独立 | PASS（代替確認） | 2026-09-28、Play Mode自動検証でGunWeaponを5m移動させ、飛行弾が親子追従しないことを確認。VR手を実際に振る確認は未実施 |
| G disable/re-enable後の弾掃除 | PASS | 2026-09-28、Play Mode自動検証で飛行・プール中の弾が残らないことを確認 |
| PによるTitle遷移後の弾掃除 | PASS | 2026-09-28、Play Mode自動検証で飛行弾が残らないことを確認 |
| E-11軌跡の弾対応・解放 | PASS | 2026-09-29、飛行弾1発につき再生中軌跡1本、弾の終了後に軌跡がReleaseされ非表示になることを確認 |
| E-11軌跡のG/Pライフサイクル | PASS | 2026-09-29、G無効化で軌跡インスタンスを破棄、PのTitle遷移で全軌跡をStop・非表示、復帰後に再生成することを確認 |
| E-11軌跡の30秒連続射撃 | PASS | 2026-09-29、軌跡総インスタンス数10、上限32以内で頭打ちを確認 |
| `_homingLaserEffectPrefab` 未設定 | PASS | 2026-09-29、軌跡参照をランタイムで外した場合にエラーを1回だけ記録し、ホーミング弾の発射は継続することを確認（検証用の意図的エラー） |
| 0.1秒押下・1秒解除の押し始め | PASS | 2026-09-28、Play Mode自動検証で3回の押下すべて初回発射数1（`pulseShots=1,1,1`） |
| 最寄り選択、再ロック、障害物命中 | 未確認 | 今回の自動検証では対象選択・遮蔽切替を個別に確認していない |
| 出現／死亡演出中の敵の除外 | 未実装（既知の制限） | 敵の出現中・死亡演出中を判別する公開APIがないため未対応。別Issue化を提案 |
| Homing.assetの説明文 | 変更済み | 「最寄りの敵を追尾するホーミング弾を射出。」に変更 |
| Unityコンパイル | 成功 | 2026-09-29、E-11組み込み・銃口位置修正・検証追加後に`completed, failed=false, errors=[]`を確認 |
| ビルド前チェック | PASS | 2026-09-29、`Tools/Effect Build Safety/Validate Production Prefab References`で本番エフェクト関連prefab 32件の参照を確認 |
| Unity Play Mode | PASS | 2026-09-29、E-11追加後の全自動検証が`failures=0`。10秒102発、総弾インスタンス3→3、初回発射1発×3回、初期Overlap命中11回、銃移動代替確認、E-11軌跡の対応・解放・30秒上限・G/P掃除・未設定時挙動を確認 |
| 描画確認 | PASS（最終見た目は未評価） | 2026-09-29、単体`HomingLaserPreview.unity`とゲーム経路`HomingModuleGameplayTest.unity`をPlayし、弾頭・軌跡の描画、追従、銃口始点、消え残りなしをキャプチャで確認。見た目の良し悪しは`VISUAL_REVIEW_PENDING` |
| Consoleエラー | 期待された1件のみ | 2026-09-29、未設定参照テストが意図的に出す`_homingLaserEffectPrefab`エラー1件のみ。コンパイル・通常経路由来のエラーはなし |
| Quest実機 | 未実施 | 実機検証は別途必要 |

## 再現手順

1. このシーンを開いてPlayし、`U`でホーミングを取得する。
2. 左クリックで発射し、通常弾との併発、追尾、命中後のHP・コンボ変化を確認する。
3. `L`でレーザーを併用し、追加ショットの挙動を確認する。
4. `G`で銃をdisable/re-enable、`P`でTitleへ遷移し、飛行弾が残らないことを確認する。
5. `F9`でConsoleの状態を採取する。数値検証と未確認ケースは上表のとおり別途記録する。

## PR本文案（未作成）

### 変更内容

- ホーミング弾を銃の子オブジェクトにせず、ワールド空間で飛翔させるようにしました。
- 飛翔中・プール待機中の弾を個別に追跡し、GunWeaponの無効化・破棄時に破棄します。
- プール返却・命中・フェーズ終了時の掃除を安全にし、未発射状態が残った場合の無限ループを防ぎます。
- 発射間隔の境界誤差を吸収し、初回OverlapもSphereCast命中と同じ共通命中経路へ流します。コンボ不可対象も通常の命中判定に従います。
- E-11（#125）のホーミングレーザー軌跡をGunWeapon所有の型付きProduction prefabとして組み込み、弾との追従・解放・停止・再利用を検証しました。
- ホーミング弾の発射位置をモジュール位置ではなく`FireContext.Origin`（銃口）に統一し、`HomingModule` prefabから不要な`MuzzlePoint`を削除しました。
- `HomingLaserEffect.prefab`をビルド前チェックの必須Production prefabへ登録しました。
- Homing.assetの説明文を「最寄りの敵を追尾するホーミング弾を射出。」に変更しました。

### 検証

- Unityコンパイル：検証コードの最終変更後に成功（`failed=false, errors=[]`）。
- ビルド前チェック：`HomingLaserEffect.prefab`を必須Production prefabに追加し、32件の参照検証に成功しました。
- Play Mode：E-11組み込み後の検証は`failures=0`。10秒で102発、総弾インスタンス3→3、押し直し初回1発×3、2ダメージと非コンボ対象の初期Overlap（11回）、`ShotSpec.Origin`と銃口の一致、銃移動代替確認、E-11の弾対応・解放・30秒上限・G/P掃除・未設定時挙動を確認しました。
- 描画確認：単体プレビューとゲーム経路の両方で、弾頭と軌跡の描画・追従・銃口始点・消え残りなしを確認しました。最終的な見た目の良し悪しは未評価です。
- Consoleエラー：未設定参照テストが意図的に出すエラー1件のみです。通常経路・コンパイル由来のエラーはありません。
- Quest実機：未実施です。実際のVR手振りでの目視確認も未実施です。

### 既知の制限

- 出現中・死亡演出中の敵の除外は、判別用の公開APIがないため未実装です。別IssueでAPI整備を提案します。
- このPRは#170（ホーミングアイテム）に加えて、#125（E-11ホーミングレーザー）の実装を含みます。

## E-11 軌跡エフェクトのプレビュー例外

`HomingLaserEffect` は `internal void ApplyEditorPreview(float progress)` を実装せず、共通の `EffectPreviewReplayButton` にも対応しない（`docs/effects/effect-rules.md` §6 の例外）。

- 理由：飛行中の弾の Transform を毎フレーム追従して軌跡を伸ばすエフェクトで、見た目が弾の飛行経路で決まる。進行度 0〜1 だけで1コマを再現する形に合わない。
- 代わりの確認手段：単体は `Assets/_Sandbox/Kujiraza/Effects/E-11/Preview/HomingLaserPreview.unity`、ゲーム経路は `HomingModuleGameplayTest.unity` を Play して確認する。
- ルール文書は改訂しない。同じ種類の追従型エフェクトが増えた時点で、§6 への例外追記を検討する。
