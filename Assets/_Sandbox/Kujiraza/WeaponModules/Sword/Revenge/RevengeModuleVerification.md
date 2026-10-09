# #164 リベンジモジュール検証

## 対象

- Issue: #164
- 検証シーン: `SwordRevengeGameplayTest.unity`
- UpgradeData: `Assets/_Project/Data/Upgrades/Revenge.asset`
- モジュールPrefab: `Assets/_Project/Prefabs/Player/Module/RevengeModule.prefab`
- 検証コード: `SwordRevengeGameplayTestController.cs`
- 参照シーン: `SwordSlashEffectGameplayTest.unity`

仕様の根拠は Issue #164、親Issue #51、`docs/M1実装設計ガイド.md` とする。

## 仕様

- HPが最大HPの30%以下のとき、剣のダメージを1.5倍にする。
- HPは振り開始時に評価する。振りの途中で回復しても、その振りのダメージは変えない。
- HPが30%を超えた後の次の振りから通常ダメージへ戻る。
- 同じ強化を再取得してもモジュールインスタンスは増えず、倍率も加算しない。
- `GameManager` またはHPシステムを取得できない場合は、通常ダメージへフォールバックする。
- Revengeモジュール自身は固有の見た目を持たない。見た目の差分は通常斬撃E-1と強化斬撃E-2で表現する。
- Drainなどの別モジュールと同時装着できる。

## 検証シーン

検証は本番の経路を使用する。

`GameManager.RequestUpgrade` → `WeaponModuleHost` → `RevengeModule` →
`SwordWeapon` → `IDamageable.TakeDamage` の経路を通し、ダメージ計算メソッドだけを
直接呼び出して通常動作の代わりにはしない。

標的は `SwordSlashEffectGameplayTest` と同じ6体を使用する。

- Target 1〜5: 敵扱い（`BuildsCombo=true`）
- Target 6: 障害物扱い（`BuildsCombo=false`）
- 剣の振り: 録画済み `Swing#9`（1回の振りで Target 2・3 の2体に当たる。剣モデルの大きさ変更 e69c044 後に `Swing#4` から変更）
- 斬撃エフェクト: E-1 / E-2 の実行時プール

### 操作

| 操作 | 内容 |
|---|---|
| `F1`〜`F8` | 録画区間を再生 |
| `Tab` | `TriggerHold` / `Swing` を切り替え |
| `[` / `]` | 前後の区間へ移動 |
| `Space` | 現在の区間を再生 |
| `Enter` | 全区間を再生 |
| `L` | ループ切り替え |
| `Pause` | 一時停止 |
| `Backspace` | 再生解除 |
| `U` | Revengeを取得。再取得はstack経路 |
| `J` | Drainを取得 |
| `Z` / `X` / `C` | HPを100% / 30% / 10%へ変更 |
| `R` | 標的HPと命中数をリセット |
| `T` | 標的の有効・無効を切り替え |
| `G` | 剣の有効・無効を切り替え |
| `P` | Title / InStageを切り替えてセッションを再開 |
| `F9` | SnapshotをConsoleへ出力 |

手動HP変更はSandboxのEditor専用setterを使い、無敵時間・死亡状態の影響を受けず
即時反映する。自動検証のHP変更だけは、本番の被弾・回復APIを使う。

GUIは `SwordSlashEffectGameplayTest` と同じラベル表示形式で、操作ボタンは持たない。
左上にフェーズ、HP、次の振りのダメージ、直近の実命中ダメージ、E-1/E-2イベント数、
プール数、命中数、シーンオブジェクト数、検証結果を表示する。

## 再現手順

1. `SwordRevengeGameplayTest.unity` を開く。
2. Play Modeに入る。
3. 必要に応じて `Z` / `X` / `C` でHPを変更し、`U` でRevengeを取得する。
4. 録画操作または左クリックで剣を振り、HP閾値前後のダメージとE-1/E-2を確認する。
5. `Tools > Weapon Modules > Revenge > Run Verification (Play Mode)` を実行する。
6. Consoleの `[RevengeTest] PASS`、または
   `Temp/AgentVerify/RevengeModule/result.txt` の末尾 `PASS` を確認する。
7. 確認後にPlay Modeを停止する。

自動検証中は録画ショートカットと手動キーを操作しない。

## 自動検証項目

自動検証は次の項目を順に確認する。

1. モジュール未装着時の通常ダメージ。
2. UpgradeData経由の装着、`Sword/grip` のソケット接続、Prefab設定。
3. HP31%、30%、10%、30%超への回復によるダメージ切り替え。
4. 振りの途中で回復した場合の同一振りのダメージ固定と、次の振りでの復帰。
5. 重複取得時のインスタンス数とダメージ倍率。
6. Inspectorの閾値・倍率変更の反映。
7. 剣の無効化・再有効化後の再生とオブジェクト数。
8. Drainとの併用、命中、回復、E-2再生。
9. Title遷移後のセッションリセットと再装着。
10. `GameManager` / HPシステム不在時の通常ダメージフォールバック。

自動検証は `Application.runInBackground` と `Time.captureDeltaTime` を一時変更する。
終了時には実行前の値へ戻し、結果を
`Temp/AgentVerify/RevengeModule/result.txt` に出力する。

## 確認結果

Unity 6000.4.2f1でPlay Mode自動検証を実行し、最終結果は `PASS`。

| 確認項目 | 判定 | 観測結果 |
|---|---|---|
| モジュール未装着 | 確認済み | HP10%でもダメージ10、実命中2回 |
| HP閾値 | 確認済み | HP31%は10、HP30%以下は15 |
| 閾値超への回復 | 確認済み | HP30%超の次の振りからダメージ10 |
| 振り途中の回復 | 確認済み | 同一SwingIdの命中は15、次の振りは10 |
| 重複取得 | 確認済み | モジュール1個のまま、ダメージ15 |
| Inspector変更 | 確認済み | 閾値50%・倍率2倍でダメージ20。検証後に初期値へ復元 |
| 無効化・再有効化 | 確認済み | 再生後もダメージ15、オブジェクト数の増加なし |
| Drainとの併用 | 確認済み | モジュール2個、Drain発動、HP回復、E-2再生 |
| セッションリセット | 確認済み | Title遷移後にモジュールを解除し、再装着可能 |
| E-1 / E-2切り替え | 確認済み | HP30%超はE-1、HP30%以下はE-2 |
| E-1 / E-2プール | 確認済み | 各3個を再利用し、検証中に増殖なし |
| モジュール固有の見た目 | 静的確認済み | RevengeModule PrefabにRenderer / MeshFilterなし |
| 手動HP変更 | Play Mode確認済み | 100% → 30% → 10% → 100%を即時反映 |
| UpgradeData / Prefab / Catalog | 静的・Play Mode確認済み | Sword/grip、Prefab、Catalog登録を確認 |
| 再コンパイル | 確認済み | `failed=false`、コンパイルエラー0 |
| Console | 確認済み | 最終検証後の新規エラーなし |
| 差分の空白チェック | 確認済み | `git diff --check`で空白エラーなし |

## 未確認・非対象

- Quest実機と実際のVRコントローラー入力は未確認。
- E-1 / E-2の見た目の最終的な品質評価は未実施。形状・色の切り替えはGame Viewで確認済み。
- `integration`への統合、push、PR作成は今回の対象外。
- 検証シーンの未保存状態を自動保存・再読み込みする処理は行わない。

## 参照

- Issue #164「HP低下時攻撃アップモジュールの実装」
- Issue #51「モジュールの装着と発動」
- `docs/M1実装設計ガイド.md`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/SlashEffect/SwordSlashEffectGameplayTest.unity`
- `Assets/_Project/Scripts/Player/Modules/RevengeModule.cs`
- `Assets/_Project/Scripts/System/HpSystem.cs`
