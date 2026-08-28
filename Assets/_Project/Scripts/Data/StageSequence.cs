using System.Collections.Concurrent;
using UnityEngine;

[CreateAssetMenu(fileName = "StageChunk", menuName = "Scriptable Game/StageChunk")]
public class StageSequence : ScriptableObject
{
    [SerializeField]
    private StageChunk[] _order;

    public virtual StageChunk GetChunkAt(int index) =>
        (index < _order.Length && index >= 0) ? _order[index] : null;

    public virtual bool IsFinal(int index) => index == _order.Length - 1;
}
