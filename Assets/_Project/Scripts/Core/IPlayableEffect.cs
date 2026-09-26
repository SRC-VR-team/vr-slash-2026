/// <summary>再生と停止を共通化した武器エフェクトの実行時契約。</summary>
public interface IPlayableEffect
{
    bool IsPlaying { get; }
    void Play();
    void Stop();
}
