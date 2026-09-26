# 武器エフェクト統一ルール

武器エフェクトをビルドでも確実に表示し、名前と仕様を揃えるためのルール（#179）。
対象は `Assets/_Project/Scripts/Effects` 以下の武器エフェクトと、それが使う `Assets/_Project/Scripts/Shaders` のShader。Water など武器エフェクト以外は対象外。

## 1. 名前

- クラス名・ファイル名に E番号を付けない。E番号はクラスの説明コメントに書く。
  例：`/// <summary>E-5 銃の爆発エフェクト。</summary>`
- クラス名は `<名前>Effect`。名前空間が無いため、他と衝突しにくい具体的な名前にする。`Laser` や `Explosion` のような一般的な単語だけになる場合は、カテゴリを前に付ける（例：`GunLaserEffect`）。
- prefab名はクラス名と同じにする。
- Shaderの内部名は `VR2026/Effects/<名前>`、ファイル名は `<名前>.shader`。個人名は使わない。
- Materialを使う場合、名前は `<名前><役割>.mat`（例：`ChainLightningGlow.mat`）。

## 2. 置き場所

| 種類 | 置き場所 |
|---|---|
| スクリプト | `Assets/_Project/Scripts/Effects/<カテゴリ>/<対象>/` |
| Shader | `Assets/_Project/Scripts/Shaders/` |
| Material | `Assets/_Project/Materials/Effects/<カテゴリ>/` |
| 本番用prefab | `Assets/_Project/Prefabs/Effects/<カテゴリ>/<クラス名>.prefab` |
| 共通インターフェース | `Assets/_Project/Scripts/Core/` |
| プレビュー用シーン・コンポーネント | `Assets/_Sandbox/` 内（`_Project` に置かない） |
| ビルド前チェック | Editor専用フォルダ |

`<カテゴリ>` は `Gun` / `Slash` / `Enemy` など、スクリプトのフォルダと同じ分類を使う。

## 3. Inspectorの欄

- `[SerializeField] private Type _camelCase;` で書く。
- 共通の欄名：Shaderは `_shader`、Materialは `_material`、再生時間は `_duration`、全体の大きさは `_size`。
- 形が特殊なものだけ個別の欄を追加してよい（例：`_length`、`_coreRadius`）。
- 色は `_<役割>Color`（例：`_glowColor`、`_coreColor`）。
- 既存の欄名を変えるときは `[FormerlySerializedAs("旧名")]` を付け、設定済みの値を残す。

## 4. 再生・停止

- 共通インターフェース `IPlayableEffect`（`bool IsPlaying { get; }` / `void Play()` / `void Stop()`）を実装する。
- 表示位置と向きは、呼び出し側が `transform` を設定してから `Play()` する。
- 追加の情報が必要なら、引数付きの `Play` や専用のメソッドを追加してよい。武器側で専用インターフェースがある場合はそれも実装する。
- 再生が終わったら `SetActive(false)` で自分を非表示にする。`Stop()` はすぐ非表示にし、再利用できる状態に戻す。
- Shader・Materialはprefabから参照する。`Shader.Find` や `Resources.Load` など、名前で探す処理は使わない。
- 参照が空なら `Debug.LogError` を1回だけ出し、何も作らない。

## 5. 呼び出し側

- prefabはエフェクトのクラスの型で持つ。例：`[SerializeField] private GunExplosionEffect _explosionEffectPrefab;`
- prefabは再生する側（例：`GunWeapon`）が直接持つ。モジュールや `IWeaponModule` のspecを経由しない。
- 最初に1回 `Instantiate` して使い回す。同時に複数表示するものは、必要な数だけ作って使い回す。

## 6. プレビューとEditor用コード

- `_Project` の実行時コードに、プレビュー用コンポーネントや `[ExecuteAlways]` を置かない。
- エディタ用プレビューは `internal void ApplyEditorPreview(float progress)` に統一する。
- 再生ボタンは、`IPlayableEffect` 経由で動く共通の `EffectPreviewReplayButton` にまとめる。エフェクト固有の型は追加しない（マージ時の衝突を避けるため）。
- ビルド前チェックで、エフェクトのprefab参照とShader・Material参照が空でないことを確認する。

## 7. 名前を変えるときの注意

- クラス名とファイル名は同時に変え、`.meta` を残してGUIDを維持する。
- 変更した名前を参照している箇所は、Sandboxも含めてすべて直す。

## 特例：既存エフェクトの移行対応表

ルール制定時点でマージ済み（またはマージ見込み）のエフェクトの移行先。新しく作るエフェクトは上のルールに従い、この表には追加しない。

| E番号 | 旧クラス名 | 新クラス名 | Shader内部名 / ファイル | 本番用prefab |
|---|---|---|---|---|
| E-1 | `E1NormalSlashEffect` | `NormalSlashEffect` | `VR2026/Effects/NormalSlash` / `NormalSlash.shader` | `Prefabs/Effects/Slash/NormalSlashEffect.prefab` |
| E-4 | `E4EnemyHitEffect` | `EnemyHitEffect` | `VR2026/Effects/EnemyHit` / `EnemyHit.shader` | `Prefabs/Effects/Enemy/EnemyHitEffect.prefab` |
| E-5 | `E5ExplosionEffect` | `GunExplosionEffect` | `VR2026/Effects/GunExplosion` / `GunExplosion.shader` | `Prefabs/Effects/Gun/GunExplosionEffect.prefab` |
| E-7 | `E7LaserEffect` | `GunLaserEffect` | `VR2026/Effects/GunLaser` / `GunLaser.shader` | `Prefabs/Effects/Gun/GunLaserEffect.prefab` |
| E-12 | `ChainLightningEffect` | `ChainLightningEffect`（変更なし） | `VR2026/Effects/ChainLightning` / `ChainLightning.shader` | `Prefabs/Effects/Gun/ChainLightningEffect.prefab` |

個別の補足：

- E-5：大きさは `Play(float radius)` で渡す。
- E-7：`ILaserShotEffect` も実装する。長さ・太さは `_length` / `_coreRadius` などの個別の欄を使う。
  - 既存の表示・挙動を維持するため、持続中の `Stop()` は0.12秒の収束後に非表示にする。
- E-12：PR #176 でマージ済み。すでにprefabとMaterialを使う作りのため、主な移行内容は次のとおり。
  - `Shader.Find` によるフォールバックを削除する。
  - prefabを `ChainLightningModule` 経由ではなく `GunWeapon` が直接持つ。
  - Materialを `Materials/Effects/Gun/` に、prefabを `Prefabs/Effects/Gun/` に移す。
  - 区間ごとの再生（`PlaySegment` など）は、専用のメソッドとして残す。
- E-8：#179 の対象外。#179 の完了後に、このルールに合わせて統一する。
