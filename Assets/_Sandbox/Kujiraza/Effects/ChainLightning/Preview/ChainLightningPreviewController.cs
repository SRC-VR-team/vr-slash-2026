using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 伝播雷撃プレビュー用コントローラー。専用プレビューシーンで Play/Stop/反復再生を操作する。
/// 本番の GunWeapon / モジュールには触れず、ランタイム契約（PlaySegment / Stop / IsPlaying）だけを使う。
/// </summary>
public sealed class ChainLightningPreviewController : MonoBehaviour
{
    /// <summary>プレビュー用チェーン（最大7セグメント・各ホップは2m以内）。</summary>
    public static readonly Vector3[] ChainPoints =
    {
        new Vector3(-1.15f, 0.1f, 0.1f),
        new Vector3(-0.62f, 0.38f, 0.82f),
        new Vector3(0.02f, -0.12f, 1.45f),
        new Vector3(0.7f, 0.28f, 0.95f),
        new Vector3(1.12f, -0.22f, 0.2f),
        new Vector3(1.62f, 0.06f, -0.5f),
        new Vector3(1.98f, 0.14f, -1.05f)
    };

    /// <summary>2本目インスタンスのオフセット。Aと重ならない場所へ表示する。</summary>
    public static readonly Vector3 SecondInstanceOffset = new Vector3(-0.55f, 1.2f, -0.75f);

    [SerializeField] ChainLightningEffect effectA;
    [SerializeField] ChainLightningEffect effectB;
    [SerializeField, Min(0.05f)] float loopInterval = 0.45f;
    [SerializeField] bool loopEnabled;

    float nextLoopTime;

    void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            ReplayAll();
        if (keyboard != null && keyboard.digit1Key.wasPressedThisFrame)
            ReplayChain(effectA, Vector3.zero);
        if (keyboard != null && keyboard.digit2Key.wasPressedThisFrame)
            ReplayChain(effectB, SecondInstanceOffset);
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            ReplayAll();
        if (keyboard != null && keyboard.sKey.wasPressedThisFrame)
            StopAll();
        if (keyboard != null && keyboard.lKey.wasPressedThisFrame)
        {
            loopEnabled = !loopEnabled;
            nextLoopTime = Time.time + loopInterval;
        }

        if (loopEnabled && Time.time >= nextLoopTime)
        {
            nextLoopTime = Time.time + loopInterval;
            ReplayAll();
        }
    }

    public void ReplayAll()
    {
        ReplayChain(effectA, Vector3.zero);
        ReplayChain(effectB, SecondInstanceOffset);
    }

    public void ReplayChain(ChainLightningEffect effect, Vector3 offset)
    {
        if (effect == null)
            return;

        for (int i = 0; i + 1 < ChainPoints.Length; i++)
            effect.PlaySegment(i, ChainPoints[i] + offset, ChainPoints[i + 1] + offset);
    }

    public void StopAll()
    {
        if (effectA != null)
            effectA.Stop();
        if (effectB != null)
            effectB.Stop();
    }
}
