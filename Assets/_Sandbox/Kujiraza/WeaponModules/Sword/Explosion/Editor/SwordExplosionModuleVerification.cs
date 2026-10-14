using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
public static class SwordExplosionModuleVerification
{
    private const int Passes = 2;

    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Evidence = new List<string>();
    private static SwordExplosionGameplayTestController _test;
    private static ControllerRecordingPlayer _player;
    private static string _outputDirectory;
    private static float _previousCaptureDeltaTime;
    private static bool _previousRunInBackground;
    private static float _lastBurstTime = float.NegativeInfinity;
    private static int _lastBurstFrame = -1;
    private static bool _sawBurst;
    private static bool _sawCooldownHit;
    private static bool _sawSplash;
    private static SwordExplosionEffectPlayer _explosionPlayer;
    private static GunExplosionEffect _explosionInstance;
    private static int _explosionCount;
    private static bool _explosionPlaybackValid;
    private static bool _capturedExplosion;
    public static string Result { get; private set; } = "Not run";

    [MenuItem("Tools/Weapon Modules/Verify Sword Explosion Module (Play Mode)")]
    public static void Run() => Run(Path.Combine(Path.GetTempPath(), "SwordExplosionModuleVerification"));

    public static void Run(string outputDirectory)
    {
        if (!EditorApplication.isPlaying || Steps.Count != 0)
            throw new InvalidOperationException("Open the sword module gameplay test scene and enter Play Mode first.");
        _test = Object.FindAnyObjectByType<SwordExplosionGameplayTestController>();
        if (_test == null || _test.Player == null)
            throw new InvalidOperationException("Sword module gameplay test is not loaded.");
        _player = _test.Player;
        _explosionPlayer = Object.FindAnyObjectByType<SwordExplosionEffectPlayer>();
        Require(_explosionPlayer != null && _explosionPlayer.CurrentEffect != null, "explosion effect player is wired");
        _explosionInstance = _explosionPlayer.CurrentEffect;
        _explosionCount = 0;
        _explosionPlaybackValid = true;
        _capturedExplosion = false;
        SwordExplosionModule.Exploded += OnExploded;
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
        SwordExplosionModule.Exploded -= OnExploded;
        Result = result;
        Evidence.Add(result);
        File.WriteAllLines(Path.Combine(_outputDirectory, "verification.txt"), Evidence);
        Debug.Log("[SwordExplosionVerification] " + result);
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
        Debug.Log("[SwordExplosionVerification] " + line);
    }

    private static void OnExploded(Vector3 point, float radius)
    {
        _explosionCount++;
        _explosionPlaybackValid &= _explosionPlayer != null &&
            _explosionPlayer.CurrentEffect == _explosionInstance &&
            _explosionInstance != null &&
            _explosionInstance.IsPlaying &&
            Mathf.Approximately(_explosionInstance.PlaybackRadius, radius) &&
            Vector3.Distance(_explosionInstance.transform.position, point) < 0.001f;
        if (!_capturedExplosion)
        {
            _capturedExplosion = true;
            ScreenCapture.CaptureScreenshot(Path.Combine(_outputDirectory, "sword-explosion-gameplay.png"));
        }
    }

    // ───────── モジュールごとに書き換える所 ─────────

    /// <summary>検証対象のモジュールを装着する。例: _test.ApplyUpgrade()（シーンの _upgrade を設定しておく）。</summary>
    private static void ApplyModule()
    {
        UpgradeData revenge = AssetDatabase.LoadAssetAtPath<UpgradeData>("Assets/_Project/Data/Upgrades/Revenge.asset");
        HpSystem hp = Object.FindAnyObjectByType<HpSystem>();
        Require(revenge != null && hp != null, "Revenge upgrade and HP system");
        hp.SetHpForSandbox(hp.MaxHp * 0.2f);
        GameManager.Instance.RequestUpgrade(revenge);
        _test.ApplyUpgrade();
        _test.ApplyUpgrade();
        WeaponModuleHost host = _test.Sword.GetComponent<WeaponModuleHost>();
        Require(host != null, "sword module host");
        int moduleCount = 0;
        foreach (IWeaponModule module in host.Modules)
        {
            if (module is SwordExplosionModule)
                moduleCount++;
        }
        Require(moduleCount == 1, "reacquiring upgrade keeps one module instance");
    }

    /// <summary>
    /// 区間ごとの期待値。hits は標的ごとの命中数。満たさなければ Require で落とす。
    /// 例: ため斬撃なら TriggerHold 区間だけ追加ダメージ、Swing 区間は通常ダメージ、など。
    /// </summary>
    private static void Expect(RecordingSegment segment, int[] hits)
    {
        bool directBurstInSegment = false;
        for (int i = 0; i < hits.Length; i++)
        {
            WeaponModuleTestTarget target = _test.Targets[i];
            if (target == null || !target.HasLastDamage)
            {
                continue;
            }

            float damage = target.LastDamage.Amount;
            Require(
                Mathf.Approximately(damage, 15f) ||
                Mathf.Approximately(damage, 60f) ||
                Mathf.Approximately(damage, 180f),
                segment.Label + " allowed damage " + damage);
            Require(hits[i] <= 2, segment.Label + " target damaged at most once directly and once by blast");

            if (Mathf.Approximately(damage, 60f))
            {
                Require(target.LastDamage.Type == DamageType.Explosion, segment.Label + " splash damage does not use sword cut type");
                _sawSplash = true;
            }
            else if (Mathf.Approximately(damage, 180f))
            {
                directBurstInSegment = true;
            }
            else if (Mathf.Approximately(damage, 15f) &&
                     Time.time - _lastBurstTime < 3f)
            {
                _sawCooldownHit = true;
            }
        }

        if (hits.Sum() == 0)
        {
            foreach (WeaponModuleTestTarget target in _test.Targets)
            {
                Require(target == null || !target.HasLastDamage, segment.Label + " miss does not cause damage");
            }
        }

        if (directBurstInSegment && _lastBurstFrame != Time.frameCount)
        {
            Require(
                Time.time - _lastBurstTime >= 2.9f,
                segment.Label + " cooldown prevents repeated bursts");
            _lastBurstTime = Time.time;
            _lastBurstFrame = Time.frameCount;
            _sawBurst = true;
        }
    }

    // ─────────────────────────────────────

    private static IEnumerator PlaySegment(RecordingSegment segment, List<string> table)
    {
        _test.ResetTargets();
        int explosionsBefore = _explosionCount;
        _player.PlaySegment(segment.Kind, segment.Index);
        int frames = 0;
        while (_player.State != ControllerRecordingPlayer.PlaybackState.Holding)
        {
            yield return NextFrame();
            Require(++frames < _player.SampleRate * 20, segment.Label + " timeout");
        }

        int[] hits = _test.HitCounts();
        Expect(segment, hits);
        if (hits.Sum() == 0)
            Require(_explosionCount == explosionsBefore, segment.Label + " miss does not play explosion effect");
        table.Add($"{segment.Label} hits={string.Join(",", hits)}");
    }

    private static IEnumerator Verify()
    {
        Require(GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage, "InStage");
        Vector3 rigPosition = _player.ReferenceFrame.position;
        _lastBurstTime = float.NegativeInfinity;
        _lastBurstFrame = -1;
        _sawBurst = false;
        _sawCooldownHit = false;
        _sawSplash = false;
        Require(_explosionPlayer.CurrentEffect == _explosionInstance, "one reusable explosion effect instance");
        GameObject modulePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/Module/SwordExplosionModule.prefab");
        Require(modulePrefab != null && !modulePrefab.transform.Find("ExplosionCore").gameObject.activeSelf, "temporary red module part is hidden");
        ApplyModule();
        yield return NextFrame();

        var segments = _player.TriggerSegments.Concat(_player.SwingSegments).ToList();
        Require(segments.Count > 0, "segments");
        var passes = new List<List<string>>();
        int sceneObjects = -1;
        for (int pass = 0; pass < Passes; pass++)
        {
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

        for (int i = 0; i < segments.Count; i++)
            Require(passes[0][i] == passes[Passes - 1][i], "deterministic " + segments[i].Label);

        int total = passes[0].Sum(line => line.Split('=')[1].Split(',').Sum(int.Parse));
        Require(total > 0, "sword reaches targets at least once");
        Require(_sawBurst, "low HP direct hit receives 120 x 1.5 damage");
        Require(_sawSplash, "low HP nearby target receives 40 x 1.5 damage");
        Require(_sawCooldownHit, "cooldown hit keeps normal or subsequent burst resumes after cooldown");
        Require(_explosionCount > 0 && _explosionPlaybackValid, "explosion effect plays at the burst point with the gameplay radius");
        Require(_explosionPlayer.CurrentEffect == _explosionInstance, "explosion effect instance is reused");
        Require(Vector3.Distance(rigPosition, _player.ReferenceFrame.position) < 0.001f, "player rig stayed still");
        File.WriteAllLines(Path.Combine(_outputDirectory, "segment-hits.txt"), passes[0]);
        Record("summary " + _test.Snapshot());

    }
}
