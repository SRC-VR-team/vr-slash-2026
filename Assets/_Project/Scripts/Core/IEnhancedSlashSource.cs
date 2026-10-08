/// <summary>剣の斬撃見た目を強化版へ切り替えるモジュールの読み取り口。</summary>
public interface IEnhancedSlashSource
{
    /// <summary>次に命中する斬撃をE-2として再生するか。</summary>
    bool UsesEnhancedSlash { get; }
}
