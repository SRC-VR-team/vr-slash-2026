using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public static class WeaponFirePointVerification
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly List<string> Evidence = new List<string>();
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Models/Verify Fire Points in Play Mode")]
    public static void Verify()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Enter a fresh Play Mode in a weapon Sandbox.");
        var gun = Object.FindAnyObjectByType<GunWeapon>();
        var host = gun.GetComponent<WeaponModuleHost>();
        if (host.Modules.Count != 0 || GameManager.Instance.Phase != GamePhase.InStage)
            throw new InvalidOperationException("Start InStage without upgrades.");
        var input = (PlayerInput)Get(gun, "_input");
        bool inputEnabled = input.enabled;
        bool held = input.FireHeld, pressed = input.FirePressed;
        Vector3 position = gun.transform.position;
        Quaternion rotation = gun.transform.rotation;
        object mask = Get(gun, "_damageableMask");
        Random.State random = Random.state;
        GameObject targetObject = null;
        Evidence.Clear();
        Result = "Running";
        try
        {
            input.enabled = false;
            typeof(PlayerInput).GetProperty("FireHeld").SetValue(input, false);
            typeof(PlayerInput).GetProperty("FirePressed").SetValue(input, false);
            Set(gun, "_damageableMask", (LayerMask)(1 << 30));
            gun.transform.SetPositionAndRotation(new Vector3(50f, 30f, 50f), Quaternion.Euler(13f, 42f, 7f));
            var muzzle = (Transform)Get(gun, "_muzzle");
            Invoke(gun, "Fire");
            var shots = (List<ShotSpec>)Get(gun, "_shots");
            Require(shots.Count == 1 && shots[0].Kind == ShotKind.Hitscan
                && Near(shots[0].Origin, muzzle.position), "unmodified gun fires from body muzzle");
            var normalFlash = ((List<GunMuzzleEffect>)Get(gun, "_muzzleEffects")).Single();
            Require(Near(normalFlash.transform.position, muzzle.position), "basic flash matches body muzzle");

            foreach (string name in new[] { "Laser", "Chain", "Shotgun", "Explosion", "Homing" })
                GameManager.Instance.RequestUpgrade(AssetDatabase.LoadAssetAtPath<UpgradeData>(
                    "Assets/_Project/Data/Upgrades/" + name + ".asset"));
            Require(host.Modules.Count == 5, "five modules acquired through RequestUpgrade");
            Invoke(gun, "Fire");
            var emitted = shots.ToArray();
            Require(emitted.Length == 5 && emitted.All(s => s.Kind != ShotKind.Hitscan),
                "combined replacement and additional shots preserve basic-shot policy");
            foreach (ShotSpec shot in emitted)
            {
                Require(shot.FirePoint != null && Near(shot.Origin, shot.FirePoint.position),
                    shot.Kind + " originates at its equipped part after moving and rotating gun");
                if (shot.Kind != ShotKind.Homing)
                    Require(Vector3.Dot(shot.Direction, shot.FirePoint.forward) > 0.99999f,
                        shot.Kind + " follows part forward");
                else
                    Require(Vector3.Angle(shot.Direction, shot.FirePoint.forward) <= 20.01f,
                        "homing spread is centered on part forward");
            }
            var flashes = (List<GunMuzzleEffect>)Get(gun, "_muzzleEffects");
            Require(flashes.Count == 4 && flashes.All(f => f.IsPlaying), "four concurrent generic flashes are reused");
            foreach (ShotSpec shot in emitted.Where(s => s.Kind != ShotKind.Spread))
                Require(flashes.Any(f => Near(f.transform.position, shot.Origin)
                    && Vector3.Dot(f.transform.forward, shot.Direction) > 0.99999f),
                    shot.Kind + " flash matches shot geometry");
            var spread = emitted.Single(s => s.Kind == ShotKind.Spread);
            var spreadFlash = (ShotgunMuzzleEffect)Get(gun, "_shotgunMuzzleEffect");
            Require(Near(spreadFlash.transform.position, spread.Origin)
                && Quaternion.Angle(spreadFlash.transform.rotation, spread.FirePoint.rotation) < 0.01f,
                "shotgun flash matches shotgun opening including gun roll");

            var explosive = (IList)Get(gun, "_explosiveProjectiles");
            var projectile = (GameObject)explosive[0].GetType().GetField("Object").GetValue(explosive[0]);
            Require(Near(projectile.transform.position, emitted.Single(s => s.Kind == ShotKind.Explosive).Origin),
                "explosive projectile spawns at side barrel");
            var homing = (List<HomingProjectile>)Get(gun, "_activeHomingProjectiles");
            Require(homing.Count == 1 && Near(homing[0].transform.position,
                emitted.Single(s => s.Kind == ShotKind.Homing).Origin), "homing projectile spawns at lower opening");
            var trail = ((IDictionary)Get(gun, "_homingLaserByProjectile"))[homing[0]] as HomingLaserEffect;
            Require(trail != null && Near(trail.transform.position, homing[0].transform.position),
                "homing trail starts at projectile origin");
            Invoke(gun, "ClearExplosiveProjectiles");
            Invoke(gun, "ClearHomingProjectiles");

            var laser = emitted.Single(s => s.Kind == ShotKind.Piercing);
            Vector3 portPosition = laser.FirePoint.localPosition;
            Quaternion portRotation = laser.FirePoint.localRotation;
            try
            {
                laser.FirePoint.position += gun.transform.right * 0.2f;
                laser.FirePoint.rotation *= Quaternion.Euler(0f, 9f, 0f);
                Invoke(gun, "RefreshShotEffect");
                Require(Near((Vector3)Get(gun, "_shotEffectOrigin"), laser.FirePoint.position)
                    && Vector3.Dot((Vector3)Get(gun, "_shotEffectDirection"), laser.FirePoint.forward) > 0.99999f,
                    "held laser follows part between damage ticks, not body muzzle");
                var effect = (GameObject)Get(gun, "_shotEffectObject");
                Require(Near(effect.transform.position, laser.FirePoint.position), "rendered laser uses refreshed part origin");
            }
            finally { laser.FirePoint.SetLocalPositionAndRotation(portPosition, portRotation); }

            targetObject = new GameObject("FirePoint Verification Target", typeof(BoxCollider), typeof(ShotgunVerificationTarget));
            targetObject.layer = 30;
            targetObject.GetComponent<BoxCollider>().size = Vector3.one * 0.01f;
            var target = targetObject.GetComponent<ShotgunVerificationTarget>();
            foreach (ShotSpec original in emitted.Where(s => s.Kind == ShotKind.Piercing
                || s.Kind == ShotKind.Lightning || s.Kind == ShotKind.Spread))
            {
                ShotSpec shot = original;
                shot.Origin += gun.transform.right * 0.3f;
                shot.SpreadAngle = 0f;
                targetObject.transform.position = shot.Origin + shot.Direction * 2f;
                Physics.SyncTransforms();
                target.ResetTarget();
                ShotSpec wrong = shot;
                wrong.Origin = muzzle.position;
                Invoke(gun, "Execute", wrong);
                Require(target.HitCount == 0, shot.Kind + " rejects deliberately wrong body-muzzle origin");
                target.ResetTarget();
                Invoke(gun, "Execute", shot);
                int expected = shot.Kind == ShotKind.Spread ? shot.PelletCount : 1;
                Require(target.HitCount == expected && Mathf.Abs(target.DamageSum - expected * shot.Damage) < 0.001f,
                    shot.Kind + " hit geometry and damage use ShotSpec origin");
                if (shot.Kind == ShotKind.Lightning)
                {
                    var chain = (ChainLightningEffect)Get(gun, "_chainLightning");
                    Array states = (Array)Get(chain, "states");
                    Require(states.Cast<object>().Any(s => Near((Vector3)s.GetType().GetField("from").GetValue(s), shot.Origin)),
                        "chain first visual segment starts at shot origin");
                }
            }
            targetObject.SetActive(false);
            for (int i = 0; i < 20; i++)
            {
                Invoke(gun, "Fire");
                Invoke(gun, "ClearExplosiveProjectiles");
                Invoke(gun, "ClearHomingProjectiles");
            }
            Require(flashes.Count == 4 && Get(gun, "_shotgunMuzzleEffect") == spreadFlash,
                "twenty combined shots do not grow muzzle effect instances");
            Invoke(gun, "StopShotEffect");
            Require(!(bool)Get(gun, "_shotEffectPlaying") && Get(gun, "_shotEffectFirePoint") == null,
                "laser stop releases live source");
            gun.enabled = false;
            Require(flashes.Count == 0 && Get(gun, "_shotgunMuzzleEffect") == null,
                "weapon disable releases all muzzle effects");
            gun.enabled = true;
            Invoke(gun, "Fire");
            int requiredFlashes = shots.Where(s => s.Kind != ShotKind.Spread)
                .Select(s => s.FirePoint).Distinct().Count();
            Require(flashes.Count == requiredFlashes && flashes.Count <= 4,
                "re-enable recreates only required muzzle effects (homing keeps its firing interval)");
            foreach (IWeaponModule module in host.Modules.ToArray())
            {
                var component = (MonoBehaviour)module;
                component.enabled = false;
                component.enabled = true;
            }
            Invoke(gun, "Fire");
            Require(shots.All(s => s.FirePoint != null && Near(s.Origin, s.FirePoint.position)),
                "module re-enable preserves fire-point wiring");
            Result = "PASS (fire points)";
            Debug.Log("[WeaponModels244] " + Result);
        }
        catch (Exception e) { Result = "FAIL: " + e; throw; }
        finally
        {
            Invoke(gun, "StopShotEffect");
            Invoke(gun, "StopMuzzleEffect");
            Invoke(gun, "StopChainLightning");
            Invoke(gun, "ClearExplosiveProjectiles");
            Invoke(gun, "ClearHomingProjectiles");
            Invoke(gun, "StopHomingLaserEffects");
            if (targetObject != null) Object.Destroy(targetObject);
            gun.transform.SetPositionAndRotation(position, rotation);
            Set(gun, "_damageableMask", mask);
            typeof(PlayerInput).GetProperty("FireHeld").SetValue(input, held);
            typeof(PlayerInput).GetProperty("FirePressed").SetValue(input, pressed);
            input.enabled = inputEnabled;
            Random.state = random;
            Directory.CreateDirectory("Temp/Agent244");
            File.WriteAllLines("Temp/Agent244/fire-points-result.txt", new[] { Result }.Concat(Evidence));
        }
    }

    static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.0001f;
    static object Get(object o, string name) => o.GetType().GetField(name, Private).GetValue(o);
    static void Set(object o, string name, object value) => o.GetType().GetField(name, Private).SetValue(o, value);
    static object Invoke(object o, string name, params object[] args) => o.GetType().GetMethod(name, Private).Invoke(o, args);
    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        Evidence.Add("PASS: " + message);
    }
}
