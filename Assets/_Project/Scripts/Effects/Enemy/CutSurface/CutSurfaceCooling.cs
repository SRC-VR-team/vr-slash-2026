using UnityEngine;

/// <summary>
/// 切断面を「赤熱 → 黒曜石」へ冷ます（CutSurface.shader の _Cooling を進める）。
/// EnemyHealth が切断した破片1つずつに付ける。
///
/// ★断面のマテリアルは全破片で共有なので、値は MaterialPropertyBlock で破片ごとに渡す。
///   sharedMaterial を書き換えると、全部の断面が同時に冷めてしまう（エディタではアセットも書き換わる）。
/// ★冷えきったら Update を止める（破片が多くても毎フレームの仕事を増やさない）。
/// </summary>
public sealed class CutSurfaceCooling : MonoBehaviour
{
    private static readonly int CoolingId = Shader.PropertyToID("_Cooling");

    private MeshRenderer _renderer;
    private MaterialPropertyBlock _block;
    private int _materialIndex;
    private float _holdSeconds;
    private float _coolSeconds;
    private float _elapsed;

    /// <summary>
    /// 冷まし始める。
    /// </summary>
    /// <param name="materialIndex">断面のマテリアル番号（MeshCut は断面を最後のサブメッシュにする）</param>
    /// <param name="holdSeconds">真っ赤なまま保つ秒数</param>
    /// <param name="coolSeconds">そこから黒曜石になるまでの秒数</param>
    public void Begin(int materialIndex, float holdSeconds, float coolSeconds)
    {
        _renderer = GetComponent<MeshRenderer>();
        _block = new MaterialPropertyBlock();
        _materialIndex = materialIndex;
        _holdSeconds = Mathf.Max(0f, holdSeconds);
        _coolSeconds = Mathf.Max(0.01f, coolSeconds);
        _elapsed = 0f;
        enabled = true;
        Apply(0f);
    }

    private void Update()
    {
        _elapsed += Time.deltaTime;
        float cooling = Mathf.Clamp01((_elapsed - _holdSeconds) / _coolSeconds);
        Apply(cooling);

        if (cooling >= 1f)
        {
            enabled = false;
        }
    }

    private void Apply(float cooling)
    {
        if (_renderer == null)
        {
            return;
        }

        _renderer.GetPropertyBlock(_block, _materialIndex);
        _block.SetFloat(CoolingId, cooling);
        _renderer.SetPropertyBlock(_block, _materialIndex);
    }
}
