using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>1プレイ（Title から最終ステージクリアまで）の結果。</summary>
[Serializable]
public sealed class RunRecord
{
    public string recordedAtUtc;
    public bool cleared;
    public int score;
    public int kills;
    public string[] modules;
}

[Serializable]
public sealed class RunRecordFile
{
    public List<RunRecord> records = new List<RunRecord>();
}

/// <summary>
/// 最終ステージクリア時点のプレイ結果を保存し、直近の1件を読み取り専用で公開する（#191）。
/// 保存先は persistentDataPath のJSON（Git管理外）。並べ替えは表示側（#193）の仕事。
/// スナップショットは Cleared へ入った瞬間に取る。リセットはその後（Title へ戻るとき）に走る。
/// </summary>
public sealed class RunRecordStore : MonoBehaviour, IGameStateResettable
{
    private const string FileName = "scoreboard.json";

    public RunRecord LastRun { get; private set; }

    private static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    private void OnEnable()
    {
        PhaseManager.OnPhaseChanged += HandlePhaseChanged;
        Debug.Log($"[RunRecordStore][DIAG] subscribed. path={FilePath}");
    }

    private void OnDisable()
    {
        PhaseManager.OnPhaseChanged -= HandlePhaseChanged;
    }

    /// <summary>ステージ単位では消さない。直近の結果はタイトルへ戻るまで残す。</summary>
    public void ResetStage() { }

    public void ResetSession()
    {
        LastRun = null;
    }

    /// <summary>保存済みの全プレイ。読めないときは空（表示側は何も描かない）。</summary>
    public static IReadOnlyList<RunRecord> ReadAll()
    {
        RunRecordFile file = Load();
        return file != null ? file.records : new List<RunRecord>();
    }

    private void HandlePhaseChanged(GamePhase prev, GamePhase next)
    {
        if (next == GamePhase.Cleared)
        {
            Record(cleared: true);
        }
        else if (next == GamePhase.GameOver)
        {
            Record(cleared: false);
        }
    }

    private void Record(bool cleared)
    {
        Debug.Log(
            $"[RunRecordStore][DIAG] Record cleared={cleared} gm={(GameManager.Instance != null)}"
        );
        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        var modules = new List<string>();
        foreach (UpgradeData upgrade in gm.AppliedUpgrades)
        {
            if (upgrade != null)
            {
                modules.Add(upgrade.displayName);
            }
        }

        LastRun = new RunRecord
        {
            recordedAtUtc = DateTime.UtcNow.ToString("o"),
            cleared = cleared,
            score = gm.Score,
            kills = gm.SessionDefeatedCount,
            modules = modules.ToArray(),
        };

        // 既存ファイルが読めないときは上書きせず、警告だけ出す（過去の記録を消さないため）。
        RunRecordFile file = Load();
        if (file == null)
        {
            Debug.LogWarning($"[RunRecordStore] {FilePath} が読めないため保存をスキップしました。");
            return;
        }

        file.records.Add(LastRun);
        File.WriteAllText(FilePath, JsonUtility.ToJson(file, prettyPrint: true));
    }

    /// <summary>ファイルが無ければ空、読めなければ null を返す。</summary>
    private static RunRecordFile Load()
    {
        if (!File.Exists(FilePath))
        {
            return new RunRecordFile();
        }

        try
        {
            return JsonUtility.FromJson<RunRecordFile>(File.ReadAllText(FilePath))
                ?? new RunRecordFile();
        }
        catch (Exception e)
        {
            Debug.LogError($"[RunRecordStore] 読み込み失敗: {e.Message}");
            return null;
        }
    }
}
