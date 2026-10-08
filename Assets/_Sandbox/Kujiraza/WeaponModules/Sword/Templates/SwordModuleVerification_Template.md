# 剣モジュール検証シーンのテンプレート

録画モーション（`Sword/Foundation/SwordMotionFoundation.md`）を使って、剣モジュール/エフェクトを
固定標的で検証するためのテンプレート。再生そのものの正しさは基盤側で検証済みとし、ここでは見ない。

## 中身

| ファイル | 役割 |
|---|---|
| `SwordModuleGameplayTest_Template.unity` | `SwordSlashEffectGameplayTest` と同じ GameSystem / PlayerRig、録画再生器、斬撃エフェクト、固定標的6個 |
| `SwordModuleGameplayTestController.cs` | `SwordSlashEffectGameplayTest` と同じGUI・操作表示、U/R/T/G/P/F9 のキー操作、標的・エフェクトのSnapshot |
| `Editor/SwordModuleVerificationTemplate.cs` | 全区間を2周再生し、区間ごとの命中数を記録する自動検証 |

標的は `SwordSlashEffectGameplayTest` と同じ位置・向き・サイズで配置してある。
Target 1〜5は敵扱い（`BuildsCombo=true`）、Target 6は障害物扱い（`BuildsCombo=false`）。
HPは100000で、繰り返し当てても壊れない。

| 標的 | 由来の区間 | 位置 |
|---|---|---|
| Target 1 | Swing#4 | (0.07, 1.24, 1.02) |
| Target 2 | Swing#9 | (-0.87, 0.62, -0.34) |
| Target 3 | Swing#19 | (-1.00, 0.52, 0.07) |
| Target 4 | Swing#25 | (-0.11, 1.14, -1.14) |
| Target 5 | Swing#6 | (-0.50, 1.01, -0.97) |
| Target 6 | Swing#21 | (1.12, 0.63, -0.02) |

`HitCounts()` と `segment-hits.txt` の列順は、シーンの `_targets` 配列順
（Target 4, Target 1, Target 2, Target 5, Target 3, Target 6）である。

## 新しいモジュール検証の作り方

1. シーンをEditor上で複製し、モジュールのフォルダへ移して改名する（YAMLを手で編集しない）。
2. `SwordModuleGameplayTestController` と `SwordModuleVerificationTemplate` を複製・改名する。
   Editor検証はモジュールフォルダの `Editor/` に置き、メニュー名とログの接頭辞も変える。
3. シーンのコントローラーを複製したクラスへ差し替え、`_upgrade` に対象の UpgradeData を設定する。
   `_effectPlayer` は通常斬撃の共有エフェクト確認用として残す。
   コントローラーを改名した場合は、Editor検証クラスの `FindAnyObjectByType` の型も同じ名前へ変更する。
4. 検証クラスの2箇所を書く。
   - `ApplyModule()`: モジュールを装着する（例: `_test.ApplyUpgrade()`）。
   - `Expect(segment, hits)`: 区間ごとの期待値を `Require` で書く。
     例: ため斬撃なら TriggerHold 区間で追加ダメージ、Swing 区間は通常、など。
5. 標的の位置を変えたい場合は、Editor上で移動する。録画の振りが通る位置は `segment-hits.txt` で確かめられる。

## 再現

シーンを開きPlayする。Play開始で InStage に入る。

- 再生: F1〜F8 / Tab / `[` `]` / Space / Enter / L / Pause / Backspace（基盤と同じ）。
- U: `_upgrade` 適用（再度でstack）。R: 標的リセット。T: 標的の表示切替。G: 剣の有効切替。P: Title/InStage切替。F9: Snapshot。

### 再実行可能なEditor検証

Play開始後に `Tools > Weapon Modules > Verify Sword Module Template (Play Mode)` を実行する。
`SwordModuleVerificationTemplate.Run(outputDirectory)` でも呼び出せる。

- TriggerHold 8区間 → Swing 27区間を順に再生し、区間ごとに標的をリセットして命中数を記録する。
- 2周の結果が一致する（決定的）こと、周ごとにシーンのオブジェクト数が増えないこと、
  命中が1回以上あること、PlayerRig が動いていないことを確かめる。
- `verification.txt`、`segment-hits.txt`、区間再生中の画面 `sword-module-template.png` を出力する。

## 検証結果

接続中Unity 6000.4.2f1で、モジュール未装着のままテンプレート検証 PASS。

- 2周の区間ごとの命中数が一致。35区間中21区間で命中があり、6標的すべてに1回以上命中。
- 画像で標的・剣・ラベル表示を確認。
- Quest実機・実コントローラーは未検証。
