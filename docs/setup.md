# Setup

Tested pieces: the Python AI stack (Python 3.10+). Not yet run: the Unity project (see the note in
the README). Follow the steps in order.

## 0. Requirements

- Unity 6 (6000.x) with Windows Build Support
- A free Photon account and a **Fusion 2** App Id — https://dashboard.photonengine.com
- Python 3.10 or newer
- Node.js (only for MCP Inspector)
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
| `ZVEZDA_POOL_MAX`, `ZVEZDA_POOL_IDLE_TTL_S`, `ZVEZDA_POOL_START_TIMEOUT_S` | tool-server pool: max live processes (16), idle seconds before closing (300), start timeout (30) |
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
4. Run **Zvezda > Setup Project**. It creates the five network prefabs under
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
| `Networking/ZvezdaNetwork.cs` (phase 5) | **`GameMode.Single` is not verified against the SDK.** `StartSingle` starts the runner with `GameMode.Single` and no player limit; if that fails it tries a local `GameMode.Host` session (which needs the Photon connection). Also assumed: the local player is state AND input authority in Single mode, `PlayerJoined` fires for it, and `Runner.IsServer` may be false there, so the code asks `ZvezdaNetwork.HasAuthority` / `IsSingle` instead. |
| `Core/WorldSpawner.cs` (phase 5) | `Runner.Spawn(prefab, pos, rot, (PlayerRef?)null, onBeforeSpawned)`: a player object with no input authority for the computer opponent. |
| `Core/PlayerAgent.cs` (phase 4) | two more `[Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]` methods with an `int` parameter (`RPC_ChooseFaction`, `RPC_SetReady`), the same pattern as `RPC_Command`. The bloc choice is sent by this RPC once the player object exists; **no `ConnectionToken` is used** (that route would have to be checked against the SDK). Not verified at runtime. |
| `Core/PlayerAgent.cs`, `Buildings/BuildingEntity.cs` (phase 3) | **not verified against the SDK:** `[Networked, Capacity(n)] public NetworkArray<int> Name => default;` with `Length`, `Get(i)` and `Set(i, v)` only (no indexer - assigning through a property that returns a struct does not compile). Used for the stockpile (`Stocks`, `GameLimits.MaxResources`), researched technologies (`TechBits`, `GameLimits.TechWords`) and the production queue (`Queue`, `GameLimits.MaxQueue`). `Networking/NetSlots.cs` wraps one. |

## 3. Two players on one PC

1. Nothing to do: each game starts the gateway if it is not running (see section 1). Starting it by hand with `python -m gateway.app` also works.
2. **Zvezda > Build Windows Player** → `UnityRTS/Builds/Zvezda/Zvezda.exe`.
3. Unity Editor: Play → session name `zvezda-demo` → pick a **bloc** (Eastern or Western) → **HOST MATCH** (player 1).
4. Start `Zvezda.exe` → same session name → pick a bloc (the same one is allowed: the second player then gets the
   alternative palette) → **JOIN MATCH** (player 2).
5. In the **MATCH SETUP** panel each player can still change the bloc and presses **READY**; the match starts when both are
   ready. Each window has its own adviser panel (F1) and its own AI session; both may use the same gateway URL.

To test alone, host and press **START ALONE (TEST)** in the setup panel.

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
python run_eval.py --provider anthropic
```

Results are written to `evaluation/results/anthropic/` (`results.csv`, `summary.md`,
`raw_logs.jsonl`). Running against a real model sends about 16 prompts with several tool-calling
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

## Measuring AI speed

See `docs/ai-performance.md` (`evaluation/stream_probe.py`, `run_eval.py --simulate-llm-ms N --cold --out DIR`).
