using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>接続中EditorのPlay Modeで本番のUpgrade/PlayerInput経路を検証する。</summary>
public static class HomingModuleVerification
{
    private sealed class HitProbe : IWeaponModule
    {
        public int HomingHits { get; private set; }
        public int NonComboHomingHits { get; private set; }
        public float HomingDamage { get; private set; }
        public int HomingShotSpecs { get; private set; }
        public int FirstHomingShotBatch { get; private set; }
        private bool _captureFirstHomingShotBatch;

        public void OnFire(in FireContext context, List<ShotSpec> shots)
        {
            int homingShotsThisFire = 0;
            foreach (ShotSpec shot in shots)
                if (shot.Kind == ShotKind.Homing)
                {
                    HomingShotSpecs++;
                    homingShotsThisFire++;
                }

            if (_captureFirstHomingShotBatch && FirstHomingShotBatch == 0 && homingShotsThisFire > 0)
                FirstHomingShotBatch = homingShotsThisFire;
        }

        public void OnHit(in HitContext context)
        {
            if (context.Weapon != WeaponKind.Gun || context.Shot != ShotKind.Homing)
                return;

            HomingHits++;
            HomingDamage += context.DealtDamage;
            if (context.Target != null && !context.Target.BuildsCombo)
                NonComboHomingHits++;
        }

        public void Reset()
        {
            HomingHits = 0;
            NonComboHomingHits = 0;
            HomingDamage = 0f;
            HomingShotSpecs = 0;
            FirstHomingShotBatch = 0;
            _captureFirstHomingShotBatch = false;
        }

        public void BeginFirstShotCapture()
        {
            FirstHomingShotBatch = 0;
            _captureFirstHomingShotBatch = true;
        }

        public void EndFirstShotCapture()
        {
            _captureFirstHomingShotBatch = false;
        }
    }

    private sealed class CatchTargetSetup
    {
        private sealed class TargetState
        {
            public WeaponModuleTestTarget Target;
            public bool Active;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
            public Vector3 LocalScale;
            public int Layer;
            public Collider[] Colliders;
            public bool[] ColliderEnabled;
        }

        private static readonly BindingFlags InstanceFields =
            BindingFlags.Instance | BindingFlags.NonPublic;
        private readonly List<TargetState> _states = new List<TargetState>();
        private readonly FieldInfo _maxHpField =
            typeof(WeaponModuleTestTarget).GetField("_maxHp", InstanceFields);
        private readonly FieldInfo _buildsComboField =
            typeof(WeaponModuleTestTarget).GetField("_buildsCombo", InstanceFields);
        private float _originalMaxHp;
        private bool _originalBuildsCombo;

        public WeaponModuleTestTarget Target { get; }
        public SphereCollider Sphere { get; }

        public CatchTargetSetup(
            HomingModuleGameplayTestController test,
            HomingModule module,
            LayerMask damageableMask)
        {
            Target = test.Targets.FirstOrDefault(target => target != null);
            if (Target == null || module == null || _maxHpField == null || _buildsComboField == null)
                throw new InvalidOperationException("Could not prepare the temporary homing catch target.");

            foreach (WeaponModuleTestTarget target in test.Targets)
            {
                if (target == null)
                    continue;

                Collider[] colliders = target.GetComponentsInChildren<Collider>(true);
                var state = new TargetState
                {
                    Target = target,
                    Active = target.gameObject.activeSelf,
                    LocalPosition = target.transform.localPosition,
                    LocalRotation = target.transform.localRotation,
                    LocalScale = target.transform.localScale,
                    Layer = target.gameObject.layer,
                    Colliders = colliders,
                    ColliderEnabled = colliders.Select(collider => collider.enabled).ToArray(),
                };
                _states.Add(state);
                target.gameObject.SetActive(target == Target);
                foreach (Collider collider in colliders)
                    collider.enabled = false;
            }

            Collider layerSource = _states
                .SelectMany(state => state.Colliders)
                .FirstOrDefault(collider =>
                    collider != null && (damageableMask.value & (1 << collider.gameObject.layer)) != 0);
            if (layerSource == null)
                throw new InvalidOperationException("No Sandbox target collider is on GunWeapon's damageable mask.");

            _originalMaxHp = (float)_maxHpField.GetValue(Target);
            _originalBuildsCombo = (bool)_buildsComboField.GetValue(Target);
            _maxHpField.SetValue(Target, 100000f);
            _buildsComboField.SetValue(Target, false);
            Target.gameObject.layer = layerSource.gameObject.layer;
            Target.transform.localScale = Vector3.one;
            SerializedObject gunSerialized = new SerializedObject(test.Gun);
            Transform gunMuzzle = gunSerialized.FindProperty("_muzzle").objectReferenceValue as Transform;
            if (gunMuzzle == null)
                throw new InvalidOperationException("GunWeapon._muzzle is not assigned.");
            Vector3 spawnOrigin = gunMuzzle.position;
            Target.transform.SetPositionAndRotation(
                spawnOrigin,
                Quaternion.identity);

            Sphere = Target.gameObject.AddComponent<SphereCollider>();
            Sphere.radius = 0.5f;
            Target.ResetTarget();
            Physics.SyncTransforms();
            Debug.Log(
                $"[HomingVerification] catch target layer={Target.gameObject.layer} mask={damageableMask.value} "
                + $"spawnOrigin={spawnOrigin:F3} bounds={Sphere.bounds} "
                + $"overlap={Physics.OverlapSphere(spawnOrigin, 0.04f, damageableMask.value).Length}");
        }

        public void Restore()
        {
            if (Target != null)
            {
                if (Sphere != null)
                {
                    Sphere.enabled = false;
                    Object.Destroy(Sphere);
                }

                _maxHpField?.SetValue(Target, _originalMaxHp);
                _buildsComboField?.SetValue(Target, _originalBuildsCombo);
            }

            foreach (TargetState state in _states)
            {
                if (state.Target == null)
                    continue;

                state.Target.transform.localPosition = state.LocalPosition;
                state.Target.transform.localRotation = state.LocalRotation;
                state.Target.transform.localScale = state.LocalScale;
                state.Target.gameObject.layer = state.Layer;
                for (int i = 0; i < state.Colliders.Length; i++)
                    if (state.Colliders[i] != null)
                        state.Colliders[i].enabled = state.ColliderEnabled[i];
                state.Target.gameObject.SetActive(state.Active);
            }

            Physics.SyncTransforms();
        }
    }

    private static HomingModuleGameplayTestController _test;
    private static int _failures;
    private static string _detail;
    private static bool _touchStarted;
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static bool _originalRunInBackground;
    private static HitProbe _hitProbe;
    private static List<IWeaponModule> _hostModules;
    private static CatchTargetSetup _catchTarget;
    private static Vector3 _originalGunPosition;
    private static bool _gunPositionCaptured;
    private static float _originalOverheatDuration;
    private static float _originalOverheatAmount;
    private static bool _originalOverheated;
    private static bool _overheatStateCaptured;
    private static readonly BindingFlags PrivateInstance =
        BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Weapon Modules/Verify Homing (Play Mode)")]
    public static void Run()
    {
        if (!EditorApplication.isPlaying)
            throw new InvalidOperationException("Open HomingModuleGameplayTest and enter Play Mode first.");
        if (Steps.Count != 0)
            throw new InvalidOperationException("Homing verification is already running.");

        _test = Object.FindAnyObjectByType<HomingModuleGameplayTestController>();
        if (_test == null)
            throw new InvalidOperationException("Homing Sandbox controller is not loaded.");

        _failures = 0;
        _detail = "not completed";
        _originalRunInBackground = Application.runInBackground;
        Application.runInBackground = true;
        Steps.Push(Verify());
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Play Mode stopped during verification.");
            if (_touchStarted)
                Simulate(TouchPhase.Stationary);
            IEnumerator current = Steps.Peek();
            if (!current.MoveNext())
            {
                Steps.Pop();
                if (Steps.Count == 0) Finish();
            }
            else if (current.Current is IEnumerator nested)
            {
                Steps.Push(nested);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            _failures++;
            _detail = exception.ToString();
            DisposeRemainingSteps();
            Finish();
        }
    }

    private static IEnumerator Verify()
    {
        float readinessDeadline = Time.realtimeSinceStartup + 5f;
        while (GameManager.Instance == null && Time.realtimeSinceStartup < readinessDeadline)
            yield return null;

        var game = GameManager.Instance;
        var host = _test.Host;
        var gun = _test.Gun;
        Require(game != null && host != null && gun != null, "GameManager / WeaponModuleHost / GunWeapon refs");
        if (game == null || host == null || gun == null)
            yield break;

        if (game.Phase == GamePhase.Title)
            game.RequestStartGame();
        _test.AlignRange();
        _test.ResetTargets();

        _test.ApplyHoming();
        yield return Wait(0.1f);
        HomingModule module = host.Modules.OfType<HomingModule>().SingleOrDefault();
        Require(module != null, "Homing UpgradeData attaches one HomingModule");
        if (module == null) yield break;

        var serialized = new SerializedObject(module);
        Require(Mathf.Abs(serialized.FindProperty("_shotsPerSecond").floatValue - 10f) < 0.001f,
            "default homing rate is 10/s");
        Require(Mathf.Abs(serialized.FindProperty("_damage").floatValue - 2f) < 0.001f,
            "default homing damage is 2");
        VerifyShotSpecOrigin(module);
        GameObject projectilePrefab = serialized.FindProperty("_projectilePrefab").objectReferenceValue as GameObject;
        Require(projectilePrefab != null
            && projectilePrefab.GetComponent<HomingProjectile>() != null
            && projectilePrefab.GetComponent<Collider>() == null,
            "homing projectile has no collider");

        try
        {
            SetupProbeAndCatchTarget(gun);
            _catchTarget.Sphere.enabled = true;
            _test.ResetTargets();

            _hitProbe.Reset();
            yield return HoldTouch(1f);
            bool observedHomingDamage = _hitProbe.HomingHits > 0
                && Mathf.Abs(_hitProbe.HomingDamage / _hitProbe.HomingHits - 2f) < 0.01f;
            Require(observedHomingDamage, "real PlayerInput Homing hits route 2 damage through GunWeapon");
            Require(_hitProbe.NonComboHomingHits > 0,
                "initial-overlap hit on BuildsCombo=false target uses the shared damage route");
            int initialOverlapHits = _hitProbe.NonComboHomingHits;

            _hitProbe.Reset();
            yield return HoldTouch(10f);
            int tenSecondShots = _hitProbe.HomingShotSpecs;
            Require(tenSecondShots >= 95 && tenSecondShots <= 105,
                $"10-second continuous fire produces 95-105 homing shots (observed {tenSecondShots})");
            int poolAfterTenSeconds = CountProjectiles();
            yield return HoldTouch(2f);
            int poolAfterContinuedFire = CountProjectiles();
            Require(poolAfterTenSeconds <= 32 && poolAfterContinuedFire <= 32,
                $"projectile instances remain bounded during continued fire ({poolAfterTenSeconds}->{poolAfterContinuedFire})");

            // End the continuous-fire phase long enough for HomingModule's pace reset
            // threshold before measuring a fresh press.
            yield return Wait(1f);
            _hitProbe.Reset();
            var pulseShotCounts = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                _hitProbe.BeginFirstShotCapture();
                float pressStartedAt = Time.realtimeSinceStartup;
                Simulate(TouchPhase.Began);
                _touchStarted = true;
                float firstShotDeadline = pressStartedAt + 0.5f;
                while (_hitProbe.FirstHomingShotBatch == 0
                    && Time.realtimeSinceStartup < firstShotDeadline)
                    yield return null;

                int initialShotCount = _hitProbe.FirstHomingShotBatch;
                pulseShotCounts.Add(initialShotCount);
                yield return Wait(Mathf.Max(0f, 0.1f - (Time.realtimeSinceStartup - pressStartedAt)));
                Simulate(TouchPhase.Ended);
                _touchStarted = false;
                _hitProbe.EndFirstShotCapture();
                Require(initialShotCount == 1,
                    $"0.1-second press #{i + 1} starts with one homing shot (observed {initialShotCount})");
                yield return Wait(1f);
            }

            _catchTarget.Sphere.enabled = false;
            yield return VerifyProjectileDetachedFromGun(gun);
            yield return VerifyThirtySecondEffectCap(gun);
            yield return VerifyMissingEffectReference(gun);
            yield return VerifyGunDisableCleanup(gun);
            yield return VerifyPhaseCleanup(gun, host);

            _detail = $"10sShots={tenSecondShots}, pool={poolAfterTenSeconds}->{poolAfterContinuedFire}, "
                + $"pulseShots={string.Join(",", pulseShotCounts)}, initialOverlapHits={initialOverlapHits}";
        }
        finally
        {
            CleanupRuntimeChanges();
        }
    }

    private static void VerifyShotSpecOrigin(HomingModule module)
    {
        const float tolerance = 0.0001f;
        Vector3 expectedOrigin = new Vector3(17.25f, -3.5f, 2.75f);
        Vector3 expectedDirection = new Vector3(0.2f, 0.1f, 1f);
        var shots = new List<ShotSpec>();
        FieldInfo hasFired = typeof(HomingModule).GetField("_hasFired", PrivateInstance);
        FieldInfo lastFireTime = typeof(HomingModule).GetField("_lastFireTime", PrivateInstance);
        FieldInfo accumulator = typeof(HomingModule).GetField("_shotAccumulator", PrivateInstance);
        object originalHasFired = hasFired.GetValue(module);
        object originalLastFireTime = lastFireTime.GetValue(module);
        object originalAccumulator = accumulator.GetValue(module);
        try
        {
            var context = new FireContext(expectedOrigin, expectedDirection, 2f);
            module.OnFire(in context, shots);
            Require(shots.Count > 0, "direct HomingModule.OnFire produces a ShotSpec");
            Require(shots.All(shot => Vector3.Distance(shot.Origin, expectedOrigin) <= tolerance),
                "Homing ShotSpec.Origin matches FireContext.Origin even when module is offset");
        }
        finally
        {
            hasFired.SetValue(module, originalHasFired);
            lastFireTime.SetValue(module, originalLastFireTime);
            accumulator.SetValue(module, originalAccumulator);
        }
    }

    private static void SetupProbeAndCatchTarget(GunWeapon gun)
    {
        _hostModules = _test.Host.Modules as List<IWeaponModule>;
        if (_hostModules == null)
            throw new InvalidOperationException("WeaponModuleHost module list is not the expected runtime list.");

        _hitProbe = new HitProbe();
        _hostModules.Add(_hitProbe);
        LayerMask damageableMask = (LayerMask)typeof(GunWeapon)
            .GetField("_damageableMask", PrivateInstance)
            .GetValue(gun);
        HomingModule module = _test.Host.Modules.OfType<HomingModule>().Single();
        _catchTarget = new CatchTargetSetup(_test, module, damageableMask);
        _originalGunPosition = gun.transform.position;
        _gunPositionCaptured = true;

        FieldInfo overheatDuration = typeof(GunWeapon).GetField("_timeToOverHeat", PrivateInstance);
        FieldInfo overheatAmount = typeof(GunWeapon).GetField("_percentageOfOverHeat", PrivateInstance);
        FieldInfo overheated = typeof(GunWeapon).GetField("_isOverHeat", PrivateInstance);
        _originalOverheatDuration = (float)overheatDuration.GetValue(gun);
        _originalOverheatAmount = (float)overheatAmount.GetValue(gun);
        _originalOverheated = (bool)overheated.GetValue(gun);
        _overheatStateCaptured = true;
        overheatDuration.SetValue(gun, 120f);
        overheatAmount.SetValue(gun, 0f);
        overheated.SetValue(gun, false);
    }

    private static IEnumerator VerifyProjectileDetachedFromGun(GunWeapon gun)
    {
        _test.ResetTargets();
        _hitProbe.Reset();
        yield return HoldTouchUntilProjectiles(0.5f);
        List<HomingProjectile> active = GetActiveProjectiles(gun);
        HomingProjectile projectile = active.FirstOrDefault();
        Require(projectile != null, "a homing projectile is active before moving the gun");
        if (projectile == null)
            yield break;

        Require(projectile.transform.parent == null, "flying projectile is detached from the gun hierarchy");
        Vector3 beforeMove = projectile.transform.position;
        gun.transform.position += Vector3.right * 5f;
        yield return Wait(0.1f);
        bool notDragged = projectile != null
            && projectile.gameObject.activeInHierarchy
            && Vector3.Distance(projectile.transform.position, beforeMove) < 2.5f;
        Require(notDragged, "moving the gun does not translate a flying projectile with it");
        Require(PlayingHomingEffects(gun) == active.Count && PlayingHomingEffects(gun) <= 32,
            $"one playing E-11 trail per flying projectile (effects={PlayingHomingEffects(gun)}, projectiles={active.Count})");
        gun.transform.position = _originalGunPosition;
        yield return EndTouch();
        yield return Wait(0.5f);
        Require(PlayingHomingEffects(gun) == 0, "released E-11 trails finish and become hidden");
    }

    private static IEnumerator VerifyThirtySecondEffectCap(GunWeapon gun)
    {
        _test.ResetTargets();
        _hitProbe.Reset();
        yield return HoldTouch(30f);
        int effectCount = CountHomingEffects(gun);
        Require(effectCount <= 32, $"30-second continuous fire keeps E-11 instances capped at 32 (observed {effectCount})");
        yield return EndTouch();
    }

    private static IEnumerator VerifyMissingEffectReference(GunWeapon gun)
    {
        FieldInfo effectPrefab = typeof(GunWeapon).GetField("_homingLaserEffectPrefab", PrivateInstance);
        FieldInfo reported = typeof(GunWeapon).GetField("_reportedMissingHomingLaserPrefab", PrivateInstance);
        object originalPrefab = effectPrefab.GetValue(gun);
        object originalReported = reported.GetValue(gun);
        int matchingErrors = 0;
        void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error && condition.Contains("_homingLaserEffectPrefab が未設定です"))
                matchingErrors++;
        }

        try
        {
            effectPrefab.SetValue(gun, null);
            reported.SetValue(gun, false);
            Application.logMessageReceived += OnLog;
            _hitProbe.Reset();
            yield return HoldTouch(0.3f);
            Require(_hitProbe.HomingShotSpecs > 0,
                "missing E-11 prefab does not suppress homing shot execution");
            Require(matchingErrors == 1,
                $"missing E-11 prefab logs exactly one error (observed {matchingErrors})");
        }
        finally
        {
            Application.logMessageReceived -= OnLog;
            effectPrefab.SetValue(gun, originalPrefab);
            reported.SetValue(gun, originalReported);
        }
    }

    private static IEnumerator VerifyGunDisableCleanup(GunWeapon gun)
    {
        _test.ResetTargets();
        yield return HoldTouchUntilProjectiles(0.5f);
            Require(GetActiveProjectiles(gun).Count > 0, "a flying projectile exists before G disable");
            _test.ToggleGunEnabled();
            yield return Wait(0.1f);
            Require(CountProjectiles() == 0, "G disable destroys flying and pooled projectiles");
            Require(CountHomingEffects(gun) == 0, "G disable destroys E-11 trail instances");
            _test.ToggleGunEnabled();
            yield return Wait(0.1f);
            Require(gun.isActiveAndEnabled, "G re-enable restores GunWeapon");
            yield return EndTouch();
    }

    private static IEnumerator VerifyPhaseCleanup(GunWeapon gun, WeaponModuleHost host)
    {
        _test.ApplyHoming();
        yield return Wait(0.1f);
        HomingModule module = host.Modules.OfType<HomingModule>().SingleOrDefault();
        Require(module != null, "HomingModule can be reapplied after G re-enable");
        if (module == null)
            yield break;
        if (!_hostModules.Contains(_hitProbe))
            _hostModules.Add(_hitProbe);

        _test.ResetTargets();
        yield return HoldTouchUntilProjectiles(0.5f);
        Require(GetActiveProjectiles(gun).Count > 0, "a flying projectile exists before P Title transition");
        _test.TogglePhase();
        yield return Wait(0.1f);
        Require(GetActiveProjectiles(gun).Count == 0, "P Title transition leaves no flying projectiles");
        Require(PlayingHomingEffects(gun) == 0
            && GetHomingEffects(gun).All(effect => effect == null || !effect.gameObject.activeSelf),
            "P Title transition stops and hides all E-11 trail instances");
        yield return EndTouch();
        _test.TogglePhase();
        yield return Wait(0.1f);
        Require(CountHomingEffects(gun) > 0, "E-11 trail instances are recreated after phase reset and firing");
    }

    private static IEnumerator HoldTouch(float seconds, float releaseWaitSeconds = 0.2f)
    {
        Simulate(TouchPhase.Began);
        _touchStarted = true;
        yield return Wait(seconds);
        Simulate(TouchPhase.Ended);
        _touchStarted = false;
        if (releaseWaitSeconds > 0f)
            yield return Wait(releaseWaitSeconds);
    }

    private static IEnumerator HoldTouchUntilProjectiles(float timeoutSeconds)
    {
        Simulate(TouchPhase.Began);
        _touchStarted = true;
        float deadline = Time.realtimeSinceStartup + timeoutSeconds;
        while (GetActiveProjectiles(_test.Gun).Count == 0
            && Time.realtimeSinceStartup < deadline)
            yield return null;
    }

    private static IEnumerator EndTouch()
    {
        if (_touchStarted)
            Simulate(TouchPhase.Ended);
        _touchStarted = false;
        yield return Wait(0.2f);
    }

    private static List<HomingProjectile> GetActiveProjectiles(GunWeapon gun)
    {
        var result = new List<HomingProjectile>();
        if (gun == null)
            return result;
        var active = typeof(GunWeapon).GetField("_activeHomingProjectiles", PrivateInstance)
            .GetValue(gun) as List<HomingProjectile>;
        if (active != null)
            result.AddRange(active.Where(projectile => projectile != null && projectile.gameObject.activeInHierarchy));
        return result;
    }

    private static void CleanupRuntimeChanges()
    {
        if (_touchStarted)
        {
            try { Simulate(TouchPhase.Ended); }
            catch { /* Finish restores runtime state even if the Editor stopped updating. */ }
        }
        _touchStarted = false;

        if (_gunPositionCaptured && _test != null && _test.Gun != null)
            _test.Gun.transform.position = _originalGunPosition;
        _gunPositionCaptured = false;

        if (_overheatStateCaptured && _test != null && _test.Gun != null)
        {
            FieldInfo duration = typeof(GunWeapon).GetField("_timeToOverHeat", PrivateInstance);
            FieldInfo amount = typeof(GunWeapon).GetField("_percentageOfOverHeat", PrivateInstance);
            FieldInfo overheated = typeof(GunWeapon).GetField("_isOverHeat", PrivateInstance);
            duration?.SetValue(_test.Gun, _originalOverheatDuration);
            amount?.SetValue(_test.Gun, _originalOverheatAmount);
            overheated?.SetValue(_test.Gun, _originalOverheated);
        }
        _overheatStateCaptured = false;

        _catchTarget?.Restore();
        _catchTarget = null;
        _hostModules?.Remove(_hitProbe);
        _hostModules = null;
        _hitProbe = null;
    }

    private static void DisposeRemainingSteps()
    {
        while (Steps.Count > 0)
        {
            IEnumerator step = Steps.Pop();
            if (step is IDisposable disposable)
                disposable.Dispose();
        }
    }

    private static IEnumerator Wait(float seconds)
    {
        float until = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < until) yield return null;
    }

    private static void Simulate(TouchPhase phase)
    {
        MethodInfo method = typeof(Input).GetMethod(
            "SimulateTouch",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (method == null)
            throw new MissingMethodException("Input.SimulateTouch");
        method.Invoke(null, new object[]
        {
            new Touch { fingerId = 0, position = new Vector2(800, 400), phase = phase }
        });
    }

    private static int CountProjectiles() => Resources.FindObjectsOfTypeAll<HomingProjectile>()
        .Count(projectile => projectile != null && projectile.gameObject.scene.IsValid());

    private static List<HomingLaserEffect> GetHomingEffects(GunWeapon gun)
    {
        var effects = typeof(GunWeapon).GetField("_homingLaserEffects", PrivateInstance)
            .GetValue(gun) as List<HomingLaserEffect>;
        return effects ?? new List<HomingLaserEffect>();
    }

    private static int CountHomingEffects(GunWeapon gun)
    {
        return GetHomingEffects(gun).Count(effect => effect != null);
    }

    private static int PlayingHomingEffects(GunWeapon gun)
    {
        return GetHomingEffects(gun).Count(effect => effect != null && effect.IsPlaying);
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
        {
            _failures++;
            _detail = "failed: " + label + " | " + _test.Snapshot();
            Debug.LogError("[HomingVerification] " + _detail);
        }
        else
        {
            Debug.Log("[HomingVerification] PASS " + label);
        }
    }

    private static void Finish()
    {
        EditorApplication.update -= Tick;
        if (_touchStarted)
        {
            try { Simulate(TouchPhase.Ended); }
            catch (Exception exception) { Debug.LogWarning(exception.Message); }
        }
        _touchStarted = false;
        Application.runInBackground = _originalRunInBackground;
        string status = _failures == 0 ? "PASS" : "FAIL";
        int children = CountProjectiles();
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string resultDirectory = Path.Combine(projectRoot, "Temp", "AgentVerify", "results");
        Directory.CreateDirectory(resultDirectory);
        string result = "{\"name\":\"HomingModule\",\"status\":\"" + status
            + "\",\"failures\":" + _failures.ToString(CultureInfo.InvariantCulture)
            + ",\"children\":" + children.ToString(CultureInfo.InvariantCulture)
            + ",\"detail\":\"" + _detail.Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", " ").Replace("\n", " ")
            + "\",\"finishedAt\":\"" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\"}";
        File.WriteAllText(Path.Combine(resultDirectory, "HomingModule.json"), result);
        Debug.Log($"[HomingVerification] {status} failures={_failures} children={children} detail={_detail}");
        Steps.Clear();
    }
}
