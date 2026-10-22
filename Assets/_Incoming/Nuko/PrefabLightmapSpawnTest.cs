using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// PrefabLightmapData 付きプレハブを実行時に Instantiate して、ライトマップが復元されるか確認するテスト用スクリプト。
/// 空の GameObject に付け、Prefab にプレハブアセットを設定して再生する。
/// </summary>
public class PrefabLightmapSpawnTest : MonoBehaviour
{
    [SerializeField] GameObject prefab;
    [SerializeField] bool spawnOnStart = true;
    [Tooltip("2個目以降をずらして置く間隔")]
    [SerializeField] Vector3 spacing = new Vector3(10f, 0f, 0f);

    int count;

    void Start()
    {
        if (spawnOnStart) Spawn();
    }

    void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) Spawn();
#else
        if (Input.GetKeyDown(KeyCode.Space)) Spawn();
#endif
    }

    [ContextMenu("Spawn")]
    public void Spawn()
    {
        if (prefab == null)
        {
            Debug.LogWarning("[SpawnTest] Prefab が設定されていません。", this);
            return;
        }

        var pos = transform.position + spacing * count;
        var go = Instantiate(prefab, pos, transform.rotation);
        go.name = $"{prefab.name}_{count}";
        count++;

        bool hasData = go.GetComponent<PrefabLightmapData>() != null;
        Debug.Log($"[SpawnTest] {go.name} を生成しました（PrefabLightmapData: {(hasData ? "あり" : "なし")}, " +
                  $"シーンのライトマップ数: {LightmapSettings.lightmaps.Length}）", go);
    }
}
