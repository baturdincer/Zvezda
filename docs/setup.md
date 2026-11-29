# Setup

Tested pieces: the Python AI stack (Python 3.10+). Not yet run: the Unity project (see the note in
the README). Follow the steps in order.

## 0. Requirements

- Unity 6 (6000.x) with Windows Build Support
- A free Photon account and a **Fusion 2** App Id — https://dashboard.photonengine.com
- Python 3.10 or newer
- Node.js (only for MCP Inspector)
- .NET SDK 8 (only for the developer checks in step 1b: `dotnet test`, `dotnet build`; on Debian/Ubuntu `apt-get install -y dotnet-sdk-8.0`)
- An API key for a tool-calling LLM (the default provider is Claude)

## 1. AI stack

```bash
cd ai
python -m venv .venv
```

```bash
source .venv/bin/activate
```

On Windows PowerShell use `.venv\Scripts\Activate.ps1` instead.

```bash
pip install -r requirements.txt
```

```bash
cp .env.example .env
```

Edit `ai/.env`:

| Variable | Meaning |
|---|---|
| `ZVEZDA_LLM_PROVIDER` | `openai`, `anthropic`, `openai_compat` or `mock` |
| `OPENAI_API_KEY`, `ZVEZDA_OPENAI_MODEL` | OpenAI key and model; default model `gpt-4.1-mini` (small, cheap, good at tool calling) |
| `ANTHROPIC_API_KEY`, `ZVEZDA_LLM_MODEL`, `ZVEZDA_LLM_EFFORT` | Claude key, model (default `claude-opus-5-5`) and effort `low` … `max` |
| `ZVEZDA_POOL_MAX`, `ZVEZDA_POOL_IDLE_TTL_S`, `ZVEZDA_POOL_START_TIMEOUT_S`, `ZVEZDA_POOL_WAIT_S` | tool-server pool: max live processes (16), idle seconds before closing (300), start timeout (30), how long a session waits for a free slot when all are busy before it is told the commander is busy (20) |
| `ZVEZDA_LLM_TEMPERATURE` | optional, OpenAI-style providers: `0` makes the same state give the same answer (not sent unless set; some models refuse the field) |
| `ZVEZDA_OPENAI_BASE_URL` | only for another OpenAI-style server, for example a local Ollama (`openai_compat`) |

With the provider left empty, the one whose key is present is used. Check which model names your
OpenAI key can use with one of the commands below (PowerShell: set `$env:OPENAI_API_KEY="..."` first), and put the
chosen name in `ZVEZDA_OPENAI_MODEL`.

```bash
curl https://api.openai.com/v1/models -H "Authorization: Bearer $OPENAI_API_KEY"
```

On Windows PowerShell `curl` is an alias of `Invoke-WebRequest` and `$OPENAI_API_KEY` must be written
`$env:OPENAI_API_KEY`, so use this instead:

```bash
(Invoke-RestMethod https://api.openai.com/v1/models -Headers @{Authorization="Bearer $env:OPENAI_API_KEY"}).data.id | Sort-Object
```

Each question costs a few model calls (the agent calls tools, then answers); the panel and the
evaluation summary show the tokens used, so you can watch your credit.

`.env` is git-ignored. Never commit keys.

```bash
python -m rag.build_index
```

```bash
python -m pytest -q tests
```

```bash
python -m gateway.app
```

### 1b. Developer checks (optional, no Unity needed)

These were run from a clean clone of the repository while writing phase 12 (Linux, Python 3.13, .NET 8): every step below worked in the order given.

```bash
pip install -r ../tools/requirements.txt      # numpy and pillow: only for tools/modelgen and its test (without them that one test is skipped)
python ../tools/validate_gamedata.py          # "game data ... is valid"
python -m agent.build_contract --check        # "contract is up to date"
python -m rag.build_index                     # 130 chunks
cd ../tools/simtests && dotnet test           # 259 tests, the pure game logic with the real data
cd ../uitests && dotnet test                  # 30 tests
cd ../typecheck && dotnet build               # the Unity scripts against Unity and Fusion stubs: 0 errors, 0 warnings
cd ../modelgen && python build_models.py      # regenerates every 3D model and preview.png
cd ../../evaluation && python run_eval.py --provider mock    # 55 prompts, no key, no network
```

The gateway listens on `http://127.0.0.1:8377`. Check `http://127.0.0.1:8377/health`.

**You normally do not need to start it by hand.** When the game opens it checks that address and, if
nothing answers, starts the gateway itself (`ai/.venv` if it exists, otherwise `python` from PATH) and
stops it again when the game closes. The lobby shows the status, a RESTART / CHECK button and the
option to turn auto-start off. Details:

- If a gateway is already running (for example the Editor started it and you now open `Zvezda.exe`),
  it is reused and not stopped when the second game closes. Closing the instance that started it
  stops it, so keep the Editor open while the `.exe` is playing, or start the gateway manually.
- The game finds the `ai` folder by walking up from its own folder, which works in the Editor and for
  `UnityRTS/Builds/Zvezda/Zvezda.exe`. If you move the `.exe` elsewhere, paste the path of the `ai`
  folder into the lobby (or set the environment variable `ZVEZDA_AI_DIR`).
- Only a local address is started automatically. Output goes to `ai/data/gateway.log`.
- The packages must be installed once (`pip install -r requirements.txt`); the lobby tells you if not.
- Settings such as the API key are read by the gateway from `ai/.env`, never by the game.

**Easiest way to move a build:** `python tools/package_build.py --build UnityRTS/Builds/Zvezda --out Zvezda-package` (add `--with-env` to take your API key along) makes one folder with the game, the `ai` folder and the game data. Copy it, run `SETUP_AI.bat` once on the new computer (Python 3.11+ must be installed), then start `Zvezda.exe`. The manual steps below are what that script does.

**Running a build on another computer.** The game inside `Zvezda.exe` does not need Python, but the AI does. Copy the whole `ai` folder next to the build (without `.venv` and `data`; a copied `.venv` points at the Python of the old computer and the gateway stops at once), copy `UnityRTS/Assets/Resources/GameData` to `ai/GameData` (a build has no Unity project, and the gateway reads the same JSON files the game was built from), install Python 3.11+, then run `python -m venv .venv` and `.venv\Scripts\pip install -r requirements.txt` inside `ai`, and put your `ai/.env` there. Without `ai/GameData` the gateway answers every question with HTTP 500 (`resources.json` not found in `data/gateway.log`).

Try the agent without Unity:

```bash
python ../tools/seed_demo_session.py under_attack_north
```

```bash
python -m agent.agent_runner "Enemy tanks are near my base. What should I do?"
```

`mock` needs no key and no network: it is a rule-based stand-in that lets you run the whole pipeline
offline. It is useful as a fallback if the LLM API is unreachable during a demo, but it is not an AI.

## 2. Unity project

1. Unity Hub → **Add project from disk** → select `UnityRTS/`. If Hub asks for an editor version,
   choose your installed Unity 6 version. The first import shows compile errors until step 2 is done;
   that is expected.
2. Download the **Fusion 2 SDK** (`.unitypackage`) from the Photon dashboard and import it
   (`Assets > Import Package > Custom Package`). If Unity asks to enter Safe Mode because of the
   compile errors, choose *Ignore*, then import.
3. Open **Tools > Fusion > Fusion Hub** and paste your Fusion App Id.
4. Run **Zvezda > Setup Project**. It creates the eight network prefabs (the neutral Village and TradeColony and the Market of phase 10 included) under
   `Assets/Resources/Net/`, the scene `Assets/Scenes/Main.unity`, the build settings and the player
   settings (run in background, windowed 1280×720, HTTP to localhost allowed).
5. Press **Play**. You should see the ZVEZDA lobby.

Notes:

- The project uses the legacy Input Manager and the built-in render pipeline. If you opened it
  through a template that enabled the new Input System only, set
  `Project Settings > Player > Active Input Handling` to *Both*.
- `Assets/Photon/` and the Photon App settings are git-ignored (licence and secret). Every team
  member imports the SDK locally.
- After the first successful open, commit the generated `*.meta` files and `ProjectSettings/`.

### If the real Fusion SDK reports a compile error

The scripts were type-checked against a stub of the Fusion API, not the SDK itself. Fusion is
touched in only a few places, so any signature difference is quick to fix:

| File | Fusion API used |
|---|---|
| `Networking/ZvezdaNetwork.cs` | `NetworkRunner.StartGame(StartGameArgs)`, `SceneRef`, `NetworkSceneInfo`, `NetworkSceneManagerDefault`, `Shutdown()` |
| `Networking/PlayerSpawner.cs` | `SimulationBehaviour`, `IPlayerJoined`, `IPlayerLeft`, `Runner.IsServer` |
| `Core/WorldSpawner.cs` | `Runner.Spawn(prefab, position, rotation, inputAuthority, onBeforeSpawned)` |
| `Core/MatchState.cs` | `Runner.Despawn`, `Runner.DeltaTime` |
| `Core/PlayerAgent.cs` | `[Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]` with a `string` parameter |
| `Core/Entity.cs` and subclasses | `[Networked]` properties, `Spawned`, `Despawned`, `FixedUpdateNetwork`, `Render` |
| `Networking/RunnerCallbacks.cs`, `FusionLobbyAdapter.cs`, `LobbyService.cs`, `ZvezdaNetwork.cs` (phase 6) | **Signatures verified against the installed SDK (Fusion 2.0.13)** with the menu *Zvezda > Report Fusion API*; the report is kept in `docs/fusion-api-2.0.13.txt`: `INetworkRunnerCallbacks` (19 members; `NetAddress`, `NetConnectFailedReason`, `NetDisconnectReason`, `ReliableKey` are in `Fusion.Sockets`), `NetworkRunner.AddCallbacks(params INetworkRunnerCallbacks[])`, `JoinSessionLobby(SessionLobby, string lobbyID = null, ...)`, `StartGameArgs.CustomLobbyName` / `SessionProperties` / `PlayerCount` / `IsOpen`, `SessionInfo` (settable `IsOpen`/`IsVisible`, `Properties` is a `ReadOnlyDictionary`), `SessionProperty` (a class with implicit conversions from/to `string` and `int`). Compiled and listed, **not yet run** against Photon. |
| `Networking/ZvezdaNetwork.cs` (phase 5) | **`GameMode.Single` exists in the SDK (value 1; `NetworkRunner.IsSinglePlayer` exists too) but its runtime behaviour is not verified.** `StartSingle` starts the runner with `GameMode.Single` and no player limit; if that fails it tries a local `GameMode.Host` session (which needs the Photon connection). Also assumed: the local player is state AND input authority in Single mode, `PlayerJoined` fires for it, and `Runner.IsServer` may be false there, so the code asks `ZvezdaNetwork.HasAuthority` / `IsSingle` instead. |
| `Core/WorldSpawner.cs` (phase 5) | `Runner.Spawn(prefab, pos, rot, (PlayerRef?)null, onBeforeSpawned)`: a player object with no input authority for the computer opponent. |
| `Core/PlayerAgent.cs` (phase 4) | two more `[Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]` methods with an `int` parameter (`RPC_ChooseFaction`, `RPC_SetReady`), the same pattern as `RPC_Command`. The bloc choice is sent by this RPC once the player object exists; **no `ConnectionToken` is used** (that route would have to be checked against the SDK). Not verified at runtime. |
| `Core/MarketState.cs`, `Units/UnitEntity.cs`, `Neutrals/TradeColony.cs` (phase 10) | **not verified against the SDK:** more of the same patterns already used elsewhere - `[Networked, Capacity(n)] NetworkArray<int>` (`Get`/`Set`) on the new `MarketState` (prices in thousandths, trend, quota used) and on `TradeColony` (room per demanded good), five new `[Networked] int` properties on `UnitEntity` (cargo, trip state, colony id, proceeds), `Runner.Spawn(prefab, pos, rot, null, callback)` for the Market. **After pulling run Zvezda > Setup Project again** (a new `Market` prefab) and, if Unity reports an unknown prefab, Tools > Fusion > Rebuild Prefab Table. |
| `Core/PlayerAgent.cs`, `Core/MissionSystem.cs` (phase 11) | **not verified against the SDK:** three more `[Networked, Capacity(24)] NetworkArray<int>` on the player object (`MissionStatus`, `MissionProgress`, `MissionStarted`), written by the host with `Set(i, v)`; nothing new is spawned. **After pulling no Setup Project is needed**, but Unity must recompile the weaver (a Rebuild Prefab Table is not needed either). |
| `Core/PlayerAgent.cs`, `Buildings/BuildingEntity.cs` (phase 3) | **not verified against the SDK:** `[Networked, Capacity(n)] public NetworkArray<int> Name => default;` with `Length`, `Get(i)` and `Set(i, v)` only (no indexer - assigning through a property that returns a struct does not compile). Used for the stockpile (`Stocks`, `GameLimits.MaxResources`), researched technologies (`TechBits`, `GameLimits.TechWords`) and the production queue (`Queue`, `GameLimits.MaxQueue`). `Networking/NetSlots.cs` wraps one. |

## 3. Rooms: two players on one PC, or four windows and two matches

1. **Zvezda > Build Windows Player** → `UnityRTS/Builds/Zvezda/Zvezda.exe`.
2. Window 1 (Editor, Play): **MULTIPLAYER** → **CREATE ROOM** → name it (a name is suggested), optionally a password
   (a polite door only: the room list carries it, so it keeps friends out, not attackers), pick your bloc → **CREATE ROOM**.
   You are the host. The room's real identity is a generated unique id; the name you type is only what the list shows.
3. Window 2 (`Zvezda.exe`): **MULTIPLAYER** → the room appears in the list (name, region, `1/2`, `waiting`) → select it → **JOIN**.
4. In the room both players see each other, pick a bloc and press **READY**; the host's **START MATCH** lights up when both are ready.
   A started room shows as **in game** in the list and nobody can join it.
5. **A second match at the same time**: windows 3 and 4 do the same with another room. Each room is its own Photon session and has its own
   AI sessions; the gateway keeps them apart (`ai/tests/test_concurrency.py` plays twenty players in ten rooms at once).
6. Leaving: a guest who leaves frees the slot (someone else can join); if the **host** leaves the room closes and the guest is told so;
   leaving **during** a match makes the other player the winner (a host who quits ends the match for everyone).

Against the computer no room is needed: **SINGLE PLAYER**.

### How rooms stay yours

The room browser only lists rooms of **this game and this version**: rooms are created in a custom lobby called `zvezda-lobby-v<version>`
(`GameInfo.LobbyName`, bump `GameInfo.Version` whenever the networked state changes) and carry the same version as a property.
If other people in your class use the same Photon App Id, their projects live in other lobbies, so their rooms never show up here.
You may also set the **App Version** field of the Photon settings (Fusion Hub / PhotonAppSettings) to `zvezda-<version>`; that separates
players at the connection level as well.

### Photon limits

The free Photon plan has a concurrent-users limit (CCU, 20 at the time of writing: check your dashboard), shared by everybody using the same
App Id. Four windows are 4 CCU; a lobby connection counts too while the room list is open (it is closed when you enter a room).

### If the room list stays empty or fails

* "Could not reach the lobby": the App Id is missing or wrong (Photon dashboard → Fusion App Id → Fusion Hub), or the internet is blocked.
* The list is empty although a room exists: both sides must run the same build (same `GameInfo.Version`); press **REFRESH**.
* A compile error in `RunnerCallbacks.cs`, `FusionLobbyAdapter.cs` or `LobbyService.cs` after a Fusion update: run **Zvezda > Report Fusion API**, compare
  the new `FusionApi.txt` (project folder) with `docs/fusion-api-2.0.13.txt` and send both to the developer.

## 4. Controls

| Input | Action |
|---|---|
| Left click / drag | Select / box-select own units (Shift adds) |
| Right click | Move; on an enemy: attack; on a deposit (Trudoviks): gather; on your construction site: help build |
| Ctrl + right click | Attack-move |
| Q / X / Esc | Select all military units / stop / clear selection |
| W A S D, arrows, screen edge | Pan camera; mouse wheel zooms; click the minimap to jump |
| F1 | Show or hide the AI commander |
| F9 | UI stress test (editor and development builds): worst-case text and resolution presets; F9 next, Shift+F9 previous |
| Ctrl + Enter (in the question box) | Ask |

## 5. Evaluation

```bash
cd evaluation
```

```bash
python run_eval.py --provider openai        # or anthropic; leave --provider out to use the one in ai/.env (the one whose key is set)
```

Results are written to `evaluation/results/<provider>/` (or the folder given with `--out`) (`results.csv`, `summary.md`,
`raw_logs.jsonl`). Running against a real model sends 61 prompts with several tool-calling
turns each and is billed by your provider.

## 6. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| "Network prefabs missing" in the lobby | Run **Zvezda > Setup Project** |
| Spawn error about an unknown prefab | **Tools > Fusion > Rebuild Prefab Table** |
| Client cannot join | Same App Id and same session name in both instances; region set to the same value or left empty |
| "AI gateway unreachable" | Start `python -m gateway.app`; check the URL in the lobby; allow Python through the firewall for localhost |
| "Insecure connection not allowed" | Run the setup menu again (it sets *Allow downloads over HTTP* to *Always allowed*) |
| Gateway 422 on ask | The snapshot contained an id the gateway does not know: game data changed without rebuilding; restart the gateway |
| The second instance freezes when unfocused | *Run In Background* is off; run the setup menu again |
| After a `git pull` the game says a prefab is missing (`Market`, `Village`, ...) or Fusion reports an unknown member | A phase added a network prefab or a `[Networked]` field: **Zvezda > Setup Project**, then **Tools > Fusion > Rebuild Prefab Table**. The phase's `docs/playtest/NN-*.md` says which |
| Zones show as `zone_2_3`, the AI answers with odd zone names or the gateway rejects the snapshot (phase 9 to 10) | `zones.json` was not loaded by the game before phase 10 (`GameData.cs`): pull the latest `main` |
| `Rejected: StartRoute: The colony is too close ...` (fixed in phase 10) | the route is measured from the depot the caravan starts from; there is no minimum distance any more: pull the latest `main`. Still `The colony is too far (at most 150)`: build a depot nearer to it |
| `The caravan carries at most 80 units` | the lots stepper is above the caravan's capacity: 1 lot = 20 units, a Supply Truck takes 4 lots, a Trade Convoy 5 |
| `M` does not open the market | fixed in phase 10 (the key is read in `Update`); the MARKET button always works |
| Many players on one gateway answer slowly | `ZVEZDA_POOL_MAX` (default 16) is smaller than the number of players that ask at the same time: every question then restarts a tool server. Set it to at least two per lobby (`docs/performance.md`) |
| `dotnet test` fails at random in `PathTests` with an index error | fixed in phase 12: the path search kept its buffers in statics shared by tests that run in parallel (`GridPath` buffers are per thread now) |
| `pytest` reports 1 skipped test | `numpy`/`pillow` are not installed: `pip install -r ../tools/requirements.txt` |
| Bot arena writes no CSV | the path is shown in SINGLE PLAYER > BOT ARENA (`Application.persistentDataPath`, e.g. `%USERPROFILE%\AppData\LocalLow\<company>\<product>\` on Windows) |
| Bot arena matches never end at x4 / x8 | the effect of `Time.timeScale` on Fusion's tick is not verified: use x1 and compare `wall_s` in the CSV |

## Measuring AI speed

See `docs/ai-performance.md` (`evaluation/stream_probe.py`, `run_eval.py --simulate-llm-ms N --cold --out DIR`).
