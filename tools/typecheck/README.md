# Local C# type-check (no Unity required)

Compiles every script under `UnityRTS/Assets/Scripts` against Unity's reference assemblies (NuGet
package `UnityEngine.Modules`) and `FusionStubs.cs`, a hand-written stand-in for the small part of
the Photon Fusion 2 API the game uses.

```bash
cd tools/typecheck
dotnet build
```

What it proves: the scripts are syntactically and type-correct against the Unity API and are
consistent with each other. What it does not prove: that `FusionStubs.cs` matches the real Fusion
SDK, that the Fusion IL weaver accepts the code, or that anything behaves correctly at runtime.
`Assets/Editor/ZvezdaSetup.cs` is not covered (it needs `UnityEditor`). Unity remains the real build.

The Unity-free game logic (`Assets/Scripts/Sim`, its own assembly) is also tested without Unity at all:
`cd tools/simtests && dotnet test` (xunit, net8). That project compiles only `Sim/*.cs`, so it fails the moment someone
adds a `UnityEngine` reference there.
