#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DesktopPlay
{
    // 船・ステージに置かれたUIを、VRで船首を向いたときの見え方のまま画面に固定する。
    // 本番のLateUpdateが置いた位置を覚え、「船首を向いた頭」からの相対姿勢を最後にカメラへ付け替える。
    // ゲートなど空間に置かれたパネルは、船が近づけばVRと同じく画面上で大きくなる。
    [DefaultExecutionOrder(32000)]
    public sealed class DesktopScreenUi : MonoBehaviour
    {
        private static readonly Type[] PinnedTypes =
        {
            typeof(HudPanelAnchor), typeof(DockPanel), typeof(UpgradeSelectPanel),
            typeof(GameOverPanel), typeof(PassthroughPanel), typeof(ScoreboardView),
        };

        private sealed class Pin
        {
            public Transform Target;
            public bool IsTitlePanel;
            public Vector3 WorldPosition;
            public Quaternion WorldRotation;
            public bool HasPose;
            // 画面に固定したときの親からの姿勢。船の移動で親が動いても変わらない。
            public Vector3 PinnedLocalPosition;
            public Quaternion PinnedLocalRotation;
        }

        // HP・スコア板はVRでは左右に広がり、方向マーカーは銃口UIと重なるため、画面内へ並べ直す。
        // グループごとにカメラ正対で配置する。Viewport は内容の角を置く画面位置、
        // Pivot はその角（0=左・下、1=右・上）、Height は画面の高さに対する内容の高さ。
        private sealed class Corner
        {
            public string Path;
            public Vector2 Viewport;
            public Vector2 Pivot;
            public float Height;
            public Transform Target;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public Vector3 LocalScale;
            public bool Measured;
            public Rect Rect;
        }

        // 武器や船体に隠れにくいよう、手より手前に置く。
        private const float CornerDistance = 0.3f;
        private readonly Corner[] _corners =
        {
            new Corner { Path = "HudPanel/HUDFolder/HPEXPInfo", Viewport = new Vector2(0.05f, 0.93f), Pivot = new Vector2(0f, 1f), Height = 0.145f },
            new Corner { Path = "HudPanel/HUDFolder/Score", Viewport = new Vector2(0.95f, 0.93f), Pivot = new Vector2(1f, 1f), Height = 0.05f },
            new Corner { Path = "HudPanel/HUDFolder/Combo", Viewport = new Vector2(0.95f, 0.82f), Pivot = new Vector2(1f, 1f), Height = 0.19f },
            // 方位判定を持つHUDIndicator本体は動かさず、表示用の子だけを画面中央で縮小する。
            new Corner { Path = "HUDIndicator/Segment", Viewport = new Vector2(0.5f, 0.5f), Pivot = new Vector2(0.5f, 0.5f), Height = 0.12f },
        };
        private readonly List<Renderer> _renderers = new List<Renderer>();

        private readonly List<Pin> _pins = new List<Pin>();
        private OVRCameraRig _rig;
        private Camera _camera;
        private DesktopScreenUiRestore _restore;
        private Vector3 _titleReferencePosition;
        private Quaternion _titleReferenceRotation;

        private void OnEnable()
        {
            _rig = FindAnyObjectByType<OVRCameraRig>();
            _camera = _rig != null ? _rig.centerEyeAnchor.GetComponent<Camera>() : null;
            TryGetReference(out _titleReferencePosition, out _titleReferenceRotation);
            var hud = FindAnyObjectByType<HpBarUI>(FindObjectsInactive.Include);
            var hudRoot = hud != null ? hud.transform.parent : null;
            foreach (var corner in _corners)
            {
                corner.Target = hudRoot != null ? hudRoot.Find(corner.Path) : null;
                if (corner.Target == null)
                {
                    Debug.LogWarning($"[DesktopPlay] HUDの {corner.Path} が見つからないため、VRの配置のまま表示します。", this);
                    continue;
                }
                corner.LocalPosition = corner.Target.localPosition;
                corner.LocalRotation = corner.Target.localRotation;
                corner.LocalScale = corner.Target.localScale;
            }
            _pins.Clear();
            var seen = new HashSet<Transform>();
            foreach (var type in PinnedTypes)
            foreach (var component in FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var target = ((Component)component).transform;
                if (seen.Add(target))
                    _pins.Add(new Pin
                    {
                        Target = target,
                        IsTitlePanel = component is DockPanel || component is ScoreboardView,
                    });
            }
            _restore = gameObject.AddComponent<DesktopScreenUiRestore>();
            _restore.Owner = this;
        }

        private void OnDisable()
        {
            if (_restore != null)
                Destroy(_restore);
            _restore = null;
        }

        // 船首を向いた頭。頭の位置に、船（trackingSpace）の水平方位を合わせた座標系。
        private bool TryGetReference(out Vector3 position, out Quaternion rotation)
        {
            position = default;
            rotation = Quaternion.identity;
            if (_rig == null)
                return false;
            Vector3 forward = Vector3.ProjectOnPlane(_rig.trackingSpace.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.forward;
            position = _rig.centerEyeAnchor.position;
            rotation = Quaternion.LookRotation(forward, Vector3.up);
            return true;
        }

        // 本番のLateUpdateより前に本来の位置へ戻す。脅威リングは自分の向きを船首として方位を測るため。
        internal void RestoreWorldPoses()
        {
            foreach (var corner in _corners)
            {
                if (corner.Target != null)
                {
                    corner.Target.localPosition = corner.LocalPosition;
                    corner.Target.localRotation = corner.LocalRotation;
                    corner.Target.localScale = corner.LocalScale;
                }
            }
            foreach (var pin in _pins)
            {
                // 画面に固定した位置から動いていれば、本番側がUpdateで置き直した（強化パネルのOpenなど）。
                // 戻すとその位置が失われるので、そのままにして後のLateUpdateで覚え直す。
                if (pin.Target != null && pin.HasPose && !MovedLocal(pin))
                    pin.Target.SetPositionAndRotation(pin.WorldPosition, pin.WorldRotation);
            }
        }

        private void LateUpdate()
        {
            if (!TryGetReference(out Vector3 position, out Quaternion rotation))
                return;
            Transform view = _rig.centerEyeAnchor;
            Quaternion inverse = Quaternion.Inverse(rotation);
            foreach (var pin in _pins)
            {
                if (pin.Target == null)
                    continue;
                // 戻した位置から動いていれば、本番側が置き直したので覚え直す。
                if (!pin.HasPose || Moved(pin.Target, pin.WorldPosition, pin.WorldRotation))
                {
                    pin.WorldPosition = pin.Target.position;
                    pin.WorldRotation = pin.Target.rotation;
                    pin.HasPose = true;
                }
                // 初回と帰港後では船の位置が異なるため、Titleの板だけは初回の視点を基準にする。
                Vector3 referencePosition = pin.IsTitlePanel ? _titleReferencePosition : position;
                Quaternion referenceInverse = pin.IsTitlePanel ? Quaternion.Inverse(_titleReferenceRotation) : inverse;
                Vector3 localPosition = referenceInverse * (pin.WorldPosition - referencePosition);
                Quaternion localRotation = referenceInverse * pin.WorldRotation;
                pin.Target.SetPositionAndRotation(
                    view.position + view.rotation * localPosition,
                    view.rotation * localRotation);
                pin.PinnedLocalPosition = pin.Target.localPosition;
                pin.PinnedLocalRotation = pin.Target.localRotation;
            }
            LayoutCorners(view);
            // 次のUpdateのポインター判定が、画面に固定した位置のColliderを使うようにする。
            Physics.SyncTransforms();
        }

        private static bool Moved(Transform target, Vector3 position, Quaternion rotation)
        {
            return (target.position - position).sqrMagnitude > 0.000001f
                || Quaternion.Angle(target.rotation, rotation) > 0.01f;
        }

        private static bool MovedLocal(Pin pin)
        {
            return (pin.Target.localPosition - pin.PinnedLocalPosition).sqrMagnitude > 0.000001f
                || Quaternion.Angle(pin.Target.localRotation, pin.PinnedLocalRotation) > 0.01f;
        }

        private void LayoutCorners(Transform view)
        {
            if (_camera == null)
                return;
            float halfHeight = CornerDistance * Mathf.Tan(_camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfWidth = halfHeight * _camera.aspect;
            foreach (var corner in _corners)
            {
                Transform target = corner.Target;
                if (target == null || !target.gameObject.activeInHierarchy || !TryGetContentRect(target, out Rect rect))
                    continue;
                // スコアの桁やコンボの表示切替で内容の大きさが変わっても揺れないよう、
                // 縮尺と上下位置は最初に測った大きさで決め、横位置だけ今の内容の端に合わせる。
                if (!corner.Measured)
                {
                    corner.Rect = rect;
                    corner.Measured = true;
                }
                rect = Rect.MinMaxRect(rect.xMin, corner.Rect.yMin, rect.xMax, corner.Rect.yMax);
                // 内容の大きさは本来の縮尺で測ったので、ワールドでの1単位あたりの大きさを決めてから縮尺を掛け直す。
                float unit = corner.Height * 2f * halfHeight / Mathf.Max(rect.height, 0.0001f);
                target.localScale = corner.LocalScale * (unit / Mathf.Max(target.lossyScale.y, 0.0001f));
                Vector3 screenPoint = new Vector3(
                    (corner.Viewport.x * 2f - 1f) * halfWidth, (corner.Viewport.y * 2f - 1f) * halfHeight, CornerDistance);
                Vector3 contentPoint = new Vector3(
                    rect.xMin + corner.Pivot.x * rect.width, rect.yMin + corner.Pivot.y * rect.height, 0f) * unit;
                target.SetPositionAndRotation(
                    view.position + view.rotation * (screenPoint - contentPoint), view.rotation);
            }
        }

        // 表示中の描画物を、グループ自身の座標（XY）で囲む矩形。
        // CRTの点灯・消灯中は中身を包む子だけが縮むので、その子の座標で測って元の大きさのまま配置する。
        private bool TryGetContentRect(Transform group, out Rect rect)
        {
            rect = default;
            Transform space = group.Find(PhaseVisibility.CrtRootName);
            if (space == null)
                space = group;
            group.GetComponentsInChildren(false, _renderers);
            bool found = false;
            Vector2 min = Vector2.zero;
            Vector2 max = Vector2.zero;
            foreach (var renderer in _renderers)
            {
                // CRTの光（CrtGlow / CrtHalo）は中身ではないので測らない。
                if (!renderer.enabled || (space != group && renderer.transform.parent == space && renderer.name.StartsWith("Crt")))
                    continue;
                Bounds bounds = renderer.localBounds;
                // 文字のメッシュ範囲は書き換え前の古い内容を返すことがあるので、行の範囲で測る。
                if (renderer.TryGetComponent(out TMP_Text text))
                {
                    if (text.textInfo == null || text.textInfo.characterCount == 0 || text.textBounds.size.x < 0f)
                        continue;
                    bounds = text.textBounds;
                }
                for (int i = 0; i < 8; i++)
                {
                    Vector3 local = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                    Vector3 point = space.InverseTransformPoint(renderer.transform.TransformPoint(local));
                    min = found ? Vector2.Min(min, point) : (Vector2)point;
                    max = found ? Vector2.Max(max, point) : (Vector2)point;
                    found = true;
                }
            }
            rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return found;
        }
    }

    [DefaultExecutionOrder(-32000)]
    public sealed class DesktopScreenUiRestore : MonoBehaviour
    {
        internal DesktopScreenUi Owner;

        private void LateUpdate()
        {
            if (Owner != null && Owner.isActiveAndEnabled)
                Owner.RestoreWorldPoses();
        }
    }
}
#endif
