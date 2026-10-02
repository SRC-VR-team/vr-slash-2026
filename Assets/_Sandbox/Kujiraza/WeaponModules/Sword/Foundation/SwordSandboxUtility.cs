using UnityEngine;

/// <summary>【Sandbox 専用】剣の基盤シーンとモジュール検証シーンで共通の小物。</summary>
public static class SwordSandboxUtility
{
    public static int CountSceneObjects()
    {
        int count = 0;
        foreach (GameObject candidate in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (candidate.scene.IsValid() && candidate.hideFlags == HideFlags.None)
                count++;
        }

        return count;
    }

    public static void TogglePhase()
    {
        GameManager manager = GameManager.Instance;
        if (manager == null)
        {
            Debug.LogWarning("[SwordSandbox] GameManager がありません。");
            return;
        }

        if (manager.Phase == GamePhase.Title)
            manager.RequestStartGame();
        else
            manager.RequestReturnToTitle();
    }

    public static string Describe(ControllerRecordingPlayer player, SwordWeapon sword)
    {
        string phase = GameManager.Instance != null ? GameManager.Instance.Phase.ToString() : "NoGameManager";
        string playback = player != null ? player.Snapshot() : "playback=none";
        Transform hand = player != null ? player.HandAnchor : null;
        string handPose = hand != null ? $"{hand.position:F3}" : "none";
        string swordState = sword != null ? sword.gameObject.activeInHierarchy.ToString() : "none";
        string input = player != null && player.PlayerInput != null
            ? player.PlayerInput.enabled ? "live" : "injected"
            : "none";
        return $"phase={phase} {playback} hand={handPose} sword={swordState} playerInput={input}";
    }
}
