# E-14 / #206 統合検証記録

## 目的

#203 で作成した敵被弾エフェクトを、#206 の要件に従って剣の敵ヒットへ接続した状態を確認する。

## 根拠

- Issue #203: E-14 敵ヒットエフェクト
- Issue #206: 敵被弾エフェクト（剣）を組み込む
  - 剣で敵を切ったときに発動する。
  - 斬撃の方向と縦線の方向を一致させる。
- `docs/effects/effect-rules.md`
- `Assets/_Project/Prefabs/Player/PlayerRig.prefab`

## 対象

- Runtime: `Assets/_Project/Scripts/Effects/Enemy/Hit/EnemySlashHitEffect.cs`
- Shader: `Assets/_Project/Scripts/Shaders/EnemySlashHit.shader`
- Effect prefab: `Assets/_Project/Prefabs/Effects/Enemy/EnemySlashHitEffect.prefab`
- Caller: `Assets/_Project/Scripts/Combat/SwordHitEffectPlayer.cs`
- Wiring: `Assets/_Project/Prefabs/Player/PlayerRig.prefab`
- Preview: `Assets/_Sandbox/Kujiraza/Effects/E-14/Preview/`

## 検証結果

| 区分 | 結果 | 根拠 |
|---|---|---|
| integration取り込み | 完了 | `feat/206-deploy-slash-hit-effect` を `origin/integration` へrebase済み |
| 静的参照監査 | 完了 | Runtime範囲に `Shader.Find` / `Resources.Load` なし。旧Runtime資産はGit renameで移動 |
| GUID維持 | 完了 | Runtime、Shader、Prefabの既存`.meta`を維持。PlayerRigの新規参照もGUIDで確認 |
| Unity import / compile | 完了 | Unity 6000.4.2f1で再コンパイル成功、失敗なし |
| Build validator | 完了 | `EffectBuildValidator: OK` |
| 隔離ランタイムハーネス | 完了 | 親子付け、HitPoint配置、斬撃方向、プール数固定、再利用を確認 |
| PlayerRig統合ハーネス | 完了 | 実PlayerRig prefabの `OnHitLanded` 購読、敵フィルタ、親付け、方向、プールを確認 |
| 隔離レンダリング | 完了 | 専用レイヤーのカメラでE-14の閃光・縦線・火花を描画確認 |
| Unity Console error | 完了 | 検証後のerror 0件 |
| E-1通常剣GameplayのPlay Mode | 完了 | `SwordSlashEffectGameplayTest.unity` で既存検証を実行し `PASS`。2周のヒット数/エフェクト数一致、再利用、Y90回転、撃破条件を確認 |
| E-14専用剣GameplayのPlay Mode | 完了 | 同シーンで `Tools/Weapon Modules/Verify E-14 Sword Hit Effect (Play Mode)` を実行し `PASS`、`e14EffectPlays=27` を確認 |
| Quest / 実コントローラー | 未実施 | #206のローカル統合検証範囲外 |

## 再現手順

1. `Assets/_Project/Prefabs/Player/PlayerRig.prefab` を読み込む。
2. `SwordWeapon` と同じGameObjectに `SwordHitEffectPlayer` が付いていることを確認する。
3. `_hitEffectPrefab` が `EnemySlashHitEffect.prefab`、`_swordWeapon` が同一PlayerRigの `SwordWeapon` を参照していることを確認する。
4. 敵の `IDamageable.BuildsCombo` が真になる剣ヒットを発生させる。
5. ヒット位置にE-14が出現し、縦線の向きが `SwordHit.Swing.TipVelocity` と一致することを確認する。
6. 連続ヒット、停止、再有効化でエフェクトの生成数が増殖しないことを確認する。

## 未解決事項

E-1通常剣Gameplayの検証は、`Assets/_Sandbox/Kujiraza/WeaponModules/Sword/SlashEffect/SwordSlashEffectGameplayTest.unity` で実行し、検証出力 `%TEMP%\SwordSlashEffectVerification\verification.txt` の最終結果が `PASS` であることを確認した。

この検証シーンの既存ターゲットは `BuildsCombo=false` のため、通常検証の `PASS` だけではE-14の発動を証明できない。そこで既存ターゲットを恒久変更せず、E-14専用メニューがPlay Mode中だけ1体を一時的に敵扱いにし、`SwordHitEffectPlayer.EffectPlayed` を記録する方式を追加した。専用出力 `%TEMP%\EnemySlashHitEffectGameplayVerification\verification.txt` は `result=PASS`、`e14EffectPlays=27` となった。検証終了時には元の `BuildsCombo` 値へ復元している。

Quest実機・実コントローラーでの確認は未実施である。また、検証シーンでは既存の `PlayerInput.RightTriggerHeld` 不在による警告が出るが、これは #204 の保留事項であり、今回のE-14統合によるエラーではない。
