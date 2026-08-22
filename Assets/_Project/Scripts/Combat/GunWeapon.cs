using UnityEngine;

/// <summary>
/// 銃の射撃判定。入力(#37)を読み、発射レートに従って光線を飛ばし、
/// 当たった物が IDamageable なら TakeDamage を呼ぶ。相手が敵か障害物かは知らない（タグ分岐しない）。
/// PlayerRig 内に置き、他 Prefab は触らない。
/// </summary>
public sealed class GunWeapon : MonoBehaviour
{
    [Header("参照（同 Prefab 内・ドラッグ）")]
    [SerializeField]
    private Transform _muzzle; // 銃口。ここから前方(+Z)へ撃つ

    [SerializeField]
    private PlayerInput _input; // #37 の入力窓口。OVRInput は直接読まない

    [Header("設定")]
    [SerializeField]
    private WeaponStats _stats; // 攻撃パラメータ（構造体）

    [SerializeField]
    private LayerMask _damageableMask; // ★Inspector で Damageable レイヤーだけを選ぶ

    // 発射レート制限に使う。次に撃てる時刻。
    private float _nextFireTime;

    private bool _isActive = false;

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        _isActive = GameManager.Instance == null || GameManager.Instance.Phase == GamePhase.InStage;
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.InStage)
        {
            _isActive = true;
        }
        else
        {
            _isActive = false;
        }
    }

    private void Update()
    {
        Debug.DrawRay(_muzzle.position, _muzzle.forward * _stats.Range, Color.red);
        // TODO(B: 設計): 入力を読み、撃つべきか判断して Fire() を呼ぶ
        //   ・入力は _input のプロパティを読む（FireHeld / FirePressed のどちらで撃つか設計判断）
        //   ・発射レート（_stats.FireRate = 1秒あたり発射数）を "今の時刻" と _nextFireTime で制限する
        //     ・間隔は何秒か？ 撃ったら次に撃てる時刻をどう更新するか？
        if (_isActive)
            return;

        if (_input.FireHeld)
        {
            if (Time.time - _nextFireTime > 0)
            {
                _nextFireTime = Time.time + 1 / _stats.FireRate;

                Fire();
            }
        }
    }

    private void Fire()
    {
        // TODO(A: 調べる): _muzzle の位置から前方へ光線を飛ばし、最初に当たった物を取る
        //   ・当てる相手は _damageableMask に限定、射程は _stats.Range
        //   ・当たり情報（位置・法線・当たった Collider）を受け取る型を調べて out で受ける
        //
        // 当たったら:
        //   ・当たった Collider から IDamageable を「親をたどって」取得する
        //     （なぜ子ではなく親をたどるのか、理由を言えるように）
        //   ・取得できたら TakeDamage(new DamageInfo(...)) を呼ぶ（第4引数の DamageType は？）
        //   ・相手の BuildsCombo が true のときだけ、GameManager に命中を報告する
        //     （GameManager が無い Sandbox でも落ちない書き方で。#32 のどの記法か思い出す）
        //   ・命中報告は1発1回。外したら報告しない
        //   ・SpawnHitEffect(hit) を呼ぶ
        Vector3 rayVector = _muzzle.forward;
        Ray ray = new Ray(_muzzle.transform.position, rayVector);
        RaycastHit hit;
        if (Physics.Raycast(ray, out hit, _stats.Range, _damageableMask))
        {
            IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null)
            {
                target.TakeDamage(
                    new DamageInfo(_stats.Damage, hit.point, hit.normal, DamageType.Gun)
                );
                if (target.BuildsCombo)
                {
                    GameManager.Instance?.ReportHitLanded(DamageType.Gun);
                }
                SpawnHitEffect(hit);
            }
        }
    }

    private void SpawnHitEffect(RaycastHit hit)
    {
        // 演出。M1 は空でよい（必要なら Debug.DrawLine などで当たりを可視化）。
    }
}
