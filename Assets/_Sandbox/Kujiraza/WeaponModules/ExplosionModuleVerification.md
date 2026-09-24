# #162 爆発モジュール

## 決定した仮仕様

- 爆発弾はInspector設定の速度30m/sで飛び、敵に当たった地点で爆発する。
  何にも当たらない場合は発射から1.5秒後に現在位置で爆発する。
- 爆発半径は2m（ExplosionModule Inspectorで変更可能）。Colliderが球に重なる対象を含む。
- 範囲ダメージは初回60。爆発地点からColliderまでの距離がInspector設定の閾値1m以下なら全量、
  閾値を超える場合は半分とする。OverlapSphereで検出されない対象には与えない。
- 直撃ダメージは100。直撃対象は範囲ダメージの対象から除外し、同じ対象へ二重に与えない。
  このSandboxの通常弾は10なので、正面対象は通常弾10＋直撃100になる。
- 同じ爆発強化を再取得すると、範囲ダメージは+20、半径は+0.5m。直撃ダメージは100のまま。
- 同一対象の複数Colliderは爆発単位で除外する。
- Laser同時装着時は既存ReplacesBasic契約に従い「レーザー＋爆発」。通常弾の役割はレーザーが置換する。
- コンボ・OnHitはGunWeaponの共通ApplyHitを通り、爆発の各対象につき1回。

## E-5受け渡しと接続

- 元: ローカル `feat/119-explosion-effect`、commit `1d57547957a9f19082461341baf411c8120e8424`。
- 元の `Assets/_Sandbox/Kujiraza/Effects/E-5/` のPrefab、Runtime C#、Shaderと各metaのみを取り込んだ。
  Previewコード/シーンは実行時依存に含めない。
- 配置: `Assets/_Project/Scripts/Effects/Gun/Explosion/`。3アセットの内容とGUIDは元と同じ。
  見た目、半径0.42、duration0.68、Shader、演出の変更なし（攻撃判定半径とは独立）。
- `ExplosionModule._projectilePrefab → ShotSpec.ProjectilePrefab → GunWeapon.ExecuteExplosive`。
- `ExplosionModule._effectPrefab → ShotSpec.ExplosionEffectPrefab → GunWeapon.Explode / PlayExplosionEffect`。
- `ExplosionProjectile` は内蔵Cube Meshを一辺0.02mで表示し、赤いURP Unlit Materialを参照する視認用弾体。Colliderは持たず、衝突判定はGunWeaponが行う。
- 着弾位置でQuaternion.identityとして再生。E-5のOnEnable自動再生を使い、Playとの二重開始を避ける。
- 武器所有の最大8個のプール。完了済みを優先して再利用し、全て再生中なら循環再利用。
  通常4発/秒では0.68秒のバーストが重なっても全て完走できる。
- トリガーrelease後は発生済みバーストが自然終了。非InStage/武器disableでは全てStop。
  武器破棄時は全インスタンスを破棄し、E-5自身が生成Mesh/Material/子を片付ける。

## 再現

`ExplosionModuleGameplayTest.unity`を開きPlayする。既存Laser SandboxのGameSystem / PlayerRig Prefabと設定を踏襲。
GameManager → UpgradeSystem → WeaponModuleHost、PlayerInput → GunWeapon → IDamageableの本番経路を使用。

- 左クリック/左トリガー: 射撃。U: 爆発取得（再度でstack）、L: Laser取得、R: HPリセット。
- G: 武器disable/re-enable、P: Title/InStage切替（モジュールreset）、A: 銃口へ標的列を再整列、F9: Snapshot。
- `Direct`: 正面4m、複数Collider。`Near Right`: 横1m、IDamageableは親、Colliderは2個の子。
- `Near Left`: 横-1m。`Outside Radius`: 横1.6m（Collider最近接点が1m超、爆発半径2m内）。
  `Laser Far`: 正面8m、範囲外だがレーザーは届く。
- 各標的のHP/命中数、コンボ、E-5インスタンス/生成Renderer数/位置をSnapshotで確認する。

### 再実行可能なEditor検証

Play開始後に `Tools > Weapon Modules > Verify Explosion (Play Mode)` を実行する。
`ExplosionModuleVerification.Run(outputDirectory)` でも呼び出せる。
Unityの `Input.SimulateTouch` のマウス互換入力を使い、PlayerInput自身に入力を読ませる。
GunWeaponのprivate FireやPlayerInputのプロパティを直接操作しない。
通常入力では検証コントローラーは射撃せず、左クリック/コントローラーをそのまま使える。

自動検証は一時的なOnHit観測モジュールもRequestUpgradeで装着し、命中数/ダメージ通知を検査する。
最後はPlay中の銃を破棄してエフェクトの解放を検証するため、手動確認を続ける場合はPlayを再開始する。
ログ `verification.txt` とGame View画像 `explosion-gameplay.png` は指定先（メニュー実行時はOS一時フォルダ）へ出力する。

## 検証結果

接続中Unity 6000.4.2f1で更新仕様の自動検証 PASS。

- no-module通常弾、通常＋爆発、2スタック、範囲内対象、範囲外対象、親IDamageable、複数Colliderを数値検証。
- 弾速30m/s、PrefabのCube・一辺0.02m・赤いURP Material参照をInspector設定とPrefabから確認。
- 直撃100、範囲60、2スタック範囲80を確認。`Outside Radius` は距離1m超かつ半径2m内として、1スタック30、2スタック40の半減値を数値検証した。
- Fuse missの1.5秒爆発を確認。
- 複数Colliderは最短距離を採用して1対象1回に集約。16件超のColliderバッファ拡張も確認。
- 非Damageable Collider通過、Laser同時装着、武器disable/re-enable、Title遷移とsession resetを確認。
- 連射、E-5の8個/40 Renderer上限、自然終了、武器破棄後のE-5/E-7/生成Material解放を確認。
- Quest実機・実コントローラーは未検証。
