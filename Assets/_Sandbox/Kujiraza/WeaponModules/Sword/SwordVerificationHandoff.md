# 剣検証シーンの引き継ぎ for AI

録画モーションを使った剣の検証基盤をもとに、今後モジュール/エフェクトの検証シーンを作る人向けのメモ。
詳しい仕様は次の2つにある。ここでは、作業の入口と、作る過程で分かった注意点だけを書く。

- 基盤の仕様と検証項目: `Foundation/SwordMotionFoundation.md`
- 検証シーンの作り方と手順: `Templates/SwordModuleVerification_Template.md`

## 現状

- 基盤シーン `Foundation/SwordMotionFoundation.unity` とテンプレート `Templates/SwordModuleGameplayTest_Template.unity`
  は、どちらも接続中のUnity 6000.4.2f1で自動検証 PASS。
- Quest実機・実コントローラーでは未確認。確認したのはEditorのPlay Modeだけ。
- 右トリガーの注入は #204 待ち。`PlayerInput` に `RightTriggerHeld` / `RightTriggerPressed` が入ると、
  コードを変えずに注入と自動検証が有効になる（詳細は基盤の文書「入力の注入と #204」）。
- #150（ため斬撃など）は、このテンプレートを複製して検証シーンを作る想定。コンフリクトは #150 側で解消する。

## 新しい検証シーンを作る流れ

1. `Templates/SwordModuleGameplayTest_Template.unity` をEditor上で複製し、モジュールのフォルダへ移す。
   Prefab/SceneのYAMLは手で編集しない。
2. コントローラーと Editor 検証クラスを複製・改名し、`ApplyModule()` と `Expect(segment, hits)` を書く。
3. Playして `Tools > Weapon Modules > ...` から検証を実行する。`segment-hits.txt` と画像を確認する。
4. 基盤側（再生器、区間分割、基盤シーン）は共有物として扱う。変えたら基盤の自動検証を再実行してから使う。

区間名（`TriggerHold#1`〜`#8`、`Swing#1`〜`#27`）は録画が固定のため毎回同じになる。
期待値は区間名で書いてよい。

## 録画データについて分かっていること

- `Shared/MotionPlayback/Samples/SwordSwingSample.json`
  - 60Hz、2728サンプル（45.47秒）。
  - 右手アンカーのワールド座標。録画シーンでは PlayerRig が原点・無回転なので、リグ基準の値として扱っている。
  - 頭（HMD）の姿勢は入っていない。
- 右トリガーの押下区間（サンプル番号、終端は含まない）:
  885–955 / 1052–1130 / 1234–1291 / 1389–1439 / 1715–1799 / 1915–2020 / 2114–2219 / 2307–2454。
- Swing区間は「手の速さが1.5m/sを超える所」の目安にすぎず、`SwordWeapon` の振り判定（刃先速度）とは別物。
  Swing区間でも当たらないことはある。どの区間がどの標的に当たるかは `segment-hits.txt` で確かめる。
- 収録時の主観動画（作成者手元の `com.MagicalYumeko.VRSlash3-20261001-211421-0.mp4`）と照合済み。
  - 時刻の対応: 録画 ≒ 動画 − 3.7秒。
    録画中だけ出るマーカーの表示時間（約45.5秒）と、動画の動き量と手の速さの相関（最大は3.73秒ずらし）で確認した。
  - 剣が視界に映っている場面では、向きと振りが録画と一致した。
  - 頭と手の向きが違う場面（例: 右トリガーを押したまま後ろを見る、動画42〜45秒）は、剣が映らないため照合できていない。
  - 軸の反転・回転の兆候はなかった。

## 作るときの注意

- フレーム単位の検査と撮影は、`ControllerRecordingPlayer.FrameApplied` の中で行う。
  `EditorApplication.update` は1回で複数フレーム進むことがあり、そこで見ると取りこぼす。
- 再生時刻はサンプルの境界に揃わない（寄せの後に端数が残る）。姿勢を比べるときは、
  サンプル番号ではなく `CurrentTime` で補間した録画と比べる。
- 検証中は `Time.captureDeltaTime = 1/60` と `Application.runInBackground = true` にし、終了時に必ず戻す。
  戻さないと、Editorが非フォーカスのときに止まったり、通常のPlayが固定ステップのままになったりする。
  `PlayerSettings.runInBackground` は変更しない。
- 区間の頭出しでは、現在姿勢から区間頭まで低速で寄せる。寄せの間に振り判定が出ないことは基盤側で検証済み。
  寄せの速度や前後の余白を変えた場合は、基盤の検証を再実行する。
- 標的のHPは100000で、繰り返し当てても壊れない。破壊や切断を見る検証では、標的を別途用意する。
- unity-cli 経由で実行すると、コンパイル中・リフレッシュ中に
  「Failed to handle /api/exec request: Main thread operation timed out」が出ることがある。CLI側の待ち時間切れで、実害はない。
- 検証の出力（`verification.txt`、`segment-hits.txt`、PNG）は既定でOSの一時フォルダに出る。プロジェクト内に出力しない。

## 未対応・今後の候補

- #204 取り込み後に、基盤の自動検証で右トリガー注入の検査が有効になることを確認する（現在は skip）。
- 別の録画を使いたくなった場合、固定サンプルの方針（差し替えない）を見直す必要がある。
  区間名や標的位置が変わり、既存の期待値が壊れるため。追加するなら別ファイル・別シーンにする。
- Quest実機での見た目確認は未実施。
