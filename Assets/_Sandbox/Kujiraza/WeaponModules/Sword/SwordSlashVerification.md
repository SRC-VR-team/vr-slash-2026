# #150 剣斬撃エフェクトの検証仕様と結果

この文書は、#150 の剣斬撃エフェクトを録画モーションで検証するための現行仕様と、2026年10月2日時点の検証結果を記録する。

旧来の合成スイング用検証メモは廃棄し、固定録画を再生する検証シーンを基準にする。

## 対象

本番側の対象は次のファイルである。

- `Assets/_Project/Scripts/Combat/SwordSwing.cs`
- `Assets/_Project/Scripts/Combat/SwordSwingDetector.cs`
- `Assets/_Project/Scripts/Combat/SwordWeapon.cs`
- `Assets/_Project/Scripts/Combat/SwordSlashEffectPlayer.cs`
- `Assets/_Project/Scripts/Effects/Slash/Normal/NormalSlashEffect.cs`
- `Assets/_Project/Prefabs/Player/PlayerRig.prefab`

検証側の対象は次のファイルである。

- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/SlashEffect/SwordSlashEffectGameplayTest.unity`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/SlashEffect/SwordSlashEffectGameplayTestController.cs`
- `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/SlashEffect/Editor/SwordSlashEffectVerification.cs`

録画データは `Assets/_Sandbox/Kujiraza/WeaponModules/Sword/Shared/MotionPlayback/Samples/SwordSwingSample.json` を使う。

録画データと再生基盤は共有物であり、この検証では変更しない。

## シーンの操作

`SwordSlashEffectGameplayTest.unity` を開いてPlay Modeに入り、必要なら次の操作を使う。

- `F1`から`F8`：現在選択中の区間を再生する。
- `Tab`：`TriggerHold` と `Swing` を切り替える。
- `[` と `]`：前後の区間へ移動する。
- `Space`：現在の区間を再生し直す。
- `Enter`：全区間を再生する。
- `L`：ループを切り替える。
- `Pause`：一時停止する。
- `Backspace`：再生を解除する。
- `U`：#150 のモジュール設定を適用する。
- `R`：標的のHPと命中数を初期化する。
- `T`：標的の表示と非表示を切り替える。
- `G`：剣を有効化または無効化する。
- `P`：`Title` と `InStage` を切り替える。
- `F9`：現在の状態をConsoleへ出力する。

画面左上には、再生区間、操作方法、標的の命中数、エフェクトの再生状態を表示する。

## 期待する動作

`SwordSwingDetector` は、船または `PlayerRig` の移動と回転を除いた刃先の相対速度で振りを判定する。

速度と刃筋の軸は同じ `MotionReference` のローカル座標へ変換してから内積を取る。

刃筋が閾値を下回ったフレームでは掃引を行わないが、一時的な揺れだけで振りを分断しないよう、終了フレーム数だけ連続したときに振りを終了する。

`SwordWeapon` は一振りにつき同じ標的へ一度だけ命中させる。

命中情報は `TakeDamage` の前に取得し、標的の中心、手前側の表面点、命中位置、振り情報を `SwordHit` に保存する。

手前側の表面点は、刃元から標的中心へ向けた `Collider.Raycast` の交点を使い、レイが外れたときは `ClosestPoint` にフォールバックする。

標的が撃破されてコライダーの状態が変わっても、斬撃エフェクトの位置が原点へ移らないことを検証する。

`SwordSlashEffectPlayer` は命中時だけエフェクトを再生し、インスタンスを `MotionReference` の子として保持する。

エフェクトの原点は刃元に置く。

ローカル`+Y`は、刃元から標的中心へ向かうベクトルを振りの面へ射影した向きにする。

ローカル`+Z`は、刃の方向と刃先速度から求めた振りの面の法線にする。

明るい外縁が `NearSurfacePoint` に一致するよう、`NormalSlashEffect.WhiteCoreOuterRadiusRatio` から倍率を計算する。

ワールド倍率の下限は刃の長さではなく、`SwordSlashEffectPlayer.MinimumWorldScale` の `0.1m` とする。

## 自動検証

Play Mode中に `Tools > Weapon Modules > Verify Sword Slash Effect (Play Mode)` を実行する。

検証コードは `ControllerRecordingPlayer.FrameApplied` で毎フレームの姿勢を記録する。

`EditorApplication.update` は検証の進行だけに使い、フレーム単位の姿勢検査や撮影には使わない。

検証中は `Time.captureDeltaTime` を録画レートの逆数に、`Application.runInBackground` を `true` に設定する。

検証終了時には両方を実行前の値へ戻す。

検証は次の順で実行する。

1. `TriggerHold#1`から`TriggerHold#8`、続けて`Swing#1`から`Swing#27`を2周再生する。
2. 各区間で命中数とエフェクト数が一致することを確認する。
3. 命中前後3フレームの刃元と刃先を使って振りの面を近似する。
4. 同じ振りで同じ標的へ二重命中していないことを確認する。
5. 刃筋判定を無効化した再生との差分を `edge-filtered.txt` に出力する。
6. `PlayerRig.ReferenceFrame` をY軸まわりに90度回転させ、全区間を再生する。
7. 標的HPを一時的に1へ変更し、撃破した命中でも保存済みの表面点を使えることを確認する。
8. 角度差の小さい命中を2件と、`Swing#16`、`Swing#6`、`Swing#26`の命中を撮影する。

面の角度の警告値は30度とする。

外縁と `NearSurfacePoint` の距離の警告値は0.05mとする。

警告は検証失敗にせず、`segment-hits.txt` に `WARN` として記録する。

出力先はOSの一時フォルダに作る `%TEMP%\SwordSlashEffectVerification` である。

## 検証結果

接続中のUnity EditorでPlay Mode検証を実行し、結果は `PASS` になった。

2周分の区間結果は一致し、再生後のシーンオブジェクト数も一致した。

命中したすべての区間で、命中数とエフェクト数が一致した。

同じ振りで同じ標的へ二重命中した区間はなかった。

PlayerRigをY軸まわりに90度回転した検証は `rotation Y90 PASS` になった。

標的HPを1にした撃破検証は `defeat condition PASS` になった。

撃破した命中でも `NearSurfacePoint` は `TakeDamage` の前に保存され、原点へのフォールバックは発生しなかった。

右トリガー入力の注入は #204 未取り込みのため、全区間で `skip ... right-trigger injection (#204 pending)` として記録した。

### `segment-hits.txt` の警告

検証では13件の警告が出た。

表面点との距離に関する警告が12件あり、面の角度に関する警告が1件あった。

```text
WARN TriggerHold#1 target=Target 3 surface=0.098m
WARN TriggerHold#2 target=Target 6 surface=0.070m
WARN TriggerHold#5 target=Target 2 surface=0.051m
WARN TriggerHold#7 target=Target 1 surface=0.058m
WARN Swing#2 target=Target 3 surface=0.081m
WARN Swing#3 target=Target 6 surface=0.127m
WARN Swing#5 target=Target 5 surface=0.138m
WARN Swing#9 target=Target 3 surface=0.098m
WARN Swing#11 target=Target 6 surface=0.070m
WARN Swing#16 target=Target 1 angle=37.4deg
WARN Swing#19 target=Target 2 surface=0.051m
WARN Swing#23 target=Target 1 surface=0.058m
WARN Swing#26 target=Target 4 surface=0.113m
```

`surfaceMax=0.000` は中心距離の計算失敗を意味しない。

この値は、外縁と保存済みの手前側表面点との距離が0.0005m未満で、3桁表示では0.000mになったことを表す。

`Swing#16` の面の角度差37.4度だけが、30度の警告値を超えた。

### 刃筋判定の比較

刃筋判定を無効化したときだけ追加で発生した命中は8件だった。

`edge-filtered.txt` の内容は次のとおりである。

```text
TriggerHold#1 target=Target 4 cos=-0.565
TriggerHold#2 target=Target 4 cos=-0.619
TriggerHold#2 target=Target 5 cos=-0.912
Swing#3 target=Target 4 cos=-0.186
Swing#7 target=Target 2 cos=-0.471
Swing#8 target=Target 4 cos=-0.565
Swing#10 target=Target 4 cos=-0.619
Swing#10 target=Target 5 cos=-0.912
```

追加命中のcosはすべて負であり、峰側の命中を除外する刃筋判定が機能している。

## 画像撮影

撮影時は、`PlayerRig.ReferenceFrame` の子に一時カメラを作成した。

カメラ位置はリグ基準の `(0, 1.6, -4)`、回転は正面向きのローカル恒等回転とした。

撮影後は一時カメラを削除し、無効化した既存カメラを再有効化した。

刃元と刃先の軌跡は黄色から赤色の線で重ねている。

撮影対象は角度差の小さい2件と、角度差が大きい指定区間3件である。

各命中について、命中フレームから0、2、4、8フレーム後の画像を保存した。

命中直後の画像はエフェクト配置と同じフレームで撮影するため、`+0` の欠落はない。

最終画像は次のディレクトリに保存されている。

```text
%TEMP%\SwordSlashEffectVerification
```

ファイル名には区間名、標的名、面の角度差、命中後のフレーム数を含める。

標的のGameObject名は実行時の表示用変更ではなく、シーンに保存される値である。

検証後に各標的のGameObject名を `Target 1` から `Target 6` へ戻し、`_targetName` と一致させてシーンを保存した。

## 未実施と非対象

Quest実機と実コントローラーでの確認は実施していない。

右トリガー入力の自動注入は #204 の取り込み後に再確認する。

`SwordMotionFoundation.unity`、再生器、区間分割、固定録画データは変更していない。

`CutPlane` の法線を刃の掃引面へ変更する作業は、#150の検証対象に含めていない。
