# 剣の録画モーション検証基盤

## 目的

Questコントローラーの実機録画を再生して、本番 `SwordWeapon`（当たり判定・CutPlane・切断）と
剣モジュール/エフェクト（ため斬撃など）を、毎回同じ振りで確かめるための基盤。
合成スイングは使わない。録画は固定サンプルとし、差し替えない。

- 録画: `Shared/MotionPlayback/Samples/SwordSwingSample.json`
  （`Assets/_Sandbox/MajicalYumeko/Recording/SwordSwingSample.json` の複製。60Hz、2728サンプル）。
- 基盤シーン（このフォルダ）: 再生そのものの正しさを検証する。
- モジュール検証シーン（`Sword/Templates` を複製）: 再生を使ってモジュールの当たり方を検証する。
  Gunの基盤シーンとモジュール検証シーンの責任分離に倣う。

## 構成

| ファイル | 役割 |
|---|---|
| `Shared/MotionPlayback/ControllerRecordingPlayer.cs` | 録画を右手アンカーへ適用し、右トリガー入力を注入する再生器 |
| `Shared/MotionPlayback/ControllerRecordingSegments.cs` | 録画をトリガー区間・振り区間に分割する |
| `Shared/MotionPlayback/ControllerRecordingPlaybackShortcuts.cs` | 区間再生のキー操作とオーバーレイ |
| `Sword/Foundation/SwordMotionFoundationController.cs` | 基盤シーンのキー操作とSnapshot |
| `Sword/Foundation/SwordSandboxUtility.cs` | 基盤/モジュール検証で共通の小物 |
| `Sword/Foundation/Editor/SwordMotionFoundationVerification.cs` | 基盤の自動検証 |

## 再生の設計

- 姿勢は PlayerRig ルート基準の相対値として `RightHandAnchor` に書き込む。剣はアンカーの子なので、
  本番 `SwordWeapon` がそのまま刃先/刃元を読む。リグを移動・回転しても剣が付いてくる。
- 書き込みは `Update`（実行順 -200）、`LateUpdate`、`OVRCameraRig.UpdatedAnchors` の3箇所。
  OVRのアンカー更新で上書きされず、`SwordWeapon.LateUpdate` より先に姿勢が確定する。
- 区間の開始時は、現在姿勢から区間頭の姿勢まで低速（0.6m/s相当）で寄せてから再生する。
  寄せの動きで `SwordWeapon` の振り判定が出ないことを自動検証で確かめている。
- 区間は前後0.4秒の余白付きで再生し、終端で姿勢を保持する（Holding）。ループも可能。
- `FrameApplied` イベントは、毎フレーム姿勢を確定した直後（`SwordWeapon` が刃を読む前）に呼ばれる。
  Editor側の `EditorApplication.update` は1回で複数フレーム進むことがあるため、
  フレーム単位の検査や撮影はこのイベントで行う。

### 入力の注入と #204

- 再生中は `PlayerInput` を無効化し、実行順 -200 でその `Update` を代わりに呼んだ後、
  録画のフラグで対象プロパティだけを上書きする。区間を外れる・解除する・再生器を無効化すると元に戻す。
- 注入対象はInspectorで選ぶ。既定は右トリガーのみ（`RightTriggerHeld` / `RightTriggerPressed`）。
  左トリガー（`FireHeld` / `FirePressed`）と左グリップ（`GripHeld`）は既定でオフ。
- `RightTriggerHeld` / `RightTriggerPressed` は #204 で追加される。存在しない現時点では警告を1回出して注入を省き、
  自動検証も「unavailable (pre-#204) - skipped」と記録する。
- #204 側では、`PlayerInput` に上記2つのbool（非公開setter）を追加すれば、コード変更なしで注入と自動検証が有効になる。
  名前を変える場合は `ControllerRecordingPlayer` の注入チャネル定義を合わせる。
  有効化後の自動検証では、トリガー区間ごとに Held が録画と一致すること、Pressed が立ち上がりの1フレームだけ真になること、
  寄せ中・保持中は偽であることを確かめる。

## 再現

`SwordMotionFoundation.unity` を開きPlayする。GameSystem / PlayerRig は本番Prefab。
Play開始で InStage に入る（`_startGameOnPlay`）。

- F1〜F8: 現在の種類の区間1〜8を再生。Tab: 種類（TriggerHold / Swing）切替。
- `[` / `]`: 前/次の区間。Space: 再生し直し。Enter: 全体再生。L: ループ切替。Pause: 一時停止。Backspace: 解除。
- G: 剣の有効切替。P: Title/InStage切替。F9: Snapshot。0〜9 は既存の `SandboxPhaseDriver`。
- 画面左上に再生状態とキー一覧を表示する。
- 左手の銃（アンカー未駆動のため初期位置）と Ship は PlayerRig Prefab にあるもの。

### 再実行可能なEditor検証

Play開始後に `Tools > Weapon Modules > Verify Sword Motion Foundation (Play Mode)` を実行する。
`SwordMotionFoundationVerification.Run(outputDirectory)` でも呼び出せる。
検証中は `Time.captureDeltaTime = 1/60`、`Application.runInBackground = true` にし、終了時に戻す。

1. 録画のサンプル数・レート・トリガー区間数（8）。
2. トリガー区間1・2の頭出し: 寄せ中の振り速度が閾値未満、開始/終了サンプル、毎フレームの時刻の進み（dt）と姿勢
   （再生時刻で補間した録画 × リグ基準、誤差1mm/0.1°未満）、終端での保持、右トリガー注入（#204後）。
3. リグを (3, 0.5, -2) へ移動・90°回転しても姿勢が一致する。
4. 4倍速で再生・無効化/再有効化・ループを3回繰り返し、`UpdatedAnchors` の購読数、シーンのオブジェクト数、
   `PlayerInput` の有効状態が元に戻る。
5. 区間再生中の画面 `sword-motion-foundation.png`。

ログ `verification.txt` と画像は指定先（メニュー実行時はOS一時フォルダ）へ出力する。

## 検証結果

接続中Unity 6000.4.2f1で自動検証 PASS。

- TriggerHold#1: サンプル861..979、119フレーム、寄せ172フレーム・最大振り速度0.37（閾値2.0）。
- TriggerHold#2: サンプル1028..1154、127フレーム、寄せ299フレーム・最大振り速度0.33。
- リグ移動時の追従、繰り返し後の購読数・オブジェクト数・PlayerInput復帰を確認。
- 右トリガー注入は #204 未取り込みのため未検証（skip）。
- 画像で区間再生中に右手の剣が動いていることを確認。
- Quest実機・実コントローラーは未検証。
