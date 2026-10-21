using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OverheatTrackingChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Overheat UI/Verify Tracking")]
    public static void Verify()
    {
        Debug.Log(Run());
    }

    public static string Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            throw new InvalidOperationException("Run tracking checks outside Play Mode and compilation.");

        var saved = new Dictionary<WeaponAnchorRegistry.WeaponAnchorId, Transform>(WeaponAnchorRegistry.AnchorDict);
        var scene = EditorSceneManager.NewPreviewScene();
        OverHeatAnchor ui = null;
        OverHeatUIFollower source = null;
        try
        {
            WeaponAnchorRegistry.AnchorDict.Clear();
            var ship = Create("Ship", scene);
            var muzzle = Create("Muzzle", scene, ship);
            var trigger = Create("Trigger", scene, ship);
            muzzle.localPosition = new Vector3(0, 0, 0.3f);
            trigger.localPosition = new Vector3(0, 0.1f, 0);
            var sourceObject = Create("Source", scene).gameObject;
            sourceObject.SetActive(false);
            source = sourceObject.AddComponent<OverHeatUIFollower>();
            Set(source, "_muzzle", muzzle);
            Set(source, "_trigger", trigger);

            var uiObject = Create("UI", scene).gameObject;
            uiObject.SetActive(false);
            ui = uiObject.AddComponent<OverHeatAnchor>();
            var circle = Create("Circle", scene);
            var cross = Create("Cross", scene);
            Set(ui, "_circle", circle);
            Set(ui, "_cross", cross);
            Set(ui, "_circleId", WeaponAnchorRegistry.WeaponAnchorId.OverHeatIndicator);
            Set(ui, "_crossId", WeaponAnchorRegistry.WeaponAnchorId.MuzzleStop);
            var callback = typeof(OverHeatAnchor).GetMethod("SetPositionAndRotation", Private);
            Require(callback.GetCustomAttribute<BeforeRenderOrderAttribute>().order > 0,
                "UI must run after OVR's default-order before-render callback.");

            for (int cycle = 0; cycle < 3; cycle++)
            {
                Call(source, "OnEnable");
                Call(ui, "OnEnable");
                Require(WeaponAnchorRegistry.AnchorDict.Count == 2, "Registration count");
                for (int frame = 0; frame < 120; frame++)
                {
                    // 登録後に船が移動しても、UIは同じフレームの姿勢を読む。
                    ship.SetPositionAndRotation(new Vector3(frame * 0.1f, 1, cycle),
                        Quaternion.Euler(frame, frame * 3, 0));
                    Call(ui, "LateUpdate");
                    Match(circle, trigger);
                    Match(cross, muzzle);

                    // LateUpdate後に手姿勢が変わるXRの描画直前更新を再現する。
                    ship.Rotate(0, 7, 0);
                    callback.Invoke(ui, null);
                    Match(circle, trigger);
                    Match(cross, muzzle);
                }

                Call(source, "OnDisable");
                Call(ui, "OnDisable");
                Require(WeaponAnchorRegistry.AnchorDict.Count == 0, "Unregistration");
                var position = circle.position;
                Call(ui, "LateUpdate");
                Require(circle.position == position, "Missing anchor must not snap UI to world origin.");
            }

            Call(source, "OnEnable");
            UnityEngine.Object.DestroyImmediate(trigger.gameObject);
            Require(!WeaponAnchorRegistry.TryGet(WeaponAnchorRegistry.WeaponAnchorId.OverHeatIndicator, out _),
                "Destroyed anchor must not supply a pose.");
            Call(source, "OnDisable");
            Require(WeaponAnchorRegistry.AnchorDict.Count == 0, "Destroyed anchor cleanup");
            return "PASS: 3 registration cycles, 360 moving frames, LateUpdate + before-render poses, missing/destroyed anchors.";
        }
        finally
        {
            if (ui != null)
                Call(ui, "OnDisable");
            EditorSceneManager.ClosePreviewScene(scene);
            WeaponAnchorRegistry.AnchorDict.Clear();
            foreach (var pair in saved)
                WeaponAnchorRegistry.AnchorDict.Add(pair.Key, pair.Value);
        }
    }

    private static Transform Create(string name, Scene scene, Transform parent = null)
    {
        var obj = new GameObject(name);
        SceneManager.MoveGameObjectToScene(obj, scene);
        obj.transform.SetParent(parent, false);
        return obj.transform;
    }

    private static void Set(object target, string field, object value)
    {
        target.GetType().GetField(field, Private).SetValue(target, value);
    }

    private static void Call(object target, string method)
    {
        target.GetType().GetMethod(method, Private).Invoke(target, null);
    }

    private static void Match(Transform actual, Transform expected)
    {
        Require(Vector3.Distance(actual.position, expected.position) < 0.00001f, "Position mismatch");
        Require(Quaternion.Angle(actual.rotation, expected.rotation) < 0.01f, "Rotation mismatch");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
