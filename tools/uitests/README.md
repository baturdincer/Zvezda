# UI arithmetic tests

`UiMath.cs` (under `UnityRTS/Assets/Scripts/UI`) holds the Unity-free part of the UI layout: the
scale factor for a resolution, pixel-to-GUI conversion, the button grid and the wrapping of the top
bar chips. These tests compile that one file and check it, including that a panel's hit rectangle
agrees with what is drawn at every scale.

```bash
cd tools/uitests
dotnet test
```

Text measuring (`UiFit`) needs Unity's `GUIStyle` and is checked by the F9 stress test in the editor.
