using UnityEngine;

// E-8 発射状況の確認用。Play モードで発射を再現し、連射時の打ち切り(重なり防止)を目視確認する。
[DisallowMultipleComponent]
public sealed class GunMuzzleShotPreviewController : MonoBehaviour
{
    [SerializeField, Min(0.05f)] float fireInterval = 0.25f;

    GunMuzzleEffect effect;
    bool autoFire;
    float nextFireTime;

    void Awake() => effect = GetComponent<GunMuzzleEffect>();

    void Update()
    {
        if (!Application.isPlaying || effect == null || !autoFire)
            return;

        if (Time.time >= nextFireTime)
            PlayShot();
    }

    void PlayShot()
    {
        effect.Play();
        nextFireTime = Time.time + fireInterval;
    }

    void OnGUI()
    {
        if (!Application.isPlaying)
            return;

        if (effect != null && GUI.Button(new Rect(24f, 24f, 200f, 44f), "Fire"))
            PlayShot();

        autoFire = GUI.Toggle(new Rect(24f, 80f, 200f, 32f), autoFire, "Auto fire");
    }
}
