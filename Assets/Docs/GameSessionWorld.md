# Unity 7 game-session lifecycle

Unity owns the base World at the bottom of the active World stack. Game code
must not dispose or replace it. GameSessionWorld creates and owns one Game
Session world for each launch through SceneLoader (both Create and Load).

The game scene is requested inside ActiveWorldScope(session). The main-menu
scene is requested inside ActiveWorldScope(baseWorld), so disposing a session
does not unload the menu. Scopes end synchronously; no scope spans an async
operation. Initialization, simulation and presentation in the base World are
suspended while the session runs, then restored to their previous states.

Before loading the first session, the menu-only base World's SceneSystem is
removed. SubScene imports into every World containing that system, even when
its update groups are disabled; leaving it in the base World duplicates the
player and terrain. Each session retains its own SceneSystem. Camera, UI and
procedural rendering resolve GameSessionWorld.ActiveWorld explicitly rather
than relying on the temporary active-stack context. Camera queries are rebuilt
when that world changes.

PauseMenu still saves before leaving and still pauses only simulation. Scene
completion queues teardown. A persistent base-world MonoBehaviour performs
teardown in LateUpdate: remove the owned world from the player loop, complete
jobs, then dispose. It never manually pops Unity-owned scopes and never
disposes worlds it did not create. A direct Editor Play launch of WorldScene
can therefore return to the menu without disposing Unity's base world; launch
from MainMenu to exercise the complete isolated-session lifecycle.

Verification: GameSessionWorldChecks.ps1 exercises the actual lifecycle source
with fake Unity/ECS adapters, including active callback deferral, repeated
sessions and failed-load retry. Changed files were compiled against installed
Unity 7 assemblies. Real scene ownership, baking, save/load, rendering cleanup
and a second session must additionally be verified in Play Mode.
