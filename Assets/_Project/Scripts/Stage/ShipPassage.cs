using UnityEngine;

/// <summary>
/// 船が箱（BoxCollider）を「通った」かを、前フレームの位置から今の位置までの線で調べる。
/// StageGoal・StageTrigger が OnTriggerEnter の保険として毎フレーム呼ぶ。
///
/// ★船は物理で動かず、ShipMover が毎フレーム位置を直接書き換える。
///   1フレームで箱の厚み（1m）＋船の厚み（0.2m）より進むと、一度も重ならずに飛び越えてしまい、
///   OnTriggerEnter が来ない（速い経路や、1フレームが長く止まったとき）。
///   線で調べれば、1フレームでどれだけ進んでも取りこぼさない。
/// </summary>
public sealed class ShipPassage
{
    /// <summary>
    /// 箱を各方向にこれだけ広げて調べる（m）。船の中心が箱の端をかすめたときも拾うため。
    /// 船の当たり判定（幅 0.6m）の半分くらい。
    /// </summary>
    private const float Margin = 0.3f;

    /// <summary>
    /// 1フレームでこれより大きく動いたら、移動ではなく瞬間移動（Dock へ戻す等）とみなして調べない。
    /// ★見逃すと、瞬間移動の直線上にある別の箱を「通った」ことにしてしまう。
    /// </summary>
    private const float MaxStep = 30f;

    private Vector3 _previous;
    private bool _hasPrevious;

    /// <summary>前回呼ばれてから今までに、船がこの箱を横切ったか。毎フレーム1回呼ぶ。</summary>
    public bool Crossed(BoxCollider box)
    {
        Transform ship = PlayerRegistry.Player;
        if (box == null || ship == null)
        {
            _hasPrevious = false;
            return false; // Sandbox でプレイヤーが居なくても落ちない
        }

        Vector3 current = ship.position;
        bool crossed =
            _hasPrevious
            && (current - _previous).sqrMagnitude <= MaxStep * MaxStep
            && SegmentHitsBox(box, _previous, current);

        _previous = current;
        _hasPrevious = true;
        return crossed;
    }

    /// <summary>
    /// 線分 from → to が箱と交わるか（スラブ法）。
    /// 箱が回転・拡大されていても合うよう、箱のローカル座標に直してから調べる。
    /// </summary>
    private static bool SegmentHitsBox(BoxCollider box, Vector3 from, Vector3 to)
    {
        Transform t = box.transform;
        Vector3 a = t.InverseTransformPoint(from) - box.center;
        Vector3 b = t.InverseTransformPoint(to) - box.center;
        Vector3 scale = t.lossyScale;
        Vector3 half =
            box.size * 0.5f
            + new Vector3(
                Margin / Mathf.Max(Mathf.Abs(scale.x), 0.0001f),
                Margin / Mathf.Max(Mathf.Abs(scale.y), 0.0001f),
                Margin / Mathf.Max(Mathf.Abs(scale.z), 0.0001f)
            );

        Vector3 d = b - a;
        float enter = 0f;
        float exit = 1f;
        for (int i = 0; i < 3; i++)
        {
            if (Mathf.Abs(d[i]) < 0.000001f)
            {
                // この軸には動いていない。最初から箱の幅の外なら、交わらない。
                if (a[i] < -half[i] || a[i] > half[i])
                {
                    return false;
                }

                continue;
            }

            float t1 = (-half[i] - a[i]) / d[i];
            float t2 = (half[i] - a[i]) / d[i];
            if (t1 > t2)
            {
                (t1, t2) = (t2, t1);
            }

            enter = Mathf.Max(enter, t1);
            exit = Mathf.Min(exit, t2);
            if (enter > exit)
            {
                return false;
            }
        }

        return true;
    }
}
