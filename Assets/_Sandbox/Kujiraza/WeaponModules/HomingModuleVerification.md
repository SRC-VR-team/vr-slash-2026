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
| 強化取得・発射体Prefab設定 | 自動検証PASS | 2026-09-28、Play Modeメニュー実行。UpgradeData経由でHomingModule 1個を装着。レート10/s、ダメージ2、発射体のColliderなしを確認 |
| PlayerInput経由の射撃・ダメージ | 自動検証PASS | 2026-09-28、`Input.SimulateTouch`で1秒押下。プールに5個生成され、IDamageableに2ダメージの命中を観測 |
| 未装着時の通常弾／装着後の追加弾 | 部分確認 | Homing装着・命中は確認。今回の自動検証では未装着状態との数値比較は未実施 |
| 10秒発射数（単独／レーザー併用） | 未検証 | U取得後に10秒押し続け、95〜105発を確認する |
| 押し直し時の蓄積リセット | 未検証 | 0.1秒押下・1秒解除を繰り返し、押し始めの発射数を記録する |
| ダメージ2・コンボ・HitContext | 未検証 | 標的のHP・コンボ・OnHit観測値を照合する |
| 最寄り選択、再ロック、障害物命中 | 未検証 | 複数標的・遮蔽物を配置した実時間Play Modeで観察する |
| 寿命・距離・フェーズ／disable掃除・pool再利用 | 未検証 | F9、G、Pの切替と連射を組み合わせて確認する |
| 出現／死亡演出中の除外 | 未検証 | 現状公開識別APIがないため未実装。対象APIは拡張していない |
| Unityコンパイル | 成功 | Sandboxコントローラー／Editor検証追加後の再コンパイルも成功（failed=false, errors=[]） |
| Quest実機 | 未実施 | 実機検証は別途必要 |

## 再現手順

1. このシーンを開いてPlayし、`U`でホーミングを取得する。
2. 左クリックで発射し、通常弾との併発、追尾、命中後のHP・コンボ変化を確認する。
3. `L`でレーザーを併用し、追加ショットの挙動を確認する。
4. `G`で銃をdisable/re-enable、`P`でTitleへ遷移し、飛行弾が残らないことを確認する。
5. `F9`でConsoleの状態を採取する。数値検証と未確認ケースは上表のとおり別途記録する。
