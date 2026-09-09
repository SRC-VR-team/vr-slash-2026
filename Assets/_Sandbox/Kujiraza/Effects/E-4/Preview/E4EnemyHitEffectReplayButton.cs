using UnityEngine;

public sealed class E4EnemyHitEffectReplayButton : MonoBehaviour
{
    E4EnemyHitEffect effect;
    void Awake() => effect = FindFirstObjectByType<E4EnemyHitEffect>(FindObjectsInactive.Include);
    void OnGUI()
    {
        if (effect != null && GUI.Button(new Rect(24f, 24f, 180f, 52f), "Replay E-4"))
            effect.Play();
    }
}
