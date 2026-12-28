using UnityEngine;

namespace Game.Scenes
{
    // A base-World host outlives both scenes; no scene-owned coroutine is needed.
    [DefaultExecutionOrder(10000)]
    public sealed class GameSessionWorldCleanup : MonoBehaviour
    {
        private void LateUpdate() => GameSessionWorld.FinishPendingDisposal();
    }
}
