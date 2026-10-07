# ドレインモジュール検証

## 対象

- Issue: #163
- シーン: `SwordDrainGameplayTest.unity`
- UpgradeData: `Assets/_Project/Data/Upgrades/Drain.asset`
- モーション: `Sword/Templates` のテンプレートが参照する
  `Shared/MotionPlayback/Samples/SwordSwingSample.json`
- 実測モーションの再生基盤そのものは
  `Sword/Foundation/SwordMotionFoundation.unity` で検証済みの共有物を使用する。

## 手順

1. `SwordDrainGameplayTest.unity` を開いて Play Mode に入る。
2. `U` で本番の `GameManager.RequestUpgrade()` 経由で Drain を装着する。
3. `F1`〜`F8`、`Tab`、`[` / `]` で録画された振りを再生する。
4. HPを減らした状態で複数回命中させ、回復するケースと回復しないケースを確認する。
5. `U` を再度押し、同じ `DrainModule` インスタンスが増えず、`OnStack` が何もしないことを確認する。
6. `G` による剣の無効化・再有効化、`P` による Title / InStage 切り替え、再攻撃で状態や子オブジェクトが増殖しないことを確認する。

## 期待値

- Drain は Sword の `grip` ソケットに1個だけ装着される。
- 発動確率の初期値は30%。
- 発動時の回復量は `GameManager.Instance.MaxHp * 0.05`。
- 回復処理は `GameManager.RequestHeal()` を経由する。
- 障害物（`Target 6 (Obstacle)`）への命中では発動しない。
- 同じ強化の再取得では `OnStack` は何もしない。
- モジュール未装着時の通常斬撃とコンボ挙動は変わらない。

## 検証状態

| 項目 | 状態 |
|---|---|
| テンプレートが実測モーションを再生すること | 静的確認済み |
| `SwordWeapon` のモジュール配線 | コンパイル確認済み |
| Drain のPrefab・UpgradeData・Catalogs接続 | 静的確認済み |
| Editor Play Modeでの回復発動 | 未確認 |
| Quest実機・実コントローラー | 未確認 |
