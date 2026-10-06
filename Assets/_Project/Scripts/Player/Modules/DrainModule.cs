using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.SceneManagement;
#endif

/// <summary>剣で命中した相手から、確率で最大HP比率ぶん回復する。</summary>
public sealed class DrainModule : MonoBehaviour, IWeaponModule
{
    [Header("ドレイン")]
    [SerializeField, Range(0f, 1f)]
    private float _activationChance = 0.3f;

    [SerializeField, Range(0f, 1f)]
    private float _maxHpHealRatio = 0.05f;

    public void OnHit(in HitContext ctx)
    {
        if (ctx.Weapon != WeaponKind.Sword ||
            ctx.Target == null ||
            !ctx.Target.BuildsCombo)
            return;

        float activationChance = Mathf.Clamp01(_activationChance);
        if (activationChance <= 0f || Random.value >= activationChance)
            return;

        GameManager gameManager = GameManager.Instance;
        if (gameManager == null)
            return;

        float amount = Mathf.Max(0f, gameManager.MaxHp)
            * Mathf.Clamp01(_maxHpHealRatio);
        if (amount > 0f)
        {
            gameManager.RequestHeal(amount);
#if UNITY_EDITOR
            ShowSandboxFeedback(ctx, amount);
#endif
        }
    }

#if UNITY_EDITOR
    private static void ShowSandboxFeedback(in HitContext ctx, float amount)
    {
        if (!Application.isEditor ||
            !SceneManager.GetActiveScene().path.Contains("/_Sandbox/"))
        {
            return;
        }

        string targetName = ctx.Target != null ? ctx.Target.GetType().Name : "Unknown";
        Debug.Log(
            $"[DrainModule][Sandbox] 発動 target={targetName} heal={amount:0.##} " +
            $"point={ctx.Point}");

        if (!IsFinite(ctx.Point))
            return;

        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "DrainSandboxFeedback";
        marker.hideFlags = HideFlags.HideAndDontSave;
        marker.transform.position = ctx.Point;
        marker.transform.localScale = Vector3.one * 0.12f;

        Collider collider = marker.GetComponent<Collider>();
        if (collider != null)
            Destroy(collider);

        Renderer renderer = marker.GetComponent<Renderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
            ?? Shader.Find("Unlit/Color");
        Material material = shader != null ? new Material(shader) : null;
        if (material != null)
        {
            material.color = new Color(0.2f, 1f, 0.65f, 1f);
            renderer.sharedMaterial = material;
            Destroy(material, 0.5f);
        }

        Destroy(marker, 0.4f);
    }

    private static bool IsFinite(Vector3 value)
    {
        return
            float.IsFinite(value.x) &&
            float.IsFinite(value.y) &&
            float.IsFinite(value.z);
    }
#endif
}
