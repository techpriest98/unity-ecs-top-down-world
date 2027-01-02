using System;
using Game.World.Generation;
using Unity.Entities;
using UnityEngine;
using UnityEngine.SceneManagement;
using EcsWorld = Unity.Entities.World;

namespace Game.Scenes
{
    // Own only worlds created here. Unity owns the bottom/default world.
    public static class GameSessionWorld
    {
        private static EcsWorld baseWorld;
        private static EcsWorld session;
        private static EcsWorld pendingDisposal;
        private static bool loading;
        private static GameSessionWorldCleanup cleanup;
        private static ComponentSystemGroup[] baseGroups;
        private static bool[] baseGroupStates;

        // MonoBehaviour callbacks may execute in the base scene's world scope.
        // Gameplay consumers must resolve the owned session explicitly.
        public static EcsWorld ActiveWorld => session != null && session.IsCreated
            ? session : EcsWorld.DefaultGameObjectInjectionWorld;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            baseWorld = session = pendingDisposal = null;
            cleanup = null;
            loading = false;
            baseGroups = null;
            baseGroupStates = null;
        }

        private static void EnsureHost()
        {
            if (baseWorld == null || !baseWorld.IsCreated)
                baseWorld = EcsWorld.DefaultGameObjectInjectionWorld;
            if (baseWorld == null || !baseWorld.IsCreated)
                throw new InvalidOperationException("Unity's base World is not initialized.");
            if (cleanup != null) return;
            using (new EcsWorld.ActiveWorldScope(baseWorld))
            {
                var host = new GameObject("Game session lifecycle");
                cleanup = host.AddComponent<GameSessionWorldCleanup>();
                UnityEngine.Object.DontDestroyOnLoad(host);
            }
        }

        private static void ValidateScene(string sceneName)
        {
            if (string.IsNullOrWhiteSpace(sceneName) || !Application.CanStreamedLevelBeLoaded(sceneName))
                throw new InvalidOperationException($"Scene '{sceneName}' is missing from the build scene list.");
            if (loading || pendingDisposal != null)
                throw new InvalidOperationException("A scene transition is already finishing. Please retry.");
        }

        public static AsyncOperation LoadGameScene(string sceneName)
        {
            ValidateScene(sceneName);
            EnsureHost();
            if (session != null && session.IsCreated)
                throw new InvalidOperationException("An existing game session must be closed before loading another.");
            var created = new EcsWorld("Game Session", WorldFlags.Game);
            loading = true;
            try
            {
                SuspendBaseGroups();
                AsyncOperation operation;
                // The scene loader captures this world's context for the new scene.
                // Do not leave a manual world push alive across async callbacks.
                using (new EcsWorld.ActiveWorldScope(created))
                {
                    DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(created,
                        DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default));
                    ScriptBehaviourUpdateOrder.AppendWorldToCurrentPlayerLoop(created);
                    session = created;
                    operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single)
                        ?? throw new InvalidOperationException("Scene loading did not start.");
                }
                operation.completed += _ => loading = false;
                return operation;
            }
            catch
            {
                loading = false;
                pendingDisposal = created;
                throw;
            }
        }

        // Intro and gameplay belong to the same session. Direct editor playback
        // of Intro has no session yet, so bootstrap one in that case.
        public static AsyncOperation ContinueFromIntro(string sceneName)
        {
            if (session == null || !session.IsCreated)
                return LoadGameScene(sceneName);

            ValidateScene(sceneName);
            loading = true;
            try
            {
                AsyncOperation operation;
                using (new EcsWorld.ActiveWorldScope(session))
                    operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single)
                        ?? throw new InvalidOperationException("Scene loading did not start.");
                operation.completed += _ => loading = false;
                return operation;
            }
            catch { loading = false; throw; }
        }

        public static AsyncOperation LoadMainMenu(string sceneName)
        {
            ValidateScene(sceneName);
            EnsureHost();
            var leaving = session;
            loading = true;
            try
            {
                AsyncOperation operation;
                // Menu GameObjects must belong to the persistent base World,
                // not the gameplay World which will be disposed afterwards.
                using (new EcsWorld.ActiveWorldScope(baseWorld))
                    operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single)
                        ?? throw new InvalidOperationException("Scene loading did not start.");
                operation.completed += _ =>
                {
                    WorldLaunchRequest.Reset();
                    pendingDisposal = leaving;
                    loading = false;
                };
                return operation;
            }
            catch { loading = false; throw; }
        }

        internal static void FinishPendingDisposal()
        {
            var old = pendingDisposal;
            if (old == null) return;
            // Persistent host runs in the base World, after scene completion.
            // Never pop scopes owned by Unity or dispose the engine's base World.
            if (old == baseWorld || EcsWorld.PeekWorldStack() == old) return;
            pendingDisposal = null;
            try
            {
                if (old.IsCreated)
                {
                    ScriptBehaviourUpdateOrder.RemoveWorldFromCurrentPlayerLoop(old);
                    old.EntityManager.CompleteAllTrackedJobs();
                    old.Dispose();
                }
                if (session == old) session = null;
                RestoreBaseGroups();
            }
            catch (Exception exception) { Debug.LogException(exception); }
        }

        private static void SuspendBaseGroups()
        {
            // ResolveSceneReferenceSystem caches its SceneSystem handle for the
            // lifetime of the World. Keep both alive. SubScene registers requests
            // in all worlds, then removes them on unload before the menu resumes.
            baseGroups = new ComponentSystemGroup[]
            {
                baseWorld.GetExistingSystemManaged<InitializationSystemGroup>(),
                baseWorld.GetExistingSystemManaged<SimulationSystemGroup>(),
                baseWorld.GetExistingSystemManaged<PresentationSystemGroup>()
            };
            baseGroupStates = new bool[baseGroups.Length];
            for (int i = 0; i < baseGroups.Length; i++)
            {
                if (baseGroups[i] == null) continue;
                baseGroupStates[i] = baseGroups[i].Enabled;
                baseGroups[i].Enabled = false;
            }
        }

        private static void RestoreBaseGroups()
        {
            if (baseWorld != null && baseWorld.IsCreated && baseGroups != null)
                for (int i = 0; i < baseGroups.Length; i++)
                    if (baseGroups[i] != null) baseGroups[i].Enabled = baseGroupStates[i];
            baseGroups = null;
            baseGroupStates = null;
        }
    }
}
