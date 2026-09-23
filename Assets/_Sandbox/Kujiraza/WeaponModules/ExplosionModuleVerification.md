# #162 爆発モジュール

## 決定した仮仕様

- 半径: 1.5m（ExplosionModule Inspectorで変更可能）。Colliderが球に重なる対象を含む。
- ダメージ: `FireContext.BaseDamage × damageMultiplier(既定1) × 累積取得数`。
  このSandboxの通常弾は10、爆発は初回10、2スタック20。距離減衰・遮蔽物判定なし。
- 直撃対象は爆発の1対象。爆発弾には別の直撃ダメージを設けない。
  通常弾10＋爆発10の計20は意図した追加攻撃。同一対象の複数Colliderは爆発単位で除外する。
- damageableMask内で最初にRaycastが当たったColliderの親にIDamageableがある場合だけ爆発する。
  miss・非Damageableへの着弾では範囲攻撃もE-5再生も行わない。
- スタックは既存Hostの同一インスタンスを更新。半径と弾数は増やさない。
- Laser同時装着時は既存ReplacesBasic契約に従い「レーザー＋爆発」。通常弾の役割はレーザーが置換する。
- コンボ・OnHitはGunWeaponの共通ApplyHitを通り、爆発の各対象につき1回。

## E-5受け渡しと接続

- 元: ローカル `feat/119-explosion-effect`、commit `1d57547957a9f19082461341baf411c8120e8424`。
- 元の `Assets/_Sandbox/Kujiraza/Effects/E-5/` のPrefab、Runtime C#、Shaderと各metaのみを取り込んだ。
  Previewコード/シーンは実行時依存に含めない。
- 配置: `Assets/_Project/Scripts/Effects/Gun/Explosion/`。3アセットの内容とGUIDは元と同じ。
  見た目、半径0.42、duration0.68、Shader、演出の変更なし（攻撃判定半径とは独立）。
- `ExplosionModule._effectPrefab → ShotSpec.ExplosionEffectPrefab → GunWeapon.ExecuteExplosive / PlayExplosionEffect`。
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
- `Near Left`: 横-1m。`Outside Radius`: 横3.5m。`Laser Far`: 正面8m、範囲外だがレーザーは届く。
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

接続中Unity 6000.4.2f1で自動検証 PASS。

- no-module通常弾、通常+爆発、2 stack、範囲内3対象、範囲外、親IDamageable/複数Collider、
  16件超のColliderバッファ拡張、miss、非Damageable着弾、コンボ/OnHitを数値検証。
- Laser同時装着、武器disable/re-enable、Title遷移とsession reset、連射2回を検証。
- 通常4発/秒ではE-5が3個/15 Rendererで安定。100発/秒の負荷検証でも8個/40 Rendererを上限に再利用。
- E-5の着弾位置一致、0.68秒後の停止、武器破棄後のE-5/E-7/生成Material解放を検証。
- Game View画像で着弾地点のE-5表示を確認。Shaderはsupported、Missing Scriptは0。
- Quest実機・実コントローラーは未検証。
