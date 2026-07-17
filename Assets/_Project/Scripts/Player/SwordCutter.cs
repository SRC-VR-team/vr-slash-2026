using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剣（このコンポーネントを付けた GameObject）が対象に触れたとき、
/// 剣の向きに沿った平面で対象を切断する。
///
/// 平面の定義:
///   - cutPlane に指定した Transform（剣の子に置いた空オブジェクト推奨）で平面を決める。
///   - 平面上の点 = cutPlane.position、平面の法線 = cutPlane の指定軸（既定は up=緑）。
///   - cutPlane 未指定なら、この剣自身の Transform を使う。
///
/// 必要なセットアップ:
///   - 剣（または刃）に Collider を付け、Is Trigger を ON。
///   - 剣に Rigidbody（Is Kinematic 推奨）を付ける（トリガー判定に必要）。
///   - 対象には Collider と MeshFilter / MeshRenderer。メッシュは Read/Write Enabled を ON。
/// </summary>
public class SwordCutter : MonoBehaviour
{
    public enum Axis { Up, Right, Forward }
    public enum SpeedMode { CutDirection, AlongNormal, Total }

    [Header("切断平面")]
    [Tooltip("平面を定義する Transform（剣の子の空オブジェクト推奨）。未指定なら剣自身。")]
    public Transform cutPlane;

    [Tooltip("平面の法線に使う軸。刃の“平らな面”に垂直な軸を選ぶ。")]
    public Axis normalAxis = Axis.Up;

    [Header("切断設定")]
    [Tooltip("断面に割り当てるマテリアル（任意）")]
    public Material capMaterial;

    [Tooltip("このタグの付いた対象だけ切る（空なら MeshFilter を持つ全てが対象）")]
    public string cuttableTag = "Cuttable";

    [Header("物理・演出")]
    public bool addPhysics = true;
    public float separationImpulse = 1.5f;

    [Header("切断レート制限")]
    [Tooltip("前回の切断からこの秒数が経つまでは次を切らない（細かい破片の散乱を防ぐ）")]
    public float cutInterval = 0.1f;

    [Header("切断に必要な速度")]
    [Tooltip("速度を測る向き。CutDirection=刃の向きのみ / AlongNormal=法線方向 / Total=向き不問")]
    public SpeedMode speedMode = SpeedMode.CutDirection;

    [Tooltip("刃が切り進む向き（刃のついている方向）。法線とは別の軸を選ぶ")]
    public Axis cutDirectionAxis = Axis.Forward;

    [Tooltip("刃の向きを反転する（黄色い線が刃と逆を指しているとき ON）")]
    public bool invertCutDirection = false;

    [Tooltip("この速さ(m/s)未満では切らない。0 にすると速度制限なし")]
    public float minCutSpeed = 1.0f;

    // 同じ対象を二重に切らないためのガード。
    // Object.Destroy は遅延実行（フレーム終端）なので、消える前に OnTriggerStay 等が
    // 再度切ってしまうのを防ぐ。
    readonly HashSet<EntityId> alreadyCut = new HashSet<EntityId>();

    // 最後に切断に成功した時刻。クールダウン判定に使う。
    float lastCutTime = -999f;

    // 切断平面（剣）の速度を毎フレーム計測しておく。
    Vector3 lastPlanePos;
    Vector3 planeVelocity;

    void Start()
    {
        lastPlanePos = (cutPlane != null ? cutPlane : transform).position;
    }

    void LateUpdate()
    {
        // 全 Update 後（剣が動いた後）に最新位置から速度を求める。
        Transform t = cutPlane != null ? cutPlane : transform;
        if (Time.deltaTime > 0f)
            planeVelocity = (t.position - lastPlanePos) / Time.deltaTime;
        lastPlanePos = t.position;
    }

    void OnTriggerEnter(Collider other)
    {
        TryCut(other.gameObject);
    }

    void OnTriggerStay(Collider other)
    {
        // 刃が対象を通り抜ける各フレームで切断を試みる。
        // 平面が実際にメッシュを横切ったフレームで成功する。
        TryCut(other.gameObject);
    }

    /// <summary>指定オブジェクトを現在の剣の平面で切る。テスト用に手動でも呼べる。</summary>
    public void TryCut(GameObject target)
    {
        if (target == null) return;
        if (Time.time - lastCutTime < cutInterval) return;       // クールダウン中は切らない
        if (alreadyCut.Contains(target.GetEntityId())) return; // 切断済みは二度切らない
        if (!string.IsNullOrEmpty(cuttableTag) && !target.CompareTag(cuttableTag)) return;
        if (target.GetComponent<MeshFilter>() == null) return;

        Plane plane = BuildPlane();

        // 速度ゲート：指定向きの速さが閾値未満なら切らない（ゆっくり触れただけでは切れない）。
        if (minCutSpeed > 0f && MeasureCutSpeed() < minCutSpeed) return;

        GameObject[] pieces = MeshCut.Cut(target, plane, capMaterial);
        if (pieces == null) return; // この瞬間は平面が当たっていないだけ。次フレームで再挑戦。

        alreadyCut.Add(target.GetEntityId()); // 以後この対象は切らない
        lastCutTime = Time.time;                // クールダウン開始

        if (addPhysics)
            ApplyPhysics(pieces, plane);
        
        AddCuttableTags(pieces);

    }

    /// <summary>cutPlane（または自身）の Transform から切断平面を作る。</summary>
    Plane BuildPlane()
    {
        Transform t = cutPlane != null ? cutPlane : transform;
        return new Plane(AxisVector(t, normalAxis), t.position);
    }

    /// <summary>speedMode に応じた剣の速さ(m/s)を返す。</summary>
    float MeasureCutSpeed()
    {
        Transform t = cutPlane != null ? cutPlane : transform;
        switch (speedMode)
        {
            case SpeedMode.AlongNormal: // 法線方向（面を押し通す向き）の速さ
                return Mathf.Abs(Vector3.Dot(planeVelocity, AxisVector(t, normalAxis)));
            case SpeedMode.Total:       // 向き不問の速さ
                return planeVelocity.magnitude;
            default:                    // CutDirection: 刃の向き（正方向）の速さのみ。
                                        // 逆向き（峰側）の動きは負になり、閾値を超えず切れない。
                return Vector3.Dot(planeVelocity, CutDirectionWorld(t));
        }
    }

    /// <summary>刃が切り進む向き（ワールド方向）。invertCutDirection で反転。</summary>
    Vector3 CutDirectionWorld(Transform t)
        => AxisVector(t, cutDirectionAxis) * (invertCutDirection ? -1f : 1f);

    /// <summary>Transform の指定軸（ワールド方向・単位ベクトル）を返す。</summary>
    static Vector3 AxisVector(Transform t, Axis ax)
    {
        switch (ax)
        {
            case Axis.Right: return t.right;
            case Axis.Forward: return t.forward;
            default: return t.up;
        }
    }

    void ApplyPhysics(GameObject[] pieces, Plane plane)
    {
        foreach (var piece in pieces)
        {
            var col = piece.AddComponent<MeshCollider>();
            col.convex = true;
            var rb = piece.AddComponent<Rigidbody>();

            // 破片の重心が平面のどちら側かで突き放す向きを決める（破片が何個でも対応）。
            Vector3 center = piece.GetComponent<MeshRenderer>().bounds.center;
            float dist = plane.GetDistanceToPoint(center); // 正=法線側, 負=反対側
            Vector3 dir = dist >= 0f ? plane.normal : -plane.normal;
            rb.AddForce(dir * separationImpulse, ForceMode.Impulse);
        }
    }

    void AddCuttableTags(GameObject[] pieces)
    {
        foreach (var piece in pieces)
            piece.tag = "Cuttable";
    
    }

    // Scene ビューで切断平面の向きを可視化する。
    void OnDrawGizmosSelected()
    {
        Transform t = cutPlane != null ? cutPlane : transform;
        Vector3 normal = AxisVector(t, normalAxis);
        Gizmos.color = Color.cyan;
        // 法線
        Gizmos.DrawLine(t.position, t.position + normal * 0.3f);
        // 平面（法線に垂直な四角形）
        Vector3 a = Vector3.Cross(normal, Vector3.up);
        if (a.sqrMagnitude < 1e-4f) a = Vector3.Cross(normal, Vector3.right);
        a.Normalize();
        Vector3 b = Vector3.Cross(normal, a);
        float s = 0.25f;
        Vector3 p = t.position;
        Gizmos.DrawLine(p + (a + b) * s, p + (a - b) * s);
        Gizmos.DrawLine(p + (a - b) * s, p + (-a - b) * s);
        Gizmos.DrawLine(p + (-a - b) * s, p + (-a + b) * s);
        Gizmos.DrawLine(p + (-a + b) * s, p + (a + b) * s);

        // 刃が切り進む向き（黄色）。この向きに振ったときだけ切れる。
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(p, p + CutDirectionWorld(t) * 0.4f);
    }
}
