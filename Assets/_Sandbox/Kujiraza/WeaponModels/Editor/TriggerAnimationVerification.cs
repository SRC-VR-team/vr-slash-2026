using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

public static class TriggerAnimationVerification
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Weapon Models/Verify Trigger in Play Mode")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Enter Play Mode first.");
        var gun = UnityEngine.Object.FindAnyObjectByType<GunWeapon>();
        if (gun == null || !gun.enabled)
            throw new InvalidOperationException("An enabled PlayerRig gun is required.");
        var input = (PlayerInput)Get(gun, "_input");
        bool inputEnabled = input.enabled;
        var saved = new[] { "_isActive", "_isOverHeat", "_percentageOfOverHeat", "_nextFireTime", "_wasFireHeld" }
            .ToDictionary(name => name, name => Get(gun, name));
        bool held = input.FireHeld;
        bool pressed = input.FirePressed;
        var evidence = new List<string>();
        try
        {
            input.enabled = false;
            Set(gun, "_isActive", true);
            Set(gun, "_isOverHeat", false);
            Set(gun, "_percentageOfOverHeat", 0f);
            var root = (GameObject)Get(gun, "_triggerAnimationRoot");
            var clip = (AnimationClip)Get(gun, "_triggerAnimationClip");
            Require(root == gun.transform.Find("Model").gameObject && clip != null, "production clip and model root wired", evidence);
            var trigger = root.transform.Find("Gun_Bones/ROOT/Trigger");
            clip.SampleAnimation(root, 0f);
            var rest = trigger.localRotation;
            int objects = gun.GetComponentsInChildren<Transform>(true).Length;
            var muzzle = (Transform)Get(gun, "_muzzle");
            var muzzlePosition = muzzle.position;
            var muzzleRotation = muzzle.rotation;

            Fire(gun, input);
            Require((float)Get(gun, "_triggerAnimationTime") == 0f, "real input/fire pipeline starts trigger", evidence);
            Invoke(gun, "AdvanceTriggerAnimation", clip.length * 0.5f);
            Require(Quaternion.Angle(rest, trigger.localRotation) > 10f, "trigger bone moves at clip midpoint", evidence);
            Require(Vector3.Distance(muzzlePosition, muzzle.position) < 0.00001f &&
                Quaternion.Angle(muzzleRotation, muzzle.rotation) < 0.001f, "animation leaves muzzle and shot direction unchanged", evidence);
            Fire(gun, input);
            Require(Quaternion.Angle(rest, trigger.localRotation) < 0.001f &&
                (float)Get(gun, "_triggerAnimationTime") == 0f, "rapid retrigger restarts from frame zero", evidence);
            Invoke(gun, "AdvanceTriggerAnimation", clip.length + 0.01f);
            Require(Quaternion.Angle(rest, trigger.localRotation) < 0.001f &&
                (float)Get(gun, "_triggerAnimationTime") < 0f, "completion restores rest pose and stops", evidence);

            Fire(gun, input);
            Invoke(gun, "AdvanceTriggerAnimation", clip.length * 0.5f);
            gun.enabled = false;
            Require(Quaternion.Angle(rest, trigger.localRotation) < 0.001f, "disable restores rest pose", evidence);
            gun.enabled = true;
            Set(gun, "_isActive", true);
            Fire(gun, input);
            Require((float)Get(gun, "_triggerAnimationTime") == 0f, "re-enable can fire again", evidence);
            Invoke(gun, "AdvanceTriggerAnimation", clip.length * 0.5f);
            Invoke(gun, "HandlePhaseChanged", GamePhase.InStage, GamePhase.Title);
            Require(Quaternion.Angle(rest, trigger.localRotation) < 0.001f, "leaving stage resets animation", evidence);
            Fire(gun, input);
            Require((float)Get(gun, "_triggerAnimationTime") < 0f, "non-stage input cannot animate", evidence);
            Set(gun, "_isActive", true);
            Set(gun, "_isOverHeat", true);
            Set(gun, "_percentageOfOverHeat", 1f);
            Fire(gun, input);
            Require((float)Get(gun, "_triggerAnimationTime") < 0f, "overheated input cannot animate", evidence);
            Set(gun, "_isOverHeat", false);
            Set(gun, "_percentageOfOverHeat", 0f);

            var shotgun = AssetDatabase.FindAssets("t:UpgradeData", new[] { "Assets/_Project/Data/Upgrades" })
                .Select(id => AssetDatabase.LoadAssetAtPath<UpgradeData>(AssetDatabase.GUIDToAssetPath(id)))
                .Single(data => data.name == "Shotgun");
            GameManager.Instance.RequestUpgrade(shotgun);
            Fire(gun, input);
            int equippedObjects = gun.GetComponentsInChildren<Transform>(true).Length;
            for (int i = 0; i < 20; i++)
            {
                Fire(gun, input);
                Require((float)Get(gun, "_triggerAnimationTime") == 0f, "shotgun shot restarts trigger " + i, evidence);
                Invoke(gun, "AdvanceTriggerAnimation", clip.length * 0.5f);
            }
            Require(gun.GetComponentsInChildren<Transform>(true).Length == equippedObjects &&
                equippedObjects >= objects, "repeated shots do not accumulate animation objects", evidence);
            Invoke(gun, "StopTriggerAnimation");
            Directory.CreateDirectory("Temp/Agent244");
            File.WriteAllLines("Temp/Agent244/trigger-result.txt", new[] { "PASS (trigger)" }.Concat(evidence));
            Debug.Log("[WeaponModels244] PASS (trigger)");
        }
        finally
        {
            Invoke(gun, "StopTriggerAnimation");
            gun.enabled = true;
            foreach (var pair in saved) Set(gun, pair.Key, pair.Value);
            typeof(PlayerInput).GetProperty("FireHeld").SetValue(input, held);
            typeof(PlayerInput).GetProperty("FirePressed").SetValue(input, pressed);
            input.enabled = inputEnabled;
        }
    }

    static void Fire(GunWeapon gun, PlayerInput input)
    {
        typeof(PlayerInput).GetProperty("FireHeld").SetValue(input, true);
        typeof(PlayerInput).GetProperty("FirePressed").SetValue(input, true);
        Invoke(gun, "Update");
        typeof(PlayerInput).GetProperty("FireHeld").SetValue(input, false);
        typeof(PlayerInput).GetProperty("FirePressed").SetValue(input, false);
    }

    static object Get(GunWeapon gun, string name) => typeof(GunWeapon).GetField(name, Private).GetValue(gun);
    static void Set(GunWeapon gun, string name, object value) => typeof(GunWeapon).GetField(name, Private).SetValue(gun, value);
    static void Invoke(GunWeapon gun, string name, params object[] args) => typeof(GunWeapon).GetMethod(name, Private).Invoke(gun, args);
    static void Require(bool condition, string message, List<string> evidence)
    {
        if (!condition) throw new InvalidOperationException(message);
        evidence.Add("PASS: " + message);
    }
}
