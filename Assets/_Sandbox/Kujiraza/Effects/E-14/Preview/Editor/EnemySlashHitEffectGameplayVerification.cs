using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// E-14専用の剣ヒット検証。既存の#150検証対象を変更せず、実行中だけ敵扱いにして
/// SwordHitEffectPlayer の発動を確認する。
/// </summary>
public static class EnemySlashHitEffectGameplayVerification
{
    private static readonly string Output = Path.Combine(
        Path.GetTempPath(), "EnemySlashHitEffectGameplayVerification");

    private static SwordHitEffectPlayer _effectPlayer;
    private static WeaponModuleTestTarget _target;
    private static FieldInfo _buildsComboField;
    private static bool _originalBuildsCombo;
    private static int _effectPlayCount;
    private static bool _running;

    [MenuItem("Tools/Weapon Modules/Verify E-14 Sword Hit Effect (Play Mode)")]
    public static void RunFromMenu()
    {
        if (!Application.isPlaying)
            throw new InvalidOperationException("Open SwordSlashEffectGameplayTest and enter Play Mode first.");

        if (_running)
            return;

        _effectPlayer = UnityEngine.Object.FindFirstObjectByType<SwordHitEffectPlayer>();
        _target = UnityEngine.Object.FindFirstObjectByType<WeaponModuleTestTarget>();
        if (_effectPlayer == null || _target == null)
            throw new InvalidOperationException("SwordHitEffectPlayer or WeaponModuleTestTarget was not found.");

        _buildsComboField = typeof(WeaponModuleTestTarget).GetField(
            "_buildsCombo", BindingFlags.Instance | BindingFlags.NonPublic);
        if (_buildsComboField == null)
            throw new MissingFieldException(typeof(WeaponModuleTestTarget).FullName, "_buildsCombo");

        _originalBuildsCombo = (bool)_buildsComboField.GetValue(_target);
        _buildsComboField.SetValue(_target, true);
        _effectPlayCount = 0;
        _effectPlayer.EffectPlayed += HandleEffectPlayed;
        _running = true;

        Directory.CreateDirectory(Output);
        SwordSlashEffectVerification.Run(Output);
        EditorApplication.update += Poll;
    }

    private static void Poll()
    {
        string result = SwordSlashEffectVerification.Result;
        if (result != "PASS" && !result.StartsWith("FAIL", StringComparison.Ordinal))
            return;

        EditorApplication.update -= Poll;
        if (_effectPlayer != null)
            _effectPlayer.EffectPlayed -= HandleEffectPlayed;
        if (_buildsComboField != null && _target != null)
            _buildsComboField.SetValue(_target, _originalBuildsCombo);

        File.WriteAllText(
            Path.Combine(Output, "verification.txt"),
            "result=" + result + Environment.NewLine
            + "e14EffectPlays=" + _effectPlayCount + Environment.NewLine
            + "target=" + _target.name + Environment.NewLine);

        Debug.Log(
            "[EnemySlashHitEffectGameplayVerification] " + result
            + " e14EffectPlays=" + _effectPlayCount
            + " output=" + Output);
        _effectPlayer = null;
        _target = null;
        _buildsComboField = null;
        _running = false;
    }

    private static void HandleEffectPlayed(SwordHit hit, EnemySlashHitEffect effect)
    {
        _effectPlayCount++;
    }
}
