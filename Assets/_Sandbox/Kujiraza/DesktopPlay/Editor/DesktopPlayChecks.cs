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
                Result = "PASS: bootstrap/camera, UI/combat aim masks, four swing directions, re-enable subscriptions, "
                    + "Title/InStage/Intermission/upgrade/GameOver/Title/Cleared/Passthrough/Title (API-driven)";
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
            Require(rig.centerEyeAnchor.GetComponent<Camera>().isActiveAndEnabled, "centerEye camera enabled");
            Require(Mathf.Abs(rig.centerEyeAnchor.localPosition.y - 1.6f) < 0.01f, "head height 1.6m");
            var start = Object.FindObjectsByType<DockButton>(FindObjectsSortMode.None).First(b =>
                new SerializedObject(b).FindProperty("_action").enumValueIndex == (int)DockButton.DockAction.StartGame);
            CheckAimMasks(driver, start);
            Require(gm.Phase == GamePhase.InStage, "Title start callback");
            yield return 0.1f;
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
            yield return 0.1f;
            var card = Object.FindObjectsByType<UpgradeButton>(FindObjectsSortMode.None).First(b => !b.IsSkip);
            int applied = gm.AppliedUpgrades.Count;
            card.OnPointerSelect();
            Require(gm.AppliedUpgrades.Count == applied + 1, "upgrade callback applied");
            while (gm.PendingUpgradeChoices > 0)
                gm.RequestSkipUpgrade();
            gm.ReportShipStopped();
            yield return 2.2f;
            Require(gm.Phase == GamePhase.InStage, "Intermission finished");
            gm.ReportPlayerDamaged(gm.MaxHp * 10f);
            Require(gm.Phase == GamePhase.GameOver, "GameOver");
            yield return 3.5f;
            Require(gm.Phase == GamePhase.Title, "automatic GameOver return");
            gm.RequestStartGame();
            gm.ReportGoalReached(gm.StageId, true);
            Require(gm.Phase == GamePhase.Cleared, "Cleared");
            yield return 4.5f;
            Require(gm.Phase == GamePhase.Passthrough, "Passthrough");
            gm.RequestReturnToTitle();
            Require(gm.Phase == GamePhase.Title, "return from Passthrough");
        }

        private static void CheckAimMasks(DesktopRigDriver driver, DockButton start)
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
                Require(Mathf.Abs(point.z - origin.z - 2.5f) < 0.01f, "Title aims only at UI");
                start.OnPointerSelect();
                point = (Vector3)aim.Invoke(driver, new object[] { ray });
                Require(Mathf.Abs(point.z - origin.z - 4.5f) < 0.01f, "combat ignores invisible trigger, hits enemy trigger");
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
