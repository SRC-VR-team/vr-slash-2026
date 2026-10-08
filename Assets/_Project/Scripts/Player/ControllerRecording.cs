using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 剣モジュールのテスト用に録画した、1フレーム分のコントローラー状態（#205）。
/// 右手コントローラーの位置・回転と、各トリガー/グリップの押下状態を持つ。
/// </summary>
[Serializable]
public struct ControllerFrameSample
{
    /// <summary>録画開始からの経過秒（サンプルレートに基づく理論値）。</summary>
    public float timeSeconds;

    /// <summary>右手コントローラーのワールド位置。</summary>
    public Vector3 rightPosition;

    /// <summary>右手コントローラーのワールド回転。</summary>
    public Quaternion rightRotation;

    /// <summary>左トリガー（銃の発射、#204以前からの既存入力）。</summary>
    public bool fireHeld;

    /// <summary>左グリップ。</summary>
    public bool gripHeld;

    /// <summary>右トリガー（剣のため攻撃など、#204で追加）。</summary>
    public bool rightTriggerHeld;
}

/// <summary>
/// 録画1本分のデータ（#205）。<see cref="ControllerMotionRecorder"/>がこれを作り、
/// JsonUtility.ToJson でそのままJSON出力する。
/// </summary>
[Serializable]
public sealed class ControllerRecording
{
    /// <summary>録画時のサンプルレート（Hz）。60または30を想定。</summary>
    public int sampleRateHz;

    public List<ControllerFrameSample> samples = new List<ControllerFrameSample>();
}
