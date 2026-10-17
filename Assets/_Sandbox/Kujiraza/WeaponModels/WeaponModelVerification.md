# #244 武器モデルとモジュール外観の検証

## 対象

- Issue：#244「剣、銃のモデル適用、強化モジュールのメッシュを付与」
- ブランチ：`feat/244-weapon-models`
- 基点：`264eae8`（integration）
- 確認日：2026-10-16
- Unity：6000.4.2f1

## 仕様

PlayerRigの銃と剣をUmetakeの納品モデルへ差し替える。
既存の強化適用処理を使い、取得した部品を対象武器へ表示する。
同じ強化の再取得ではメッシュを増やさず、異なる強化の併用は既存動作を維持する。
強化効果の数値とスタック計算は変更しない。

| 対象 | 外観 |
|---|---|
| 銃本体 | Weapon_GunとGun_Bonesを保持 |
| 銃の5強化 | Laser、Chain、Shotgun、Explosion、Homingの納品メッシュ |
| 剣本体 | Weapon_Sword |
| 剣の3強化 | DoT、SwordExplosion、Chargeの納品メッシュ |
| Drain | メッシュは常設し、取得後は緑色に発光 |
| Revenge | 専用メッシュなし。既存の斬撃エフェクトを維持 |

銃本体とChainは黄色（#FFCB03）の発光を約1秒かけて強め、約1秒かけて弱める。
Chargeは黄色（#FFFF00）、取得済みのDrainは緑色（#5CFF00）に発光する。
発光の強さの範囲は今回の表示用設定であり、ゲーム効果の値ではない。

## アセット配置

IncomingのGun_V1を`Assets/_Project/Models/Weapons/Gun/`へ移動した。
IncomingのBlade_V2を`Assets/_Project/Models/Weapons/Sword/`へ移動した。
ファイルと対応するmetaを一緒に移動し、既存GUIDを維持した。
剣が共有していたBlade_V1のShader Graphは本番領域へコピーし、本番マテリアルだけをコピー先へ接続した。
UmetakeのSandboxとBlade_V1の元Shader Graphは変更していない。

銃のフォルダはGun_V1だが、同梱説明はGun_V2表記だった。
今回採用した実体は移動後のWeapon_Gun.fbxである。

## 装着座標

既存のmuzzle、barrel、gripとUpgradeDataのsocketNameを維持した。
本体のModel子と各モジュールPrefabの表示用子に、納品時の共通原点を反映した。
ソケットの非等方スケールはモジュールPrefabのルートで相殺している。
Hostは従来どおり、ルートの位置と回転を装着時にゼロへ戻す。

銃口と関連UIアンカーは新モデルの銃口位置へ移した。
剣のRoot、Tip、BoxColliderは新しい刀身の寸法へ合わせた。
握り位置と刃先の最終的な体感は、実コントローラーでの確認が残る。

## 検証シーン

既存の`Assets/_Sandbox/Kujiraza/WeaponModules/Gun/Shotgun/ShotgunModuleGameplayTest.unity`を使用した。
実際のPlayerRig、GameManager、UpgradeSystem、WeaponModuleHostを通して検証した。
シーンファイルの変更や保存は行っていない。
比較画像はPrefabを隔離ロードしたPreview Sceneで描画し、元シーンには書き戻していない。

## 操作一覧

| 操作 | 実行先 |
|---|---|
| アセット検証と比較画像生成 | Tools / Weapon Models / Verify Assets and Capture |
| 実行時検証 | Tools / Weapon Models / Verify Runtime in Play Mode |
| トリガー検証 | Tools / Weapon Models / Verify Trigger in Play Mode |
| 射撃回帰検証 | Tools / Weapon Modules / Verify Shotgun (Play Mode) |

## 再現手順

1. Edit Modeでアセット検証を実行し、`PASS (assets)`を確認する。
2. 上記のShotgun検証シーンを開いてPlay Modeへ入り、開始処理が終わるまで待つ。
3. モジュール未取得の状態で実行時検証を実行する。
4. `Temp/Agent244/runtime-result.txt`の先頭が`PASS (runtime)`になることを確認する。
5. 射撃回帰検証は、Play Modeを入り直して未取得状態に戻してから実行する。
6. 検証後はPlay Modeを停止する。

実行時検証は強化の取得、タイトル復帰、再開始を行う。
進行中の手動プレイを保存するための検証ではない。

## 自動検証項目

- 本番PlayerRigからIncomingやUmetakeのSandboxモデルを参照していない。
- Missing Scriptがなく、銃のSkinnedMeshRendererとボーン参照が残っている。
- 銃口参照と刀身の両端参照が保たれている。
- 8部品が納品メッシュを使い、装着後の座標変換が本体の共通原点と一致する。
- DrainとRevengeのモジュールPrefabは追加メッシュを持たない。
- 全10強化が正しい武器へ付き、再取得しても同じ10インスタンスを維持する。
- 再取得、再有効化、次セッションでMeshFilter数が増えない。
- Drainは取得前、取得後、再有効化後、タイトル復帰後に期待するマテリアルになる。
- 発光の強さが時間で変わり、無効化時にはPropertyBlockを解除する。
- 発光コンポーネントの再有効化でMaterial数が増えない。
- トリガーは実射撃で再生し、連射時は先頭から再始動する。
- 再生完了、武器の無効化、ステージ離脱でトリガーが待機姿勢へ戻る。
- 過熱中とステージ外の入力では再生せず、銃口の位置と向きを変えない。
- ショットガンで20回再生してもアニメーション用オブジェクトが増えない。

## 確認結果

| 確認 | 結果 |
|---|---|
| Unityコンパイル | PASS |
| 参照、共通原点、Shader | PASS (assets) |
| 無強化と全装着の同条件描画 | 銃と剣のPNGを生成して目視確認 |
| 強化適用と外観ライフサイクル | PASS (runtime) |
| 既存ショットガン回帰検証 | PASS |
| トリガーのPlay Mode検証 | PASS (trigger) |
| トリガーの変形と姿勢復帰 | BakeMeshの頂点差分と同条件PNGで確認。待機と終端の画像は一致 |
| ConsoleのError / Exception / Assert | 0件 |
| 移動したファイルのmeta比較 | フォルダ内55件で差分なし |
| 本番モデル配下のGUID形式 | 59件すべて16進32文字 |
| Questと実コントローラー | 未実施 |

比較画像と実行ログは`Temp/Agent244/`に出力する。
生成画像と一時セットアップスクリプトはコミット対象にしない。
Unityが生成する空の`m_Name: `などはgit diff --checkで末尾空白として検出されるが、YAMLを手編集して消していない。

## 未確認と非対象

納品のGun_Bones|Shoot_Trigger_Short（約0.13秒）をGunWeapon.Fireへ接続した。
実発砲で先頭から再生し、LateUpdateで納品クリップをサンプリングする。
Animator Controllerや再生用オブジェクトの生成は行わない。
トリガー検証は新しくPlay Modeを開始してから実行する。
検証中は入力を一時制御し、終了時に戻す。検証後はShotgunが取得された状態になる。
結果はTemp/Agent244/trigger-result.txtへ出力する。
Questでの見え方と実コントローラーの操作感は未確認。

全剣モジュールの攻撃値と記録モーションによる命中回帰は今回の確認対象に含めていない。
装着位置は現行PlayerRigのソケット座標に合わせたPrefab設定なので、ソケットを変更するときは再検証する。
専用のRevengeメッシュや新しい発動エフェクトは追加していない。

## 参照

- 本番モデル配下のGun_Readme.txtとBlade_Readme.txt
- docs/M1実装設計ガイド.mdの#51
- 同フォルダのEditor/WeaponModelVerification.cs
- 同フォルダのEditor/TriggerAnimationVerification.cs
- 本番のWeaponEmissionPulse.csとDrainWeaponVisual.cs
