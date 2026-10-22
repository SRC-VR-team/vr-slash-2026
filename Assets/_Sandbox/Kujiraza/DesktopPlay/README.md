# デスクトップ疑似本番シーン

- シーン：`Assets/_Sandbox/Kujiraza/DesktopPlay/DesktopPlay.unity`
- 対象：Unity Editor の Play Mode のみ。全スクリプトが `#if UNITY_EDITOR` で囲まれているため、ビルドには含まれない。
- 本番のシーン・Prefab・スクリプトは一切変更しない。差分はすべて、Play Mode 中に実行時コードで上書きする。

## 使い方（遊ぶだけならここだけ読めばOK）

1. `DesktopPlay.unity` を開いて Play する。
2. 起動用のオブジェクトが本番の `Assets/_Project/Scenes/Main.unity` を加算ロードし、Main をアクティブシーンにする。
3. ロード後に、デスクトップ用の操作（`DesktopRigDriver`）と画面固定UI（`DesktopScreenUi`）が追加される。

| 操作 | 内容 |
| --- | --- |
| マウス移動 | 視点（ステージ中のみ） |
| 左クリック | 銃を撃つ（メニューでは選択） |
| 右クリック長押し | チャージ |
| Space / E | 剣を振る。近くの敵へ手を伸ばして振る |
| Space / E + WASD | 振る向きを指定する。指定しなければ右斜め・左斜めを交互に振る |
| Esc | マウスの捕捉を解除する（クリック / Tab で再捕捉） |
| F1 / F2 | ヘルプ表示 / デバッグ表示の切り替え |

メニュー中（Title・Intermission・GameOver・Passthrough）はカーソルが出て、マウスで指して左クリックで選ぶ。

## 構成ファイル

| ファイル | 役割 |
| --- | --- |
| `DesktopPlay.unity` | `Desktop Play Bootstrap` オブジェクトだけを置いたシーン |
| `DesktopPlayBootstrap.cs` | Main を加算ロードし、下の2コンポーネントを追加する |
| `DesktopRigDriver.cs` | 頭・両手の姿勢、照準、剣の振り、照準ビーム、照準点の表示とヘルプ |
| `DesktopScreenUi.cs` | 空間に置かれたUIを画面に固定し、HUDを画面の隅へ並べ直す |
| `Editor/DesktopPlaySceneBuilder.cs` | `Tools/Desktop Play/Create Bootstrap Scene`。シーンを新規作成する（既存のシーンは上書きしない） |
| `Editor/DesktopPlayChecks.cs` | `Tools/Desktop Play/Run Live Checks (Play Mode)`。API経由で進行全体を通す自動チェック（実際のマウス・キーボード入力は使わない） |

## 本番シーンとの差分

### 起動とシーン

| 項目 | 本番（Main / Quest） | DesktopPlay |
| --- | --- | --- |
| 開くシーン | `Main.unity` | `DesktopPlay.unity`。Main は Play 開始時に加算ロードされる |
| アクティブシーン | Main | Main（ロード後に切り替える） |
| ビルド | Quest向けにビルドする | ビルドには入らない（Editor専用） |

### 頭（カメラ）

| 項目 | 本番 | DesktopPlay |
| --- | --- | --- |
| 姿勢 | HMDのトラッキング | マウスで操作する yaw / pitch（pitch は ±80°）。船（trackingSpace）の向きを基準にする |
| 高さ | トラッキングの値 | trackingSpace から 1.6m 上（TrackingOrigin が EyeLevel なら 0m） |
| メニュー中 | 自由に見回せる | 視点を固定し、カーソルでUIを指す |

頭の姿勢は `OVRCameraRig.UpdatedAnchors` の中で上書きする。OVRがトラッキング値でアンカーを更新した後でも、デスクトップの姿勢が残る。

### 銃（左手）

| 項目 | 本番 | DesktopPlay |
| --- | --- | --- |
| 手の位置 | 左手コントローラー | 視点から見て左下（右 -0.3m・上 -0.3m・前 0.45m）に固定 |
| 狙い | 手首の向き | 画面中央の十字が指す点へ、銃口を向ける |
| 照準点 | なし | 画面中央に十字を表示。射程内に敵がいれば赤くなる |
| 照準点の判定 | — | ステージ中は敵の判定と地形を対象にし、プレイヤー自身・視界追従HUD・敵以外の見えないTriggerを除く。メニュー中はUIだけを対象にする |
| 射撃・チャージ | トリガー | 左クリック / 右クリック長押し（本番の `PlayerInput` にあるEditor用マウス入力を使う） |
| 照準ビーム | `GunWeapon.Update` で引く | 全Updateの後に、同じ向き・距離・当たり判定・色で引き直す。後から船が進んで、ビームの起点が1フレーム分取り残されるのを防ぐ |

### 剣（右手）

| 項目 | 本番 | DesktopPlay |
| --- | --- | --- |
| 振り | 右手コントローラーを実際に振る | Space / E で、0.15秒の振りと0.2秒の戻りを再生する |
| 振る向き | 手の動き | WASDで指定する。指定がなければ右斜め・左斜めを交互に振る |
| 届く範囲 | 体を寄せて当てる | 視線から50°以内・3m以内の最も近い敵へ手を伸ばし、刃の中ほどが敵を通るように振る |
| 当たりの合図 | 振動など | 画面中央の四隅に、黄色の印を0.2秒表示する |
| 判定 | 本番の `SwordSwingDetector` | 同じ。手の姿勢を判定より先に確定させ、本番の判定（刃の向き・速度）をそのまま通す |

### UI

本番のUIは船やステージの空間に置かれていて、VRでは見回して読む。デスクトップの画角では見えない、または見回せないものがあるので、画面に固定する。

| 対象 | 本番 | DesktopPlay |
| --- | --- | --- |
| HUD パネル・ドック・強化選択・ゲームオーバー・パススルー・スコアボード | 空間（船やゲート）に配置 | VRで船首を向いたときの見え方のまま画面に固定する。ゲートなど空間に置かれたものは、船が近づけばVRと同じく大きくなる |
| HP・経験値 / スコア / コンボ | コックピットの左右に広がる配置 | カメラ正対で画面の隅に並べ直す。HP・経験値は左上、スコアは右上、コンボはスコアの下 |
| HUDの大きさ | ワールドの大きさ | 画面の高さに対する割合で決める（HP・経験値 14.5%、スコア 5%、コンボ 19%）。文字数が変わっても縮尺は変わらない |
| 脅威インジケーター | 船首基準の方位 | 本番のLateUpdateの前に本来の位置へ戻すので、船首基準の方位がそのまま使われる |
| ヘルプ・デバッグ表示 | なし | 画面左下にIMGUIで表示する |

本番が位置を置き直したとき（強化選択パネルの表示など）は、その位置を覚え直して固定し直す。

### 本番コードとの依存

DesktopPlay は本番の非公開フィールドを、SerializedObject とリフレクションで読む。本番側でこれらの名前や型を変えると、起動時に `[DesktopPlay] ... が見つかりません` のエラーが出る。

| 本番の型 | 読むフィールド |
| --- | --- |
| `VrPointer` | `_rayOrigin`, `_mask` |
| `GunWeapon` | `_stats`, `_damageableMask`, `_beam`, `_muzzle`, `_beamColor`, `_beamHitColor` |
| `SwordSwingDetector` | `_edgeAxis`, `_edgeAxisSign` |

ほかに、HUDの並べ替えは HUD（`HpBarUI`）の子 `HUDFolder/HPEXPInfo`・`HUDFolder/Score`・`HUDFolder/Combo` をパスで探す。見つからない場合は警告を出して、VRの配置のまま表示する。