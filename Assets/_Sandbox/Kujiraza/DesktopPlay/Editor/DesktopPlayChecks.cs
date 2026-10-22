#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DesktopPlay
{
    public static class DesktopPlayChecks
    {
        private static IEnumerator _steps;
        private static double _resumeAt;
        public static string Result { get; private set; } = "Not run";

        [MenuItem("Tools/Desktop Play/Run Live Checks (Play Mode)")]
        public static void Run()
        {
            if (!EditorApplication.isPlaying || _steps != null)
                throw new InvalidOperationException("Enter DesktopPlay Play Mode; do not run checks concurrently.");
            Result = "Running (API-driven; not a mouse/keyboard end-to-end test)";
            _steps = Check();
            _resumeAt = 0;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < _resumeAt)
                return;
            try
            {
                if (_steps.MoveNext())
                {
                    _resumeAt = EditorApplication.timeSinceStartup + (float)_steps.Current;
                    return;
                }
                Result = "PASS: unchanged world-space paths/start position, "
                    + "CRT UI open/close/reversal/re-enable, per-element HUD CRT, 0.5s after blackout before start, "
                    + "bootstrap/camera, UI/combat aim masks, four swing directions, re-enable subscriptions, "
                    + "Title/InStage/Intermission/upgrade/GameOver/Title/Cleared/Passthrough/Return pointer/Title, "
                    + "Title layout stable after GameOver and two Return cycles (API-driven)";
            }
            catch (Exception error)
            {
                Result = "FAIL: " + error.Message;
                Debug.LogException(error);
            }
            EditorApplication.update -= Tick;
            (_steps as IDisposable)?.Dispose();
            _steps = null;
            Debug.Log("[DesktopPlayChecks] " + Result);
        }

        private static IEnumerator Check()
        {
            var driver = Object.FindAnyObjectByType<DesktopRigDriver>();
            var rig = Object.FindAnyObjectByType<OVRCameraRig>();
            var gm = GameManager.Instance;
            Require(driver != null && driver.enabled && gm != null && gm.Phase == GamePhase.Title, "DesktopPlay Title");
            Require(Object.FindObjectsByType<DesktopRigDriver>(FindObjectsSortMode.None).Length == 1, "single driver");
            CheckBakedPaths();
            Pose pathStart = ShipPathRegistry.GetSegment(1).Points[0];
            Require(Vector3.Distance(PlayerRegistry.Player.position, pathStart.position) < 0.15f,
                $"Title ship {PlayerRegistry.Player.position:F3} aligns with path start {pathStart.position:F3}");
            Require(rig.centerEyeAnchor.GetComponent<Camera>().isActiveAndEnabled, "centerEye camera enabled");
            var manager = Object.FindAnyObjectByType<OVRManager>();
            float headHeight = manager != null && manager.trackingOriginType != OVRManager.TrackingOrigin.EyeLevel
                ? 1.6f : 0f;
            Require(Mathf.Abs(rig.centerEyeAnchor.localPosition.y - headHeight) < 0.01f, "head height matches tracking origin");
            var titlePanels = new[]
            {
                Object.FindAnyObjectByType<DockPanel>().transform,
                Object.FindAnyObjectByType<ScoreboardView>().transform,
            };
            var titlePoses = titlePanels.Select(t => new Pose(rig.centerEyeAnchor.InverseTransformPoint(t.position),
                Quaternion.Inverse(rig.centerEyeAnchor.rotation) * t.rotation)).ToArray();
            var titleScales = titlePanels.Select(t => t.lossyScale).ToArray();
            yield return CrtUiTransition.Duration + 0.1f;
            var hudVisibility = Object.FindObjectsByType<PhaseVisibility>(FindObjectsSortMode.None)
                .First(panel => panel.name == "HudPanel");
            var hudVisual = (GameObject)new SerializedObject(hudVisibility).FindProperty("_target").objectReferenceValue;
            var hudTransitions = (CrtUiTransition[])typeof(PhaseVisibility).GetField("_transitions",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hudVisibility);
            Require(hudTransitions != null && hudTransitions.Length == hudVisual.transform.childCount,
                "HUD CRT per element");
            Transform hpInfo = hudVisual.transform.Find("HPEXPInfo");
            Transform hpRoot = hpInfo.Find(PhaseVisibility.CrtRootName);
            foreach (var transition in hudTransitions)
                transition.SetVisible(true);
            yield return CrtUiTransition.Duration + 0.1f;
            float hudHeight = hpRoot.lossyScale.y;
            Vector3 hpPosition = hpInfo.position;
            var hpBounds = hpRoot.GetComponentsInChildren<Renderer>().Where(r => !r.name.StartsWith("Crt"))
                .Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            foreach (var transition in hudTransitions)
                transition.SetVisible(false);
            yield return 0.15f;
            Require(hpRoot.gameObject.activeSelf && hpRoot.lossyScale.y < hudHeight * 0.95f,
                "desktop HUD element collapses on its own");
            Require((hpInfo.position - hpPosition).sqrMagnitude < 0.000001f, "desktop HUD layout stable during CRT");
            var hpGlow = hpRoot.Find("CrtGlow").GetComponent<Renderer>();
            // 光は縁をまたいでぼかすので、その分だけはみ出しを許す。
            Require(hpGlow.bounds.size.x <= hpBounds.size.x * 1.2f && hpGlow.bounds.size.y <= hpBounds.size.y * 1.2f,
                "HUD glow stays within its element");
            yield return CrtUiTransition.Duration + 0.1f;
            Require(hudVisual.transform.Cast<Transform>().All(e => !e.Find(PhaseVisibility.CrtRootName).gameObject.activeSelf),
                "HUD closed");
            var dock = Object.FindAnyObjectByType<DockPanel>();
            var dockVisual = (GameObject)new SerializedObject(dock).FindProperty("_visualRoot").objectReferenceValue;
            Vector3 dockScale = dockVisual.transform.localScale;
            Vector3 dockPosition = dockVisual.transform.localPosition;
            int uiObjects = dock.transform.parent.GetComponentsInChildren<Transform>(true).Length;
            foreach (var panel in new MonoBehaviour[]
            {
                dock, Object.FindAnyObjectByType<UpgradeSelectPanel>(),
                Object.FindAnyObjectByType<GameOverPanel>(), Object.FindAnyObjectByType<PassthroughPanel>(),
            })
            {
                var visual = (GameObject)new SerializedObject(panel).FindProperty("_visualRoot").objectReferenceValue;
                Vector3 scale = visual.transform.localScale;
                panel.GetType().GetMethod("Open").Invoke(panel, null);
                yield return CrtUiTransition.Duration + 0.1f;
                Require(visual.activeSelf && visual.transform.localScale == scale, panel.name + " opened");
                panel.GetType().GetMethod("Close").Invoke(panel, null);
                Require(visual.activeSelf, panel.name + " stays visible during shutdown");
                Require(visual.GetComponentsInChildren<Collider>(true).All(c => !c.enabled),
                    panel.name + " input blocked during shutdown");
                yield return 0.1f;
                panel.GetType().GetMethod("Open").Invoke(panel, null);
                yield return CrtUiTransition.Duration + 0.1f;
                Require(visual.activeSelf && visual.transform.localScale == scale, panel.name + " reversed");
                panel.GetType().GetMethod("Close").Invoke(panel, null);
                yield return CrtUiTransition.Duration + 0.1f;
                Require(!visual.activeSelf && visual.transform.localScale == scale, panel.name + " closed/reset");
                panel.enabled = false;
                panel.enabled = true;
            }
            yield return CrtUiTransition.Duration + 0.1f;
            dock.StartGame();
            yield return CrtUiTransition.Duration + 0.1f;
            dock.enabled = false;
            dock.enabled = true;
            yield return 0.6f;
            Require(gm.Phase == GamePhase.Title && dockVisual.activeSelf, "disabled start is cancelled");
            Require(dockVisual.transform.localScale == dockScale
                && dockVisual.transform.localPosition == dockPosition, "Dock visual pose restored");
            Require(dock.transform.parent.GetComponentsInChildren<Transform>(true).Length == uiObjects,
                "UI children stable after replay/re-enable");
            var start = Object.FindObjectsByType<DockButton>(FindObjectsSortMode.None).First(b =>
                new SerializedObject(b).FindProperty("_action").enumValueIndex == (int)DockButton.DockAction.StartGame);
            CheckAimMasks(driver, false);
            Vector3 dockedPosition = PlayerRegistry.Player.position;
            start.OnPointerSelect();
            start.OnPointerSelect();
            double timeout = EditorApplication.timeSinceStartup + 3f;
            while (dockVisual.activeSelf)
            {
                Require(gm.Phase == GamePhase.Title, "no start during CRT shutdown");
                Require(PlayerRegistry.Player.position == dockedPosition, "ship waits for blackout");
                Require(EditorApplication.timeSinceStartup < timeout, "CRT shutdown completed");
                yield return 0f;
            }
            double darkAt = EditorApplication.timeSinceStartup;
            while (gm.Phase == GamePhase.Title)
            {
                Require(PlayerRegistry.Player.position == dockedPosition, "ship waits during post-blackout delay");
                Require(EditorApplication.timeSinceStartup < timeout, "start completed after blackout");
                yield return 0f;
            }
            Require(EditorApplication.timeSinceStartup - darkAt >= 0.5f - Time.unscaledDeltaTime * 2f,
                "at least 0.5 seconds after blackout before start");
            Require(gm.Phase == GamePhase.InStage, "Title start callback");
            CheckAimMasks(driver, true);
            yield return 0.1f;
            Require(Mathf.Abs(PlayerRegistry.Player.position.y - dockedPosition.y) < 0.01f,
                "ship does not jump vertically on start");
            yield return CrtUiTransition.Duration;
            Require(hpRoot.gameObject.activeSelf && Mathf.Abs(hpRoot.lossyScale.y - hudHeight) < hudHeight * 0.01f, "HUD turned on per element in stage");
            foreach (var direction in new[] { Vector3.down, Vector3.up, Vector3.left, Vector3.right })
            {
                int before = driver.SwingCount;
                typeof(DesktopRigDriver).GetField("_swingDirection", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(driver, direction);
                typeof(DesktopRigDriver).GetField("_swingStartedAt", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(driver, Time.time);
                yield return 0.4f;
                Require(driver.SwingCount == before + 1, "one production SwordSwingDetector event: " + direction);
            }
            var anchorsEvent = typeof(OVRCameraRig).GetField("UpdatedAnchors", BindingFlags.Instance | BindingFlags.NonPublic);
            int subscriptions = ((Delegate)anchorsEvent.GetValue(rig))?.GetInvocationList().Length ?? 0;
            int objects = rig.GetComponentsInChildren<Transform>(true).Length;
            for (int i = 0; i < 3; i++)
            {
                driver.enabled = false;
                driver.enabled = true;
            }
            Require((((Delegate)anchorsEvent.GetValue(rig))?.GetInvocationList().Length ?? 0) == subscriptions,
                "anchor subscriptions stable");
            Require(rig.GetComponentsInChildren<Transform>(true).Length == objects, "rig children stable");
            Object.FindAnyObjectByType<LevelSystem>().AddExp(gm.NextExpThreshold, false);
            gm.ReportGoalReached(gm.StageId, false);
            Require(gm.Phase == GamePhase.Intermission && gm.PendingUpgradeChoices > 0, "Intermission with choice");
            Require(!Object.FindObjectsByType<UpgradeButton>(FindObjectsSortMode.None).Any(), "upgrade panel waits for ship stop");
            gm.ReportShipStopped();
            yield return CrtUiTransition.Duration + 0.1f;
            var card = Object.FindObjectsByType<UpgradeButton>(FindObjectsSortMode.None).First(b => !b.IsSkip);
            int applied = gm.AppliedUpgrades.Count;
            card.OnPointerSelect();
            Require(gm.AppliedUpgrades.Count == applied + 1, "upgrade callback applied");
            while (gm.PendingUpgradeChoices > 0)
                gm.RequestSkipUpgrade();
            yield return 2.2f;
            Require(gm.Phase == GamePhase.InStage, "Intermission finished");
            gm.ReportPlayerDamaged(gm.MaxHp * 10f);
            Require(gm.Phase == GamePhase.GameOver, "GameOver");
            yield return 3.5f;
            Require(gm.Phase == GamePhase.Title, "automatic GameOver return");
            CheckBakedPaths();
            CheckTitleLayout(rig.centerEyeAnchor, titlePanels, titlePoses, titleScales);
            for (int i = 0; i < 2; i++)
            {
                gm.RequestStartGame();
                gm.ReportGoalReached(gm.StageId, true);
                Require(gm.Phase == GamePhase.Cleared, "Cleared");
                gm.ReportShipStopped();
                yield return 4.5f;
                Require(gm.Phase == GamePhase.Passthrough, "Passthrough");
                CheckReturnPointer(driver, rig);
                Require(gm.Phase == GamePhase.Title, "return from Passthrough");
                yield return CrtUiTransition.Duration + 0.1f;
                CheckBakedPaths();
                CheckTitleLayout(rig.centerEyeAnchor, titlePanels, titlePoses, titleScales);
            }
        }

        private static void CheckBakedPaths()
        {
            foreach (var path in Object.FindObjectsByType<ShipPath>(FindObjectsSortMode.None))
            {
                var settings = new SerializedObject(path);
                int stageId = settings.FindProperty("_stageId").intValue;
                var controls = settings.FindProperty("_controlPoints");
                var first = (Waypoint)controls.GetArrayElementAtIndex(0).objectReferenceValue;
                var last = (Waypoint)controls.GetArrayElementAtIndex(controls.arraySize - 1).objectReferenceValue;
                var segment = ShipPathRegistry.GetSegment(stageId);
                Require(segment != null, "registered path for stage " + stageId);
                Require(Vector3.Distance(segment.Points[0].position, first.transform.position) < 0.001f
                    && Vector3.Distance(segment.Points[segment.Points.Length - 1].position, last.transform.position) < 0.001f,
                    "stage " + stageId + " path baked without CRT scaling/translation");
            }
        }

        private static void CheckTitleLayout(Transform view, Transform[] panels, Pose[] poses, Vector3[] scales)
        {
            for (int i = 0; i < panels.Length; i++)
            {
                Require(Vector3.Distance(view.InverseTransformPoint(panels[i].position), poses[i].position) < 0.001f,
                    panels[i].name + " Title distance/position unchanged");
                Require(Quaternion.Angle(Quaternion.Inverse(view.rotation) * panels[i].rotation, poses[i].rotation) < 0.01f,
                    panels[i].name + " Title orientation unchanged");
                Require(Vector3.Distance(panels[i].lossyScale, scales[i]) < 0.001f,
                    panels[i].name + " Title scale unchanged");
            }
        }

        private static void CheckReturnPointer(DesktopRigDriver driver, OVRCameraRig rig)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var panel = Object.FindAnyObjectByType<PassthroughPanel>();
            var board = panel.GetComponentInChildren<BoxCollider>();
            var screen = Object.FindAnyObjectByType<DesktopScreenUi>();
            var pointer = rig.GetComponentInParent<PlayerInput>().GetComponentInChildren<VrPointer>();
            var input = rig.GetComponentInParent<PlayerInput>();
            var select = typeof(PlayerInput).GetField("<SelectPressed>k__BackingField", flags);
            var yaw = typeof(DesktopRigDriver).GetField("_yaw", flags);
            var pitch = typeof(DesktopRigDriver).GetField("_pitch", flags);
            var apply = typeof(DesktopRigDriver).GetMethod("ApplyPose", flags);
            var aim = typeof(DesktopRigDriver).GetMethod("AimPoint", flags);
            var pose = typeof(DesktopRigDriver).GetMethod("AimGunAt", flags);
            var update = typeof(VrPointer).GetMethod("Update", flags);
            var restore = typeof(DesktopScreenUi).GetMethod("RestoreWorldPoses", flags);
            var layout = typeof(DesktopScreenUi).GetMethod("LateUpdate", flags);
            float oldYaw = (float)yaw.GetValue(driver);
            float oldPitch = (float)pitch.GetValue(driver);
            bool oldSelect = input.SelectPressed;
            Vector3 originalOffset = rig.leftHandAnchor.InverseTransformPoint(
                ((Transform)typeof(VrPointer).GetField("_rayOrigin", flags).GetValue(pointer)).position);
            Require(board != null && board.enabled && board.gameObject.activeInHierarchy, "Return collider active");
            try
            {
                select.SetValue(input, false);
                foreach (float angle in new[] { -60f, 0f, 60f })
                {
                    restore.Invoke(screen, null);
                    yaw.SetValue(driver, angle);
                    pitch.SetValue(driver, 15f);
                    apply.Invoke(driver, new object[] { rig });
                    layout.Invoke(screen, null);
                    foreach (float x in new[] { -0.35f, 0f, 0.35f })
                    foreach (float y in new[] { -0.35f, 0f, 0.35f })
                    {
                        Vector3 target = board.transform.TransformPoint(board.center
                            + Vector3.Scale(board.size, new Vector3(x, y, 0f)));
                        var ray = new Ray(rig.centerEyeAnchor.position, target - rig.centerEyeAnchor.position);
                        Vector3 point = (Vector3)aim.Invoke(driver, new object[] { ray });
                        Vector3 hand = rig.centerEyeAnchor.TransformPoint(new Vector3(-0.3f, -0.3f, 0.45f));
                        pose.Invoke(driver, new object[] { point, hand, rig.centerEyeAnchor.up });
                        Physics.SyncTransforms();
                        update.Invoke(pointer, null);
                        Require(ReferenceEquals(typeof(VrPointer).GetField("_pointed", flags).GetValue(pointer), panel),
                            $"Return pointer hits at yaw={angle}, x={x}, y={y}");
                    }
                }
                select.SetValue(input, true);
                update.Invoke(pointer, null);
                Require(GameManager.Instance.Phase == GamePhase.Title, "Return selected through production VrPointer");
                var origin = (Transform)typeof(VrPointer).GetField("_rayOrigin", flags).GetValue(pointer);
                Require(Vector3.Distance(rig.leftHandAnchor.InverseTransformPoint(origin.position), originalOffset) < 0.0001f,
                    "gun local offset unchanged");
            }
            finally
            {
                select.SetValue(input, oldSelect);
                yaw.SetValue(driver, oldYaw);
                pitch.SetValue(driver, oldPitch);
                restore.Invoke(screen, null);
                apply.Invoke(driver, new object[] { rig });
                layout.Invoke(screen, null);
            }
        }

        private static void CheckAimMasks(DesktopRigDriver driver, bool inStage)
        {
            var objects = new GameObject("DesktopPlay aim checks");
            try
            {
                Vector3 origin = new Vector3(1000f, 5000f, 1000f);
                var trigger = new GameObject("Invisible stage trigger", typeof(BoxCollider));
                trigger.transform.SetParent(objects.transform);
                trigger.transform.position = origin + Vector3.forward;
                trigger.GetComponent<BoxCollider>().isTrigger = true;
                var ui = new GameObject("UI", typeof(BoxCollider));
                ui.transform.SetParent(objects.transform);
                ui.transform.position = origin + Vector3.forward * 3f;
                int mask = (int)typeof(DesktopRigDriver).GetField("_uiMask", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(driver);
                int layer = 0;
                while (layer < 31 && (mask & (1 << layer)) == 0)
                    layer++;
                Require((mask & (1 << layer)) != 0, "nonempty UI mask");
                ui.layer = layer;
                var enemy = new GameObject("Enemy trigger", typeof(BoxCollider));
                enemy.transform.SetParent(objects.transform);
                enemy.transform.position = origin + Vector3.forward * 5f;
                enemy.layer = LayerMask.NameToLayer("Damageable");
                enemy.GetComponent<BoxCollider>().isTrigger = true;
                Physics.SyncTransforms();
                var aim = typeof(DesktopRigDriver).GetMethod("AimPoint", BindingFlags.Instance | BindingFlags.NonPublic);
                var ray = new Ray(origin, Vector3.forward);
                Vector3 point = (Vector3)aim.Invoke(driver, new object[] { ray });
                Require(Mathf.Abs(point.z - origin.z - (inStage ? 4.5f : 2.5f)) < 0.01f,
                    inStage ? "combat ignores invisible trigger, hits enemy trigger" : "Title aims only at UI");
            }
            finally
            {
                Object.DestroyImmediate(objects);
            }
        }

        private static void Require(bool condition, string description)
        {
            if (!condition)
                throw new InvalidOperationException(description);
        }
    }
}
#endif
