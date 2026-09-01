using System;
using UnityEngine;

/// <summary>
/// 脅威インジケーター（#98）。追ってくる敵の<b>方位だけ</b>を知らせる。
/// 気づく手段が無いと原因不明の被弾が続いて理不尽になる。演出ではなく酔い検証の前提条件。
///
/// ★2026-08-30 の設計変更：舷側リングをやめ、視界追従 HUD のリングに載せる。
///   このゲームは戦闘中ずっと船尾を向いているので（敵は船の後ろ半周に取り付く・#44）、
///   船に固定した表示は肝心なときに背中側へ回ってしまう。
///   位置は HudPanelAnchor（_anchor = Ring）が PlayerHudRegistry から取る。
///
/// ★方位はリング自身の正面を基準に測る。
///   リングの上（0°）＝「いま見ている向き」になるので、右後ろの敵はリングの右下が光る。
///   プレイヤーは頭の中で回転させずに読める。
///
/// ★セグメントは<b>等分でなくてよい</b>。
///   このゲームでは障害物が必ず前から、敵が後ろに取り付くので、
///   前は1つで足り、後ろは左右を見分けられるよう3つに割る、という配分になる。
///     前 0° / 右後ろ 120° / 真後ろ 180° / 左後ろ 240°
///   受け持つ範囲は「中心が最も近いもの」で決まるので、境界を手で書く必要はない。
///
/// ★表示側は「何体いるか」「どの敵か」を知らない（IThreat が渡すのは位置と予兆中かだけ）。
/// </summary>
public sealed class ThreatIndicator : MonoBehaviour
{
    [Serializable]
    private struct Segment
    {
        [Tooltip("光らせる板")]
        public Renderer renderer;

        [Tooltip("受け持つ方位の中心（度）。リングの正面が 0、右回りが正。例：右後ろ = 120")]
        public float centerDegrees;
    }

    [Header("方位ごとの表示。★等分でなくてよい（前1つ・後ろ3つ など）")]
    [SerializeField]
    private Segment[] _segments;

    [Header("この距離まで見る（m）。★遠くまで拾うと常時点灯になって情報にならない")]
    [SerializeField]
    private float _range = 15f;

    [Header("色（無し / 敵がいる / 攻撃予兆中）")]
    [SerializeField]
    private Color _off = new Color(0.12f, 0.13f, 0.16f);

    [SerializeField]
    private Color _near = new Color(0.85f, 0.85f, 0.9f);

    [SerializeField]
    private Color _alert = new Color(1f, 0.2f, 0.15f);

    [Header("予兆中の点滅の速さ（回/秒）")]
    [SerializeField]
    private float _alertBlinkHz = 4f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color"); // Built-in

    private MaterialPropertyBlock _block;

    /// <summary>セグメントごとの段階（0 = 無し / 1 = 敵がいる / 2 = 予兆中）。毎フレーム使い回す。</summary>
    private int[] _level;

    /// <summary>前フレームの段階。変化が無ければ書き込まない。</summary>
    private int[] _lastLevel;

    private void Awake()
    {
        _block = new MaterialPropertyBlock();

        int count = _segments != null ? _segments.Length : 0;
        _level = new int[count];
        _lastLevel = new int[count];

        for (int i = 0; i < count; i++)
        {
            _lastLevel[i] = -1; // 初回に必ず書き込ませる
        }
    }

    /// <summary>
    /// ★LateUpdate で行う。船と頭とリングの位置が確定した後でないと方位がずれる。
    /// </summary>
    private void LateUpdate()
    {
        if (_segments == null || _segments.Length == 0)
        {
            return;
        }

        for (int i = 0; i < _level.Length; i++)
        {
            _level[i] = 0;
        }

        Accumulate();
        Apply();
    }

    /// <summary>登録されている脅威を方位ごとに畳み込む。0件なら何も起きない。</summary>
    private void Accumulate()
    {
        Vector3 origin = OriginOf();
        Vector3 forward = ReferenceForward();

        foreach (IThreat threat in ThreatRegistry.All)
        {
            if (threat == null)
            {
                continue;
            }

            Vector3 d = threat.Position - origin;
            d.y = 0f; // 水平だけ見る。高さは方位に関係ない

            if (d.sqrMagnitude > _range * _range || d.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            int index = NearestSegment(Vector3.SignedAngle(forward, d, Vector3.up));
            if (index < 0)
            {
                continue;
            }

            // ★「敵がいる」と「今殴られる」は緊急度が違うので、同じ方位なら強いほうを残す。
            int level = threat.IsTelegraphing ? 2 : 1;
            if (level > _level[index])
            {
                _level[index] = level;
            }
        }
    }

    /// <summary>
    /// 中心が最も近いセグメントを返す。
    /// ★これで受け持つ範囲が「隣の中心との中間まで」に自動で決まる。
    ///   前を広く・後ろを細かく、のような非等分の配置を、境界を書かずに表現できる。
    /// </summary>
    private int NearestSegment(float bearing)
    {
        int best = -1;
        float bestDiff = float.MaxValue;

        for (int i = 0; i < _segments.Length; i++)
        {
            float diff = Mathf.Abs(Mathf.DeltaAngle(bearing, _segments[i].centerDegrees));
            if (diff < bestDiff)
            {
                bestDiff = diff;
                best = i;
            }
        }

        return best;
    }

    private void Apply()
    {
        // 予兆中の点滅。文字列も配列も作らないので、毎フレーム評価してよい。
        float blink = Mathf.Abs(Mathf.Sin(Time.time * Mathf.PI * _alertBlinkHz));

        for (int i = 0; i < _segments.Length; i++)
        {
            Renderer segment = _segments[i].renderer;
            if (segment == null)
            {
                continue;
            }

            int level = _level[i];

            // 点滅中は毎フレーム書く。それ以外は段階が変わったときだけ。
            if (level == _lastLevel[i] && level != 2)
            {
                continue;
            }

            Color color = level switch
            {
                2 => Color.Lerp(_near, _alert, blink),
                1 => _near,
                _ => _off,
            };

            segment.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, color);
            _block.SetColor(ColorId, color);
            segment.SetPropertyBlock(_block);

            _lastLevel[i] = level;
        }
    }

    /// <summary>距離を測る基準。頭（無ければ船、それも無ければ自分）。</summary>
    private Vector3 OriginOf()
    {
        Transform head = PlayerRegistry.Head;
        if (head != null)
        {
            return head.position;
        }

        Transform player = PlayerRegistry.Player;
        return player != null ? player.position : transform.position;
    }

    /// <summary>
    /// 方位の基準となる「リングの正面」。
    ///
    /// ★transform.forward を直接読まない。
    ///   リングを動かす HudPanelAnchor も LateUpdate なので、実行順が保証されず
    ///   1フレーム古い向きを読むことがある。登録側（HudFollower）は Update で
    ///   PlayerHudRegistry に入れているので、そちらから取れば必ず同じフレームの値になる。
    /// </summary>
    private Vector3 ReferenceForward()
    {
        if (PlayerHudRegistry.TryGet(HudAnchorId.Ring, out Pose pose))
        {
            return pose.rotation * Vector3.forward;
        }

        return transform.forward; // Sandbox で PlayerRig が無くても動く
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(OriginOf(), _range);
    }
}
