$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$source=Get-Content (Join-Path $root 'Scripts/Scenes/GameSessionWorld.cs') -Raw
$adapter=@'
using System.Collections.Generic;
namespace UnityEngine {
 public enum RuntimeInitializeLoadType {SubsystemRegistration}
 public class RuntimeInitializeOnLoadMethodAttribute:Attribute {public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t){}}
 public class Object {public static void DontDestroyOnLoad(object o){}}
 public class GameObject {public GameObject(string name){} public T AddComponent<T>() where T:new()=>new T();}
 public static class Application {public static bool CanStreamedLevelBeLoaded(string name)=>name!="Missing";}
 public static class Debug {public static void LogException(Exception e){throw new Exception("Unexpected lifecycle failure",e);}}
 public class AsyncOperation {public event Action<AsyncOperation> completed;public void Complete()=>completed?.Invoke(this);}
}
namespace UnityEngine.SceneManagement {
 public enum LoadSceneMode {Single}
 public static class SceneManager {
  public static Unity.Entities.World LoadedInto;public static bool FailNext;
  public static UnityEngine.AsyncOperation LoadSceneAsync(string name,LoadSceneMode mode){LoadedInto=Unity.Entities.World.DefaultGameObjectInjectionWorld;if(FailNext){FailNext=false;return null;}return new UnityEngine.AsyncOperation();}
 }
}
namespace Unity.Entities {
 public struct SystemHandle {public int Value;}
 public enum WorldFlags {Game}
 public enum WorldSystemFilterFlags {Default}
 public class ComponentSystemGroup {public bool Enabled=true;}
 public class InitializationSystemGroup:ComponentSystemGroup {}
 public class SimulationSystemGroup:ComponentSystemGroup {}
 public class PresentationSystemGroup:ComponentSystemGroup {}
 public class EntityManager {public void CompleteAllTrackedJobs(){}}
 public class World {
  public static World Base;public static List<World> Stack=new List<World>();public bool IsCreated=true;public bool InLoop;public bool HasSceneLoader=true;
  public EntityManager EntityManager=new EntityManager();private Dictionary<Type,object> groups=new Dictionary<Type,object>();
  public World(string name,WorldFlags flags=WorldFlags.Game){}
  public static World DefaultGameObjectInjectionWorld=>PeekWorldStack()??Base;
  public static World PeekWorldStack()=>Stack.Count==0?Base:Stack[Stack.Count-1];
  public T GetExistingSystemManaged<T>() where T:class,new(){if(!groups.ContainsKey(typeof(T)))groups.Add(typeof(T),new T());return groups[typeof(T)] as T;}
  public SystemHandle GetExistingSystem<T>()=>new SystemHandle{Value=HasSceneLoader?1:0};
  public void DestroySystem(SystemHandle handle){HasSceneLoader=false;}
  public void Dispose(){if(this==Base||Stack.Contains(this))throw new Exception("Disposed active/base world");IsCreated=false;}
  public struct ActiveWorldScope:IDisposable {World world;public ActiveWorldScope(World w){world=w;Stack.Add(w);}public void Dispose(){if(Stack[Stack.Count-1]!=world)throw new Exception("Unbalanced scope");Stack.RemoveAt(Stack.Count-1);}}
 }
 public static class DefaultWorldInitialization {public static Type[] GetAllSystems(WorldSystemFilterFlags f)=>new Type[0];public static void AddSystemsToRootLevelSystemGroups(World w,Type[] t){}}
 public static class ScriptBehaviourUpdateOrder {public static void AppendWorldToCurrentPlayerLoop(World w){w.InLoop=true;}public static void RemoveWorldFromCurrentPlayerLoop(World w){w.InLoop=false;}}
}
namespace Unity.Scenes {public struct SceneSystem {} public class SceneSystemGroup:Unity.Entities.ComponentSystemGroup {public void RemoveSystemFromUpdateList(Unity.Entities.SystemHandle handle){}}}
namespace Game.World.Generation {public static class WorldLaunchRequest {public static int Resets;public static void Reset(){Resets++;}}}
namespace Game.Scenes {public class GameSessionWorldCleanup {}}
public static class SessionChecks {
 static void Check(bool ok,string error){if(!ok)throw new Exception(error);}
 public static void Run(){
  var baseWorld=new Unity.Entities.World("Base");Unity.Entities.World.Base=baseWorld;
  for(int cycle=0;cycle<2;cycle++){
   var load=Game.Scenes.GameSessionWorld.LoadGameScene(cycle==0?"Intro":"WorldScene");var game=UnityEngine.SceneManagement.SceneManager.LoadedInto;
   Check(game!=baseWorld&&game.InLoop,"Game scene not isolated");
   Check(baseWorld.HasSceneLoader&&game.HasSceneLoader,"Scene resolver lost its cached SceneSystem");
   Check(!baseWorld.GetExistingSystemManaged<Unity.Entities.InitializationSystemGroup>().Enabled,"Base scene resolver still updating");
   Check(Game.Scenes.GameSessionWorld.ActiveWorld==game,"Gameplay consumers resolve the base World");
   Check(Unity.Entities.World.PeekWorldStack()==baseWorld,"Scope leaked after load request");
   Check(!baseWorld.GetExistingSystemManaged<Unity.Entities.SimulationSystemGroup>().Enabled,"Base simulation still updating");load.Complete();
   if(cycle==0){
    var next=Game.Scenes.GameSessionWorld.ContinueFromIntro("WorldScene");
    Check(UnityEngine.SceneManagement.SceneManager.LoadedInto==game && Game.Scenes.GameSessionWorld.ActiveWorld==game,"Intro created a second session");
    Check(Unity.Entities.World.PeekWorldStack()==baseWorld,"Intro leaked its world scope");
    next.Complete();
   }
   UnityEngine.AsyncOperation menu;
   using(new Unity.Entities.World.ActiveWorldScope(game)){
    menu=Game.Scenes.GameSessionWorld.LoadMainMenu("MainMenu");menu.Complete();
    Check(UnityEngine.SceneManagement.SceneManager.LoadedInto==baseWorld,"Menu belongs to disposed world");
    Game.Scenes.GameSessionWorld.FinishPendingDisposal();Check(game.IsCreated,"Disposed inside active callback");
   }
   Game.Scenes.GameSessionWorld.FinishPendingDisposal();
   Check(!game.IsCreated&&!game.InLoop&&baseWorld.IsCreated,"Wrong world disposed");
   Check(baseWorld.HasSceneLoader&&baseWorld.GetExistingSystemManaged<Unity.Entities.InitializationSystemGroup>().Enabled,"Menu resumed without a valid scene loader");
   Check(baseWorld.GetExistingSystemManaged<Unity.Entities.SimulationSystemGroup>().Enabled,"Base groups not restored");
  }
  UnityEngine.SceneManagement.SceneManager.FailNext=true;bool failed=false;
  try{Game.Scenes.GameSessionWorld.LoadGameScene("WorldScene");}catch(InvalidOperationException){failed=true;}
  Game.Scenes.GameSessionWorld.FinishPendingDisposal();Check(failed&&baseWorld.IsCreated&&baseWorld.HasSceneLoader,"Load failure cleanup failed");
  var retry=Game.Scenes.GameSessionWorld.ContinueFromIntro("WorldScene");retry.Complete();
  var exit=Game.Scenes.GameSessionWorld.LoadMainMenu("MainMenu");exit.Complete();Game.Scenes.GameSessionWorld.FinishPendingDisposal();
 }
}
'@
# Source usings must precede the adapter's namespace declarations.
$usings=[regex]::Match($source,'(?s)^.*?(?=namespace Game.Scenes)').Value
$body=$source.Substring($usings.Length)
Add-Type -TypeDefinition ($usings+$adapter+$body)
[SessionChecks]::Run()
'PASS actual lifecycle source with API adapters: repeated sessions, world-scoped scene requests, base groups, deferred active-world disposal, failed load/retry. Unity scene integration still requires Play Mode.'
