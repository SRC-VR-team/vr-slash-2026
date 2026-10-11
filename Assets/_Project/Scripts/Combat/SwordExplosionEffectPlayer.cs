using UnityEngine;

[DisallowMultipleComponent]
public sealed class SwordExplosionEffectPlayer : MonoBehaviour
{
    [SerializeField]
    private GunExplosionEffect _explosionEffectPrefab;

    private GunExplosionEffect _instance;

    public GunExplosionEffect CurrentEffect => _instance;

    private void Awake()
    {
        if (_explosionEffectPrefab == null)
        {
            Debug.LogError("[SwordExplosionEffectPlayer] _explosionEffectPrefab が未設定です。", this);
            return;
        }

        _instance = Instantiate(_explosionEffectPrefab);
        _instance.name = "Sword Explosion Effect";
        _instance.Stop();
        _instance.transform.SetParent(null, true);
        _instance.gameObject.hideFlags = HideFlags.HideAndDontSave;
    }

    private void OnEnable()
    {
        SwordExplosionModule.Exploded += HandleExploded;
    }

    private void OnDisable()
    {
        SwordExplosionModule.Exploded -= HandleExploded;
        if (_instance != null)
            _instance.Stop();
    }

    private void OnDestroy()
    {
        SwordExplosionModule.Exploded -= HandleExploded;
        if (_instance != null)
            Destroy(_instance.gameObject);
    }

    private void HandleExploded(Vector3 point, float radius)
    {
        if (_instance == null)
            return;

        _instance.transform.SetPositionAndRotation(point, Quaternion.identity);
        _instance.Play(radius);
    }
}
