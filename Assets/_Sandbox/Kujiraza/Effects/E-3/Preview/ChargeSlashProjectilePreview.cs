using UnityEngine;

/// <summary>
/// E-3 ため斬撃の Play Mode プレビュー用の弾の代役。一定間隔でエフェクトの位置から +Y 方向へ飛び、
/// Play(Transform) で斬撃を置かせる。実際の組み込みでは弾側がこの役を持つ。
/// </summary>
public sealed class ChargeSlashProjectilePreview : MonoBehaviour
{
    [SerializeField] private ChargeSlashEffect _effect;
    [SerializeField, Min(0.1f)] private float _speed = 12f;
    [SerializeField, Min(0.1f)] private float _range = 4f;
    [SerializeField, Min(0.1f)] private float _interval = 1.2f;

    Transform projectile;
    float travelled;
    float timer;

    void Start()
    {
        projectile = new GameObject("Projectile Stand-in").transform;
        projectile.SetParent(transform, false);
        projectile.gameObject.SetActive(false);
        timer = 0.3f;
    }

    void Update()
    {
        if (_effect == null)
            return;

        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            timer = _interval;
            travelled = 0f;
            projectile.position = _effect.transform.position;
            projectile.gameObject.SetActive(true);
            _effect.Play(projectile);
        }

        if (!projectile.gameObject.activeSelf)
            return;

        travelled += _speed * Time.deltaTime;
        projectile.position = _effect.transform.position + _effect.transform.up * travelled;
        if (travelled >= _range)
            projectile.gameObject.SetActive(false);
    }
}
