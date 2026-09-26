# Chain lightning gameplay verification

`ChainLightningGameplayTest.unity` を開いて Play Mode に入る。本番の `GameSystem.prefab` `PlayerRig.prefab` 経路で、`GameManager.RequestUpgrade(Chain.asset)` によるモジュール装着と、実 `PlayerInput` 左クリック → `GunWeapon` の射撃を使う。コントローラーは `GunWeapon.Fire` を直接呼ばず、切断したモジュール mock も使わない。

シーンは Unity CLI（Pipeline）で作成済み。Editor 起動時に Play Mode へ入る確認まで通っている（下記「確認済み / 未確認」）。実射撃は実入力が必要で、現状は実 `PlayerInput` プロパティへの private setter 注入（下記）で実測済み（OS 実入力ではない）。

## シーン構成（適用済み配線）

- 既存 `LaserModuleGameplayTest.unity` を参照しつつ独立シーンとして新規作成した。`GameSystem.prefab` / `PlayerRig.prefab` の実体を配置し、`GunWeapon` / `WeaponModuleHost` / `muzzle` は PlayerRig インスタンス内の実物へ配線済み。
- コントローラーの配線済みフィールド: `_chainUpgrade` = `Chain.asset`、`_otherUpgrade` = `Laser.asset`、`_gun` / `_moduleHost` = PlayerRig 内実物、`_targets` = 8 体、`_startGameOnPlay` = true。
- `GunWeapon` の `_damageableMask` は Damageable（レイヤー 6）を含む。ターゲットはすべてレイヤー 6。
- ターゲット配置（マズル基準・射線は +Z）:
  - Target 1: マズル前方 2.5m の射線上。重ねた BoxCollider 2 枚で重複除外を確認する。
  - Target 2..8: 伝播候補 7 体。Target 1 の周囲に 0.9〜1.3m 間隔で横/上下へずらして配置（互いに 2m 以内・射線直線には Target 1 だけ）。
  - 1 クリック時に Target 1 + 候補 6 体が命中し、残り 1 体（最遠と想定）は 0 ヒットのまま。これが 6 体上限 / 7 体目の確認になる。
- カメラ・Directional Light・Floor を配置済み（AudioListener は PlayerRig 側が持つため追加カメラには付けない）。

### 実敵（EnemyGrunt）を置かない判断

本番 `EnemyGrunt.prefab`（`EnemyAttack._health` 配線済みを確認）を伝播範囲内に置くと、`EnemyBrain` / `EnemyMotor` の AI が追従・攻撃で動き、静的 7 体クラスタの 6 体上限 / 7 体目判定が毎回変わり得る。また敵が伝播候補の 8 体目になり「候補 7 体のうち 6 体、1 体は 0」という確定条件を保てない。そのため本シーンには配置しない。Shocked → `CanAttack=false` の実敵確認は、候補 1 体を非アクティブ化し射程内（攻撃範囲 4m / `KeepDistance` 2m）に `EnemyGrunt` を置く追補手順として実施できる（本番配線済みのためシーン調整のみで対応可能）。

## 操作

| Key | 動作 |
| --- | --- |
| 左クリック | PlayerInput 経由で実射撃 |
| U | `RequestUpgrade(Chain.asset)` 装着（連打は OnStack 経路） |
| O | `RequestUpgrade(他モジュール)` 同時装着 |
| R | ターゲット リセット（HP・ヒット・Shocked も消す） |
| T | ターゲットの有効/無効トグル |
| G | 銃オブジェクトの有効/無効トグル |
| P | Title → Stage 開始 / GameOver・Passthrough → Title 復帰（InStage→Title は正規遷移なし） |
| F9 | Snapshot を Console へログ |

## 配置レイアウト（Dense / Sparse / Isolated）

`L` キーで 密集 → 散開 → 単独 を循環する。切り替え時に命中数・HP・Shocked をリセットする。eval からは `SetLayout("Sparse")` でも切り替えられる。位置は Controller 内の定数で、シーンには保存されない（Play を抜けると密集配置へ戻る）。初撃点は常に `(0, 1.2, 2.3)`。

| レイアウト | 配置 | 期待結果 |
| --- | --- | --- |
| Dense | 既存の8体（互いに2m以内） | T1 + 候補6体が命中し、残り1体は 0 ヒット |
| Sparse | T2 は初撃点から1.8m / T3 は T2 の着弾点から2.1m / T4 は初撃点から2.5m・T2 の着弾点から1.8m、T5〜T8 は退避 | T1・T2・T4 が命中し T3 は 0 ヒット。セグメント3本で連鎖が止まる |
| Isolated | T1 のみ射線上、他は退避 | T1 のみ命中。伝播なし・Shocked なし・セグメント1本 |

Sparse は半径2mの境界と探索中心の2点を同時に見るための配置。T4 が初撃点から2.5m（半径外）でも T2 の着弾点から1.8mで命中すれば、探索中心が「直前の着弾点」であることの確認になる。T3 は逆に、どの着弾点からも2m超で命中しない。

## 確認項目

- 通常弾 + 電撃弾の同時発射: U 後に 1 クリック。Target 1 に基本弾 + 電撃初段の 2 ヒット、伝播先に 1 ヒットずつ入る（現ワークツリー実装は初撃にも `ShotSpec.Damage` を通す）。
- 6 体上限 / 7 体目: 候補 7 体のうち 6 体だけヒットし、残り 1 体の `hits=0` を Snapshot / ログで確認。
- 同一対象への二重伝播なし: 伝播先の `frameHits` が 1 のままであること、同一フレームに同一ターゲットのログが 2 行出ないこと。複数 Collider の Target 1 も同じ規則。
- Shocked 3 秒: 伝播先だけが `Shocked duration=3` を受け取り、Snapshot の `shocked=残り/3s` が 3 秒で `off` に戻る。初撃の Target 1 には付与されない。実敵配置時は Shocked 中 `CanAttack=false`、解除後に再び攻撃できることを目視/ログで確認（`EnemyHealth` / `EnemyAttack` の並行変更はワークツリーに反映済み）。
- 別モジュール同時装着: O で他モジュールを適用し、Snapshot の `modules=` に 2 種が出る。1 クリックで双方の ShotSpec が実行されることをターゲット ヒットで確認。
- phase / disable / reuse: P で Title に戻ると `modules=none` になり、`runtimeDelta` が増えないこと。Stage に戻して U → 射撃を繰り返してもモジュールやランタイムオブジェクトが蓄積しないこと。G の無効/再有効でも射撃が止まり・復帰すること。
- コンボ: Snapshot の `combo=` が命中対象ごとに増えること。現ワークツリー実装は伝播先にも `ApplyDamageTo`（`ReportHitLanded`）を通すため、初撃 + 伝播分の対象数ぶん加算される見込み。

## 確認済み / 未確認

数値実測を Play Mode + Pipeline eval で実施。入力は実 `PlayerInput` → `GunWeapon` 経路を維持し、`PlayerInput.FireHeld` を private setter 経由で注入する「シミュレーション」を使った（`GunWeapon.Fire` 直接呼び出しは不使用。OS 実マウス注入は安全な手段が無いため未使用）。

- no-module: モジュール無しで 5 発相当、T1 のみ命中（hits=5・combo=5）、伝播なし。
- 装着: U 後の modules=ChainLightningModule、socket 直下へ Prefab インスタンス生成（sceneObjects 75→77）。
- Chain のみ 4 発相当: T1 hits=8（基本+初撃）/shot、T2-6・T8 hits=4（伝播 6 体・1 体 1 ヒット）、T7 hits=0（7 体目未命中）。Shocked は伝播先のみ duration=3（残 1.75s → off を確認）、combo=37。
- Stack: U 2 回目でも modules は 1 エントリのまま・インスタンス重複なし（sceneObjects 不変・runtimeDelta も +2 のまま）。
- Laser 同時装着: modules=ChainLightningModule,LaserModule、1 クリック相当で T1 にレーザー 30 + 初撃 40 の 2 ヒット/shot、伝播 6 体継続（combo=53）。
- disable: gunActive=False で注入しても全ターゲット無傷、True で再開（combo=69）。
- phase/reuse: GameOver→Title のセッションリセットで modules=none・runtimeDelta=0、InStage 再入 + U + 射撃でモジュール再装着・伝播再現（combo=40）。ランタイムオブジェクトの蓄積なし。
- 実敵 CanAttack（HP を検証時のみ 1000 に一時設定、脳/移動/アニメ無効化、候補 7 体は非活性化）: 前 IsShocked=false / `CanAttack=true`（距離 2.92m<4m・クールダウン経過）→ 実伝播で Shocked 付与後 IsShocked=true / `CanAttack=false` → 約 3 秒後 IsShocked=false / `CanAttack=true`。敵 HP は 40 ダメージ数発で 1000→640（生存）。一時変更は Play 中のみで保存なし。
- 注意: 同距離の対称配置（T6/T7）は伝播選択が距離探索順に依存し、バースト間で「どちらが 7 体目」が入れ替わる。6 体に届かないという上限は維持。
- P キーは正規遷移に合わせて修正済み: Title → `RequestStartGame`、GameOver / Passthrough → `RequestReturnToTitle`、InStage などは遷移せず案内ログのみ。フェーズリセット検証は GameOver→Title 経路で実施。
- Console の例外・MissingReference・CS エラーは無し（Editor.log 確認）。AudioListener 重複も解消済み。

## 仕様未確定（記録のみ・過剰設計しない）

- `GunWeapon.ExecuteLightning` / `ChainLightningModule` / `Chain.asset` / `ChainLightningModule.prefab` / 本 Sandbox Scene はすべて本初期コミットに含む。統合前のため、このページの期待値は統合後の実装差分と照合して確定する。
- `ChainLightningModule` は `ChainRadius` / `ShockDuration` を Inspector から ShotSpec に設定済み（既定は半径 2m・Shocked 3 秒）。GunWeapon 側の既定値は ShotSpec が 0 の場合のフォールバックとして残る。
- 初撃対象が電撃ダメージを受けるか・Shocked が付くかは本Issue本文に明記されていないが、現ワークツリー実装は「初撃にもダメージ、Shocked は伝播先のみ」としている。実装差分に合わせて期待値を固定する。
- 伝播先の選択は現ワークツリー実装で直近の着弾点から距離順（`OverlapSphereNonAlloc` + 距離ソート）と決定的。同距離のタイブレーク順は未定義だが、この 7 体配置では影響しない想定。
- 伝播によるコンボ加算は現ワークツリー実装では対象ごとの `ApplyDamageTo`（1 体 1 加算）に見える。スナップショットの `combo=` で実測して確定する。
- この 2 コンポーネントは現ブランチの確定 API（`IDamageable` / `IStatusReceiver` / `GameManager.RequestUpgrade`）だけで動く。実敵での攻撃不可確認はシーン配線と並行変更（`EnemyHealth.IsShocked` / `EnemyAttack.CanAttack`）に依存する。
- 伝播雷撃の専用エフェクトは本番配置済み（`Assets/_Project/Scripts/Effects/Gun/Lightning/`、`Assets/_Project/Prefabs/Effects/ChainLightning/`、`Assets/_Project/Materials/Effects/ChainLightning/`）。ランタイムオブジェクト数は `runtimeGOs`（`Resources.FindObjectsOfTypeAll`）で監視する。

## 統合Play Mode検証（継続・2026-09-25）

前回と同じ `ChainLightningGameplayTest.unity` を開き、実 `GameManager.RequestUpgrade` / 実 `PlayerInput`→`GunWeapon` 経路で再検証した。入力は前回同様、`PlayerInput.FireHeld/FirePressed` を private setter へ注入するシミュレーション（OS 実コントローラ相当ではない）。今回は Controller に `SimulateFireHold()` / `EffectSnapshot()` / `StartSingleShotProbe()` を追加し、隠しGO（`Resources.FindObjectsOfTypeAll<ChainLightningEffect>`・hideFlags 含む）と再生セグメント両端座標を直接観測した。

### 実測（この回）

- 1発 → PEAK `E0 playing=True active=7`。セグメント両端は muzzle→T1命中点→隣接6体へ連鎖し、各セグメントの `to` が次の `from` と一致（`runtimeGOs=1`）。
- 自然停止: `NATURAL_STOP frames=14`（別回 17）で `playing=False active=0`。0.2s 相当で消え、GO は残ったまま再利用される。
- 外れ時生成なし: 全ターゲット無効で 1 発 → 全 `hits=0`・`runtimeGOs=0`（実行前生成なし）。
- 非増殖: Chain stack×3・連射6発後も `runtimeGOs=1`、`sceneObjects` は 75→77（module+Cube）のまま。
- disable: burst 中に gun 無効 → `E0 playing=False active=0`・ヒット増加停止。再enable＋1発で再生（T1 hits=2・伝播6体・Shocked 再付与）。
- no-module: モジュール無し 1 発 → T1 hits=1（基本のみ）・伝播なし・`runtimeGOs=0`。
- Laser co-install: `modules=ChainLightningModule,LaserModule` で 1 発 → T1 hits=2（Laser 30 + 雷 40。Laser は `ReplacesBasic=true` のため基本弾なし）、伝播6体・T7=0。`sceneObjects=78`（chain module+Cube+Laser module）。
- Phase/Session Reset（P キーと同一の `ToggleTitleAndStage()` 経路）: GameOver→Title で `modules=none`・`combo=0`・destroy 確定後 `sceneObjects=75`・`moduleClones=0`・`E0 playing=False`。Title→InStage→再装着→1 発で PEAK `active=7` 再生、`runtimeGOs=1` のまま（増殖なし）。

### 未検証（この回の後も残る）

- overheat の実行実測: Editor の FPS が高くフレーム保持が実時間換算で短いため、閾値跨ぎの Stop 観測は未達。`GunWeapon` の `StopChainLightning()` 呼び出しは静的確認済み。
- 実敵（`EnemyGrunt`）での Shocked → `CanAttack=false` は今回未実施（前回のシーン調整手順は維持）。
- Quest 実機・OS 実コントローラ入力は未実施（シミュレーション入力のため）。

### Cube 子（記録のみ・変更なし）

`ChainLightningModule.prefab` の `Cube` 子（MeshFilter/MeshRenderer enabled・Collider なし・URP 既定マテリアル）は装着時に muzzle 直下へ実体化し、`worldPos=(0,1.20,0)`・`lossyScale=(0.02,0.10,0.20)`（親ガンのスケール継承）で白い Box が映る。当たり判定への影響は無いが視覚（影含む）への影響はあり得る。担当外のため編集せず記録のみ（`LaserModule.prefab` も同傾向の placeholder を持つ）。

## ターゲット縮小と配置レイアウト 実測（2026-09-26）

見た目とコライダを同じ寸法に揃え、伝播位置が目視で判定できるようにした回。ターゲットは `0.4m 角`（旧: 見た目 `0.52x0.48x0.52` / コライダ `0.6x0.82x0.55`）で、8体すべて `body bounds == コライダ和集合`（誤差 0.0000）。8体の全ペアで間隔 0.25m 以上を確保した。

- Dense: 1発につき T1 + 候補6体が命中。9発で T2/T3/T4/T5/T8 が各9ヒット、T6/T7 は合計9（同距離のためバースト間で除外される側が入れ替わる）。7体目が 0 のままである点は維持。
- Sparse: 8発で T1=16（基本 + 初撃）、T2=8、T4=8、T3・T5〜T8=0。Shocked は T2/T4 のみで T1 は off。combo=32（1発あたり T1基本 + 初撃 + T2 + T4）。
- Sparse の再生セグメントは3本で、終点は `(0,1.2,2.3)`（T1前面）→ `(1.8,1.2,2.3)`（T2）→ `(1.8,3.0,2.3)`（T4）。全終点が最寄りボディ表面から `dist=0.00000`。
- Isolated: 8発で T1=16 のみ。T2〜T8 は 0 ヒット、Shocked なし、伝播セグメントなし。
