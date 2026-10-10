using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// 【テンプレート】録画モーションで剣モジュールを検証する Play Mode 検証。
/// 複製して改名し、ApplyModule と Expect を対象モジュールに合わせて書き換える。
///
/// やること:
///   録画の区間（TriggerHold → Swing）を1つずつ再生し、標的ごとの命中数を区間ごとに記録する。
///   全区間を2周し、2周の結果が一致する（決定的）こと・シーンのオブジェクト数が増えないことを確かめる。
/// 再生そのものの正しさ（姿勢・入力・頭出し）は SwordMotionFoundationVerification の責務で、ここでは見ない。
/// </summary>
public static class DoTModuleVerification
{
    private const int Passes = 2;

    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();
    private static DoTModuleGameplayTestController _test;
    private static ControllerRecordingPlayer _player;
    private static string _outputDirectory;
    private static float _previousCaptureDeltaTime;
    private static bool _previousRunInBackground;
    private static GameObject _runtimeEnemyObject;
    private static EnemyHealth _runtimeEnemy;
    private static EnemyData _runtimeEnemyData;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify DoT Module (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "DoTModuleVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open the sword module gameplay test scene and enter Play Mode first.");
        _test = Object.FindAnyObjectByType<DoTModuleGameplayTestController>();
        if (_test == null || _test.Player == null)
            throw new InvalidOperationException("Sword module gameplay test is not loaded.");
        _player = _test.Player;
        _previousCaptureDeltaTime = Time.captureDeltaTime;
        _previousRunInBackground = Application.runInBackground;
        Application.runInBackground = true; // Editor が非フォーカスでも Play を進める
        Time.captureDeltaTime = 1f / Mathf.Max(1, _player.SampleRate);
        _outputDirectory = outputDirectory;
        Directory.CreateDirectory(outputDirectory);
        Evidence.Clear();
        Result = "Running";
        Steps.Push(Verify());
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        try
        {
            if (!EditorApplication.isPlaying)
                throw new InvalidOperationException("Play Mode stopped during verification.");
            if (!Steps.Peek().MoveNext())
            {
                Steps.Pop();
                if (Steps.Count == 0)
                    Finish("PASS");
            }
            else if (Steps.Peek().Current is IEnumerator nested)
            {
                Steps.Push(nested);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            Finish("FAIL: " + exception.Message);
        }
    }

    private static void Finish(string result)
    {
        EditorApplication.update -= Tick;
        Steps.Clear();
        Time.captureDeltaTime = _previousCaptureDeltaTime;
        Application.runInBackground = _previousRunInBackground;
        if (_player != null)
            _player.Release();
        CleanupRuntimeEnemy();
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[DoTModuleVerification] " + result);
    }

    private static IEnumerator NextFrame()
    {
        int frame = Time.frameCount;
        while (Time.frameCount == frame)
            yield return null;
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException(label + " | " + _test.Snapshot());
    }

    private static void Record(string line)
    {
        Evidence.Add(line);
        Debug.Log("[DoTModuleVerification] " + line);
    }

    // ───────── モジュールごとに書き換える所 ─────────

    /// <summary>検証対象のモジュールを装着する。例: _test.ApplyUpgrade()（シーンの _upgrade を設定しておく）。</summary>
    private static void ApplyModule()
    {
        _test.ApplyUpgrade();
    }

    /// <summary>
    /// 区間ごとの期待値。hits は標的ごとの命中数。満たさなければ Require で落とす。
    /// 例: ため斬撃なら TriggerHold 区間だけ追加ダメージ、Swing 区間は通常ダメージ、など。
    /// </summary>
    private static void Expect(RecordingSegment segment, int[] hits)
    {
    }

    // ─────────────────────────────────────

    private static DoTModule DoTModule()
    {
        return _test.Sword.Modules.OfType<DoTModule>().FirstOrDefault();
    }

    /// <summary>裂傷の成功確率を固定する（1=必ず成功、0=必ず失敗）。再装着で戻るので装着のたびに呼ぶ。</summary>
    private static DoTModule ForceActivationChance(float chance)
    {
        DoTModule module = DoTModule();
        Require(module != null, "DoT module attached for chance " + chance);
        FieldInfo field = typeof(DoTModule).GetField("_activationChance", BindingFlags.Instance | BindingFlags.NonPublic);
        Require(field != null, "DoTModule._activationChance");
        field.SetValue(module, chance);
        return module;
    }

    private static void RequireNear(float actual, float expected, float tolerance, string label)
    {
        Require(Mathf.Abs(actual - expected) <= tolerance,
            $"{label}: actual={actual:0.###}, expected={expected:0.###}±{tolerance:0.###}");
    }

    private static IEnumerator WaitSeconds(float seconds)
    {
        float until = Time.time + seconds;
        while (Time.time < until)
            yield return NextFrame();
    }

    private static EnemyHealth SpawnRuntimeEnemy(float hp)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/_Project/Prefabs/Enemy/EnemyGrunt.prefab");
        Require(prefab != null, "EnemyGrunt prefab");

        _runtimeEnemyObject = Object.Instantiate(prefab);
        _runtimeEnemyObject.name = "DoT Verification Enemy";
        _runtimeEnemyObject.transform.position = new Vector3(10f, -10f, 10f);

        _runtimeEnemy = _runtimeEnemyObject.GetComponent<EnemyHealth>();
        Require(_runtimeEnemy != null, "EnemyHealth");

        EnemyData sourceData = new SerializedObject(_runtimeEnemy)
            .FindProperty("_data")
            .objectReferenceValue as EnemyData;
        Require(sourceData != null, "EnemyData");

        _runtimeEnemyData = ScriptableObject.CreateInstance<EnemyData>();
        _runtimeEnemyData.Hp = hp;
        _runtimeEnemyData.Speed = sourceData.Speed;
        _runtimeEnemyData.Score = sourceData.Score;
        _runtimeEnemyData.Exp = sourceData.Exp;
        _runtimeEnemyData.KeepDistance = sourceData.KeepDistance;
        _runtimeEnemyData.AttackPoint = sourceData.AttackPoint;
        _runtimeEnemyData.Range = sourceData.Range;
        _runtimeEnemyData.AttackInterval = sourceData.AttackInterval;
        _runtimeEnemyData.WaterlineOffset = sourceData.WaterlineOffset;

        SerializedObject serializedEnemy = new SerializedObject(_runtimeEnemy);
        serializedEnemy.FindProperty("_data").objectReferenceValue = _runtimeEnemyData;
        serializedEnemy.ApplyModifiedPropertiesWithoutUndo();

        foreach (Behaviour behaviour in _runtimeEnemyObject.GetComponentsInChildren<Behaviour>(true))
            behaviour.enabled = behaviour == _runtimeEnemy;

        return _runtimeEnemy;
    }

    private static void CleanupRuntimeEnemy()
    {
        if (_runtimeEnemyObject != null)
            Object.Destroy(_runtimeEnemyObject);
        if (_runtimeEnemyData != null)
            Object.Destroy(_runtimeEnemyData);
        _runtimeEnemyObject = null;
        _runtimeEnemy = null;
        _runtimeEnemyData = null;
    }

    private static void ApplySwordHit(DoTModule module, IDamageable target)
    {
        module.OnHit(
            new HitContext(
                target is Component component ? component.transform.position : Vector3.zero,
                Vector3.up,
                target,
                10f,
                WeaponKind.Sword,
                ShotKind.Hitscan));
    }

    private static IEnumerator VerifyDotTickLifecycle()
    {
        DoTModule module = DoTModule();
        Require(module != null, "DoT module attached");
        EnemyHealth enemy = SpawnRuntimeEnemy(1000f);
        yield return NextFrame();
        RequireNear(enemy.CurrentHp, 1000f, 0.01f, "initial HP");

        ApplySwordHit(module, enemy);
        Require(enemy.IsDamageOverTimeActive, "DoT active after Sword hit");
        RequireNear(enemy.DamageOverTimeRemaining, 12f, 0.05f, "initial remaining duration");
        LacerationEffectPlayer lacerationPlayer = Object.FindAnyObjectByType<LacerationEffectPlayer>();
        Require(lacerationPlayer != null, "LacerationEffectPlayer present");
        int lacerationPoolSize = lacerationPlayer.InstanceCount;
        Require(lacerationPlayer.PlayingCount == 1, "E-6 plays when DoT is applied");

        GameManager gameManager = GameManager.Instance;
        Require(gameManager != null, "GameManager for DoT combo");
        int comboBefore = gameManager.Combo;
        float initialHp = enemy.CurrentHp;
        yield return WaitSeconds(1.55f);
        RequireNear(initialHp - enemy.CurrentHp, 5f, 0.25f, "first Tick damage");
        Require(gameManager.Combo - comboBefore == 1, "first DoT Tick adds combo");
        Require(lacerationPlayer.PlayingCount == 0, "E-6 stops after its duration");
        Require(lacerationPlayer.InstanceCount == lacerationPoolSize, "E-6 pool does not grow");

        yield return WaitSeconds(10.75f);
        RequireNear(initialHp - enemy.CurrentHp, 40f, 0.5f, "eight Tick total damage");
        Require(gameManager.Combo - comboBefore == 8, "each DoT Tick adds combo");
        Require(!enemy.IsDamageOverTimeActive, "DoT stops after duration");
        Record(
            $"tick lifecycle hp={enemy.CurrentHp:0.###} remaining={enemy.DamageOverTimeRemaining:0.###} " +
            $"comboDelta={gameManager.Combo - comboBefore}");
        CleanupRuntimeEnemy();
        yield return NextFrame();
    }

    private static IEnumerator VerifyReapplyAndFilters()
    {
        DoTModule module = DoTModule();
        Require(module != null, "DoT module attached for reapply");
        EnemyHealth enemy = SpawnRuntimeEnemy(1000f);
        yield return NextFrame();

        ApplySwordHit(module, enemy);
        yield return WaitSeconds(1.55f);
        float hpAfterFirstTick = enemy.CurrentHp;
        yield return WaitSeconds(0.4f);
        ApplySwordHit(module, enemy);
        RequireNear(enemy.CurrentHp, hpAfterFirstTick, 0.1f, "reapply does not tick immediately");
        Require(enemy.DamageOverTimeRemaining > 11.5f, "reapply extends duration");
        LacerationEffectPlayer lacerationPlayer = Object.FindAnyObjectByType<LacerationEffectPlayer>();
        Require(lacerationPlayer != null && lacerationPlayer.PlayingCount == 1, "E-6 replays on reapply");

        yield return WaitSeconds(1.2f);
        RequireNear(hpAfterFirstTick - enemy.CurrentHp, 5f, 0.25f, "reapply preserves Tick schedule");
        yield return WaitSeconds(10.8f);
        RequireNear(1000f - enemy.CurrentHp, 45f, 0.5f, "reapply adds one extended Tick");
        Require(!enemy.IsDamageOverTimeActive, "reapplied DoT ends at extended duration");

        CleanupRuntimeEnemy();
        yield return NextFrame();

        enemy = SpawnRuntimeEnemy(1000f);
        yield return NextFrame();
        ApplySwordHit(module, enemy);
        Require(enemy.IsDamageOverTimeActive, "Sword filter baseline");
        enemy.gameObject.SetActive(false);
        yield return NextFrame();
        enemy.gameObject.SetActive(true);
        yield return NextFrame();
        Require(!enemy.IsDamageOverTimeActive, "disable and re-enable clears DoT");
        CleanupRuntimeEnemy();
        yield return NextFrame();

        enemy = SpawnRuntimeEnemy(1000f);
        yield return NextFrame();
        module.OnHit(
            new HitContext(
                enemy.transform.position,
                Vector3.up,
                enemy,
                10f,
                WeaponKind.Gun,
                ShotKind.Hitscan));
        Require(!enemy.IsDamageOverTimeActive, "non-Sword hit does not apply DoT");

        WeaponModuleTestTarget obstacle = _test.Targets.FirstOrDefault(target => target != null && target.IsObstacle);
        Require(obstacle != null, "scene has an obstacle target");
        obstacle.ResetTarget();
        ApplySwordHit(module, obstacle);
        Require(!obstacle.IsDamageOverTimeActive && obstacle.DamageOverTimeApplyCount == 0, "obstacle rejects DoT");
        Require(!enemy.IsDamageOverTimeActive, "obstacle path does not affect enemy");
        CleanupRuntimeEnemy();
        yield return NextFrame();
    }

    /// <summary>シーンの標的（障害物以外）も敵として DoT を受け、E-6 が再生されること。</summary>
    private static IEnumerator VerifyTargetDamageOverTime()
    {
        DoTModule module = DoTModule();
        Require(module != null, "DoT module attached for targets");
        LacerationEffectPlayer lacerationPlayer = _test.LacerationPlayer;
        Require(lacerationPlayer != null, "controller found LacerationEffectPlayer");
        Require(lacerationPlayer.PlayingCount == 0, "E-6 idle before target DoT");
        int poolSize = lacerationPlayer.InstanceCount;

        WeaponModuleTestTarget target = _test.Targets.First(t => t != null && !t.IsObstacle);
        target.ResetTarget();
        ApplySwordHit(module, target);
        Require(target.IsDamageOverTimeActive, "enemy target accepts DoT");
        RequireNear(target.DamageOverTimeRemaining, 12f, 0.05f, "target remaining duration");
        Require(lacerationPlayer.PlayingCount == 1, "E-6 plays on target DoT");

        float hpBefore = target.Hp;
        yield return WaitSeconds(1.55f);
        Require(target.DamageOverTimeTickCount == 1, "target first Tick");
        RequireNear(hpBefore - target.Hp, Mathf.Min(5f, hpBefore), 0.01f, "target Tick damage");
        Require(target.HitCount == 0, "DoT Tick is not counted as a weapon hit");
        Require(lacerationPlayer.PlayingCount == 0, "E-6 stops after target DoT");
        Require(lacerationPlayer.InstanceCount == poolSize, "E-6 pool does not grow on targets");

        target.ResetTarget();
        Require(!target.IsDamageOverTimeActive && target.DamageOverTimeTickCount == 0, "ResetTarget clears DoT");
        Record("target DoT " + target.Snapshot());
        yield return NextFrame();
    }

    /// <summary>
    /// 確率と斬撃置き換えの判定。斬撃エフェクトの問い合わせ（ReplacesSlashEffect）と同じ命中の OnHit が
    /// 同じ抽選結果を使うこと、成功率が設定値に沿うこと、付与されない相手では置き換えないことを見る。
    /// </summary>
    private static IEnumerator VerifyActivationChance()
    {
        WeaponModuleTestTarget target = _test.Targets.First(t => t != null && !t.IsObstacle);
        WeaponModuleTestTarget obstacle = _test.Targets.First(t => t != null && t.IsObstacle);

        DoTModule module = ForceActivationChance(0f);
        target.ResetTarget();
        Require(!module.ReplacesSlashEffect(target), "chance 0 never replaces slash");
        ApplySwordHit(module, target);
        Require(target.DamageOverTimeApplyCount == 0, "chance 0 never applies DoT");

        module = ForceActivationChance(1f);
        Require(!module.ReplacesSlashEffect(obstacle), "obstacle never replaces slash");
        Require(module.ReplacesSlashEffect(target), "chance 1 replaces slash on enemy target");
        ApplySwordHit(module, target);
        Require(target.DamageOverTimeApplyCount == 1, "chance 1 applies DoT");

        const int trials = 400;
        module = ForceActivationChance(0.3f);
        UnityEngine.Random.InitState(16502);
        int replaced = 0;
        int mismatched = 0;
        for (int i = 0; i < trials; i++)
        {
            int before = target.DamageOverTimeApplyCount;
            bool replaces = module.ReplacesSlashEffect(target);
            ApplySwordHit(module, target);
            bool applied = target.DamageOverTimeApplyCount > before;
            if (replaces)
                replaced++;
            if (replaces != applied)
                mismatched++;
        }

        Require(mismatched == 0, $"slash replacement matches DoT result ({mismatched} mismatches)");
        float rate = replaced / (float)trials;
        Require(rate > 0.22f && rate < 0.38f, $"chance 0.3 success rate {rate:0.###}");
        Record($"activation chance=0.3 trials={trials} success={replaced} rate={rate:0.###} mismatched={mismatched}");

        target.ResetTarget();
        yield return WaitSeconds(1.55f);
        Require(_test.LacerationPlayer.PlayingCount == 0, "E-6 idle after chance trials");
        ForceActivationChance(1f);
    }

    private static IEnumerator VerifyDeathAndDestruction()
    {
        DoTModule module = DoTModule();
        Require(module != null, "DoT module attached for death");
        EnemyHealth enemy = SpawnRuntimeEnemy(5f);
        yield return NextFrame();
        ApplySwordHit(module, enemy);
        yield return WaitSeconds(1.6f);
        Require(enemy.CurrentHp <= 0f, "DoT can kill enemy");
        Require(!enemy.IsDamageOverTimeActive, "death stops DoT");
        CleanupRuntimeEnemy();
        yield return NextFrame();

        enemy = SpawnRuntimeEnemy(1000f);
        yield return NextFrame();
        ApplySwordHit(module, enemy);
        Object.Destroy(enemy.gameObject);
        yield return NextFrame();
        Require(_runtimeEnemyObject == null, "destroyed target is released");
        CleanupRuntimeEnemy();
        yield return NextFrame();
    }

    private static IEnumerator VerifyUpgradeLifecycle()
    {
        Require(_test.Sword.Modules.Count == 1, "one DoT module after first upgrade");
        _test.ApplyUpgrade();
        Require(_test.Sword.Modules.Count == 1, "same UpgradeData does not duplicate module");

        _test.Sword.gameObject.SetActive(false);
        yield return NextFrame();
        _test.Sword.gameObject.SetActive(true);
        yield return NextFrame();
        Require(_test.Sword.Modules.Count == 1, "disable and re-enable keeps one module");

        HpSystem hpSystem = Object.FindAnyObjectByType<HpSystem>();
        Require(hpSystem != null, "HpSystem");
        hpSystem.SetHpForSandbox(1f);
        hpSystem.ApplyDamage(1f);
        yield return NextFrame();
        Require(GameManager.Instance.Phase == GamePhase.GameOver, "GameOver transition");
        GameManager.Instance.RequestReturnToTitle();
        yield return NextFrame();
        Require(GameManager.Instance.Phase == GamePhase.Title, "Title transition");
        Require(_test.Sword.Modules.Count == 0, "Title clears modules");
        GameManager.Instance.RequestStartGame();
        yield return NextFrame();
        _test.ApplyUpgrade();
        Require(_test.Sword.Modules.Count == 1, "module reattaches after session restart");
    }

    private static int[] _slashPlays;
    private static int[] _slashReplaced;

    private static int TargetIndex(IDamageable target)
    {
        for (int i = 0; i < _test.Targets.Length; i++)
        {
            if (ReferenceEquals(_test.Targets[i], target))
                return i;
        }

        return -1;
    }

    private static void CountSlash(SwordHit hit, int[] counts)
    {
        int index = TargetIndex(hit.Target);
        if (counts != null && index >= 0)
            counts[index]++;
    }

    private static void OnSlashPlayed(SwordHit hit, NormalSlashEffect effect) => CountSlash(hit, _slashPlays);
    private static void OnEnhancedSlashPlayed(SwordHit hit, EnhancedSlashEffect effect) => CountSlash(hit, _slashPlays);
    private static void OnSlashReplaced(SwordHit hit) => CountSlash(hit, _slashReplaced);

    private static IEnumerator PlaySegment(RecordingSegment segment, List<string> table)
    {
        _test.ResetTargets();
        _slashPlays = new int[_test.Targets.Length];
        _slashReplaced = new int[_test.Targets.Length];
        _player.PlaySegment(segment.Kind, segment.Index);
        int frames = 0;
        while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
        {
            yield return NextFrame();
            Require(++frames < _player.SampleRate * 20, segment.Label + " timeout");
        }

        int[] hits = _test.HitCounts();
        Expect(segment, hits);
        int[] dotApplies = _test.Targets.Select(t => t != null ? t.DamageOverTimeApplyCount : 0).ToArray();
        Require(_test.Targets.Where(t => t != null && t.IsObstacle).All(t => t.DamageOverTimeApplyCount == 0),
            segment.Label + " obstacle never receives DoT");
        Require(_slashReplaced.SequenceEqual(dotApplies), segment.Label + " slash is replaced exactly when DoT is applied");
        table.Add($"{segment.Label} hits={string.Join(",", hits)} dot={string.Join(",", dotApplies)} " +
                  $"e1={string.Join(",", _slashPlays)} e6replace={string.Join(",", _slashReplaced)}");
    }

    private static int SumField(string line, string key)
    {
        string value = line.Substring(line.IndexOf(key, StringComparison.Ordinal) + key.Length).Split(' ')[0];
        return value.Split(',').Sum(int.Parse);
    }

    private static IEnumerator Verify()
    {
        Require(GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage, "InStage");
        Vector3 rigPosition = _player.ReferenceFrame.position;
        ApplyModule();
        yield return NextFrame();
        // 直接 OnHit を呼ぶ寿命・再付与・撃破の検証は、付与される前提で確率を1に固定する。
        ForceActivationChance(1f);
        yield return VerifyDotTickLifecycle();
        yield return VerifyReapplyAndFilters();
        yield return VerifyTargetDamageOverTime();
        yield return VerifyActivationChance();
        yield return VerifyDeathAndDestruction();
        yield return VerifyUpgradeLifecycle();

        var segments = _player.TriggerSegments.Concat(_player.SwingSegments).ToList();
        Require(segments.Count > 0, "segments");
        SwordSlashEffectPlayer slashPlayer = _test.EffectPlayer;
        Require(slashPlayer != null, "SwordSlashEffectPlayer present");
        slashPlayer.EffectPlayed += OnSlashPlayed;
        slashPlayer.EnhancedEffectPlayed += OnEnhancedSlashPlayed;
        slashPlayer.EffectReplaced += OnSlashReplaced;

        // 0..Passes-1 周目は必ず成功（E-1→E-6 置き換え）、最終周は必ず失敗（E-1 のまま）で同じ録画を流す。
        var passes = new List<List<string>>();
        int sceneObjects = -1;
        for (int pass = 0; pass <= Passes; pass++)
        {
            ForceActivationChance(pass < Passes ? 1f : 0f);
            var table = new List<string>();
            foreach (RecordingSegment segment in segments)
                yield return PlaySegment(segment, table);

            _player.Release();
            yield return NextFrame();
            int objects = SwordSandboxUtility.CountSceneObjects();
            if (sceneObjects < 0)
                sceneObjects = objects;
            Require(objects == sceneObjects, $"scene objects pass {pass}: {objects} != {sceneObjects}");
            passes.Add(table);
            foreach (string line in table)
                Record($"pass{pass} {line}");
        }

        slashPlayer.EffectPlayed -= OnSlashPlayed;
        slashPlayer.EnhancedEffectPlayed -= OnEnhancedSlashPlayed;
        slashPlayer.EffectReplaced -= OnSlashReplaced;

        for (int i = 0; i < segments.Count; i++)
            Require(passes[0][i] == passes[Passes - 1][i], "deterministic " + segments[i].Label);

        int total = passes[0].Sum(line => SumField(line, "hits="));
        Require(total > 0, "sword reaches targets at least once");
        int dotTotal = passes[0].Sum(line => SumField(line, "dot="));
        Require(dotTotal > 0, "sword swings apply DoT to targets");
        Require(passes[0].Sum(line => SumField(line, "e6replace=")) == dotTotal, "success replaces every lacerated slash");

        List<string> failPass = passes[Passes];
        Require(failPass.Sum(line => SumField(line, "hits=")) == total, "failure pass reaches the same hits");
        Require(failPass.Sum(line => SumField(line, "dot=")) == 0, "failure pass applies no DoT");
        Require(failPass.Sum(line => SumField(line, "e6replace=")) == 0, "failure pass never replaces slash");
        Require(failPass.Sum(line => SumField(line, "e1=")) > passes[0].Sum(line => SumField(line, "e1=")),
            "failure pass keeps E-1 where success replaced it");
        Require(Vector3.Distance(rigPosition, _player.ReferenceFrame.position) < 0.001f, "player rig stayed still");
        File.WriteAllLines(Path.Combine(_outputDirectory, "segment-hits.txt"), passes[0]);
        Record("summary " + _test.Snapshot());

        // 見た目の証跡。Editor の update 1回で複数フレーム進むことがあるため、撮影は再生側のフレーム通知で行う。
        int playingFrames = 0;
        string capturePath = Path.Combine(_outputDirectory, "sword-module-template.png");
        void Capture(ControllerRecordingPlayer player)
        {
            if (player.State == ControllerRecordingPlayer.PlaybackState.Playing && ++playingFrames == 40)
                ScreenCapture.CaptureScreenshot(capturePath);
        }

        _player.FrameApplied += Capture;
        try
        {
            _player.PlaySegment(RecordingSegmentKind.TriggerHold, 0);
            while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
                yield return NextFrame();
        }
        finally
        {
            _player.FrameApplied -= Capture;
        }

        Require(playingFrames >= 40, "capture frames " + playingFrames);
    }
}

