# E-13 ドレインエフェクト検証

## 対象

- Issue: #127
- 組み込み先: `Assets/_Project/Prefabs/Player/PlayerRig.prefab`
- 発動元: `DrainModule.Activated`

## 静的確認

- `DrainEffect` は `IPlayableEffect` を実装し、`Play` / `Stop` / 自然終了後の非表示を持つ。
- エフェクトPrefabは `DrainEffectPlayer` が型付き参照を保持し、初回に1個だけ生成する。
- `DrainModule` の判定・確率・回復量は変更せず、回復要求の直後に通知する。
- 実行時コードに `Shader.Find` / `Resources.Load` を追加しない。

## Play Mode確認

1. `SwordDrainGameplayTest.unity` を開いて Play Mode に入る。
2. `U` で Drain を装着し、攻撃対象の `BuildsCombo` が有効な状態で振りを再生する。
3. 発動時にプレイヤー中心から緑青色の球面螺旋と葉片が現れ、約0.72秒・一周で消えることを確認する。
4. 連続発動、剣の無効化・再有効化、Title / InStage 切り替え後も、`DrainEffect` のインスタンスが増殖しないことを確認する。
5. 障害物への命中や Drain 未装着時には表示されないことを確認する。

## 未確認

- Quest実機、実コントローラー、ステレオ表示の実機確認。
