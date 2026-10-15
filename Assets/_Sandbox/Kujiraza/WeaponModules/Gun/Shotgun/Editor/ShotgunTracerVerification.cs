using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

public static class ShotgunTracerVerification
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class Shot
    {
        public Vector3[] Endpoints;
        public int Hits;
        public float Damage;
        public int Combo;
        public int OnHits;
        public float NextRandom;
    }

    public static IEnumerator Verify(
        ShotgunModuleGameplayTestController test,
        ShotgunVerificationTarget target,
        ShotgunHitProbe probe,
        Action<string> record)
    {
        GunWeapon gun = test.Gun;
        var module = test.Host.Modules.OfType<ShotgunModule>().Single();
        var settings = new SerializedObject(module);
        int originalCount = settings.FindProperty("_pelletCount").intValue;
        float originalAngle = settings.FindProperty("_spreadAngle").floatValue;
        float originalRange = settings.FindProperty("_range").floatValue;
        Vector3 targetPosition = target.transform.position;
        Vector3 targetScale = target.transform.localScale;
        bool targetActive = target.gameObject.activeSelf;
        Vector3 muzzlePosition = test.Muzzle.position;
        var randomState = Random.state;
        FieldInfo prefabField = typeof(GunWeapon).GetField("_shotgunTracerEffectPrefab", PrivateInstance);
        Object prefab = (Object)prefabField.GetValue(gun);
        FieldInfo warningField = typeof(GunWeapon).GetField("_reportedMissingShotgunTracerPrefab", PrivateInstance);
        bool warned = (bool)warningField.GetValue(gun);
        Require(prefab != null, "production tracer prefab is wired");

        try
        {
            target.transform.position = muzzlePosition + test.Muzzle.forward * 4f;
            target.transform.localScale = Vector3.one * 2.2f;
            target.gameObject.SetActive(true);
            Physics.SyncTransforms();

            Shot shown = Shoot(gun, target, probe, 210);
            Require(shown.Hits == 8 && shown.Endpoints.Length == 8, "eight hit traces");
            for (int i = 0; i < shown.Endpoints.Length; i++)
                Require(Vector3.Distance(shown.Endpoints[i], target.HitPoints[i]) < 0.0001f,
                    "trace ends at the actual pellet hit");
            prefabField.SetValue(gun, null);
            warningField.SetValue(gun, true);
            Shot hidden = Shoot(gun, target, probe, 210);
            Require(hidden.Endpoints.Length == 0
                && hidden.Hits == shown.Hits && hidden.Damage == shown.Damage
                && hidden.Combo == shown.Combo && hidden.OnHits == shown.OnHits
                && hidden.NextRandom == shown.NextRandom,
                "rendering does not alter hits, damage, combo, OnHit, or random state");
            prefabField.SetValue(gun, prefab);
            record("#210 hit endpoints and rendering-on/off gameplay parity");

            target.gameObject.SetActive(false);
            Shot missed = Shoot(gun, target, probe, 210);
            Require(missed.Endpoints.Length == 8 && missed.Hits == 0 && missed.Combo == 0
                && missed.OnHits == 0, "all missed pellets are visible without hit notifications");
            WeaponStats stats = (WeaponStats)typeof(GunWeapon).GetField("_stats", PrivateInstance).GetValue(gun);
            CheckMisses(missed, muzzlePosition, test.Muzzle.forward, stats.Range, originalAngle);
            record("#210 all misses use real directions and the weapon range");

            target.transform.localScale = Vector3.one * 0.6f;
            target.gameObject.SetActive(true);
            Physics.SyncTransforms();
            Shot mixed = Shoot(gun, target, probe, 210);
            Require(mixed.Hits > 0 && mixed.Hits < 8 && mixed.Endpoints.Length == 8,
                "one shot contains both hits and misses");
            int hitEndpoints = mixed.Endpoints.Count(point =>
                target.HitPoints.Any(hit => Vector3.Distance(point, hit) < 0.0001f));
            Require(hitEndpoints == mixed.Hits, "mixed traces contain every actual hit");
            foreach (Vector3 endpoint in mixed.Endpoints)
                if (!target.HitPoints.Any(hit => Vector3.Distance(endpoint, hit) < 0.0001f))
                    Require(Mathf.Abs(Vector3.Distance(muzzlePosition, endpoint) - stats.Range) < 0.001f,
                        "mixed misses end at range");
            record($"#210 mixed shot: hits={mixed.Hits} misses={8 - mixed.Hits}");

            target.gameObject.SetActive(false);
            SetSettings(settings, 11, 30f, 3f);
            Shot custom = Shoot(gun, target, probe, 210);
            Require(custom.Endpoints.Length == 11, "pellet count is not hard-coded to eight");
            CheckMisses(custom, muzzlePosition, test.Muzzle.forward, 3f, 30f);
            bool rejectedWrongRange = false;
            try { CheckMisses(custom, muzzlePosition, test.Muzzle.forward, 2f, 30f); }
            catch (InvalidOperationException) { rejectedWrongRange = true; }
            Require(rejectedWrongRange, "the verifier rejects a deliberately incorrect range");
            ShotgunTracerEffect[] effects = Playing(gun);
            var lines = effects.Select(effect => effect.GetComponent<LineRenderer>()).ToArray();
            LineRenderer firstLine = lines[0];
            Vector3 firstEndpoint = firstLine.GetPosition(1);
            float flashWidth = firstLine.widthMultiplier;
            Color flashColor = firstLine.startColor;
            MethodInfo applyFrame = typeof(ShotgunTracerEffect).GetMethod("ApplyFrame", PrivateInstance);
            applyFrame.Invoke(effects[0], new object[] { 0.5f });
            float trailAlpha = firstLine.startColor.a;
            Require(firstLine.widthCurve.Evaluate(1f) < firstLine.widthCurve.Evaluate(0f),
                "the trace tapers toward the actual endpoint");
            Require(firstLine.widthMultiplier < flashWidth && firstLine.startColor.g < flashColor.g,
                "the bright flash becomes a thinner amber afterimage");
            Require(firstLine.startColor.r > firstLine.startColor.g
                && firstLine.startColor.g > firstLine.startColor.b,
                "the afterimage uses a warm color");
            applyFrame.Invoke(effects[0], new object[] { 0.85f });
            Require(firstLine.startColor.a < trailAlpha && firstLine.GetPosition(1) == firstEndpoint,
                "the afterimage fades without moving the hit or miss endpoint");
            effects[0].Play();
            record("#210 warm flash, tapered width, fading afterimage, fixed endpoints");
            effects[0].Stop();
            Require(!effects[0].IsPlaying && effects[1].IsPlaying, "instances stop independently");
            effects[0].Play();
            effects[0].gameObject.SetActive(false);
            effects[0].Play();
            Require(effects[0].IsPlaying && Playing(gun).Length == 11,
                "stop/replay and disable/replay keep the existing renderers usable");
            test.Muzzle.position += Vector3.right;
            foreach (LineRenderer line in lines)
                Require(Vector3.Distance(line.GetPosition(0), muzzlePosition) < 0.0001f,
                    "fired traces do not follow the moving muzzle");
            test.Muzzle.position = muzzlePosition;
            float duration = new SerializedObject((ShotgunTracerEffect)prefab).FindProperty("_duration").floatValue;
            float end = Time.time + duration + 0.03f;
            while (Time.time < end)
                yield return null;
            Require(Playing(gun).Length == 0
                && effects.All(effect => !effect.gameObject.activeSelf),
                "natural completion hides every trace");
            record("#210 custom count/angle/range, world-space positions, natural completion");

            int poolCount = Pool(gun).Count;
            for (int i = 0; i < 5; i++)
                Shoot(gun, target, probe, 210 + i);
            Require(Pool(gun).Count == poolCount, "stopped traces are reused without growth");
            for (int i = 0; i < 10; i++)
                typeof(GunWeapon).GetMethod("Fire", PrivateInstance).Invoke(gun, null);
            Require(Pool(gun).Count == 64, "rapid fire respects the tracer pool bound");
            Require(Pool(gun).All(effect => effect.transform.childCount == 0
                && effect.GetComponents<LineRenderer>().Length == 1),
                "replay does not accumulate renderer objects");
            gun.enabled = false;
            yield return null;
            Require(Pool(gun).Count == 0 && effects.All(effect => effect == null),
                "weapon disable destroys its traces");
            gun.enabled = true;
            Shot restarted = Shoot(gun, target, probe, 210);
            Require(restarted.Endpoints.Length == 11, "reenable recreates usable traces");
            record("#210 reuse, bounded rapid-fire pool, disable and reenable");
        }
        finally
        {
            gun.enabled = true;
            StopTraces(gun);
            prefabField.SetValue(gun, prefab);
            warningField.SetValue(gun, warned);
            SetSettings(settings, originalCount, originalAngle, originalRange);
            test.Muzzle.position = muzzlePosition;
            target.transform.position = targetPosition;
            target.transform.localScale = targetScale;
            target.gameObject.SetActive(targetActive);
            target.ResetTarget();
            probe.ResetTracking();
            Physics.SyncTransforms();
            Random.state = randomState;
        }
    }

    private static Shot Shoot(GunWeapon gun, ShotgunVerificationTarget target, ShotgunHitProbe probe, int seed)
    {
        StopTraces(gun);
        target.ResetTarget();
        probe.ResetTracking();
        int combo = GameManager.Instance.Combo;
        Random.InitState(seed);
        typeof(GunWeapon).GetMethod("Fire", PrivateInstance).Invoke(gun, null);
        return new Shot
        {
            Endpoints = Playing(gun).Select(effect => effect.GetComponent<LineRenderer>().GetPosition(1)).ToArray(),
            Hits = target.HitCount,
            Damage = target.DamageSum,
            Combo = GameManager.Instance.Combo - combo,
            OnHits = probe.HitCount,
            NextRandom = Random.value,
        };
    }

    private static void CheckMisses(Shot shot, Vector3 origin, Vector3 forward, float range, float angle)
    {
        foreach (Vector3 endpoint in shot.Endpoints)
        {
            Vector3 offset = endpoint - origin;
            Require(Mathf.Abs(offset.magnitude - range) < 0.001f, "miss length equals effective range");
            Require(Vector3.Angle(forward, offset) <= angle * 0.5f + 0.01f, "miss direction is inside the spread cone");
            Require(!float.IsNaN(endpoint.x) && !float.IsInfinity(endpoint.x)
                && !float.IsNaN(endpoint.y) && !float.IsInfinity(endpoint.y)
                && !float.IsNaN(endpoint.z) && !float.IsInfinity(endpoint.z), "finite trace coordinates");
        }
        Require(shot.Endpoints.Distinct().Count() == shot.Endpoints.Length,
            "misses are scattered, not repeated center rays");
    }

    private static void SetSettings(SerializedObject settings, int count, float angle, float range)
    {
        settings.Update();
        settings.FindProperty("_pelletCount").intValue = count;
        settings.FindProperty("_spreadAngle").floatValue = angle;
        settings.FindProperty("_range").floatValue = range;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    private static List<ShotgunTracerEffect> Pool(GunWeapon gun) =>
        (List<ShotgunTracerEffect>)typeof(GunWeapon).GetField("_shotgunTracerEffects", PrivateInstance).GetValue(gun);

    private static ShotgunTracerEffect[] Playing(GunWeapon gun) =>
        Pool(gun).Where(effect => effect != null && effect.IsPlaying).ToArray();

    private static void StopTraces(GunWeapon gun) =>
        typeof(GunWeapon).GetMethod("StopShotgunTracerEffects", PrivateInstance).Invoke(gun, null);

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException("[ShotgunTracerVerification] " + label);
    }
}
