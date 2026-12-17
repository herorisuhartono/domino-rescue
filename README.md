# Domino Rescue — Unity source

A tabletop construction sandbox. Rescue Pip across three handcrafted benches, then unlock a free bench. There are no network services, downloaded assets, or accounts. The board and all visual pieces are authored as Unity geometry; sound effects are synthesized in C#.

## Play in Unity

1. Extract the ZIP. In Unity Hub use **Add → Add project from disk**, and select the folder containing `Assets`, `Packages` and `ProjectSettings`.
2. Open it with Unity 6. The source is pinned to `6000.0.58f2`; if you use a newer Unity 6 Editor, open a copy so an upgrade does not touch the original.
3. Open `Assets/Scenes/Workshop.unity` and press **Play**. The workbench is constructed at runtime; the Scene view is intentionally empty out of Play mode.

Click to place or replace a piece, right-click to remove, and press **R** to rotate before placing. **1–3** select tools, **Z** undoes an edit, **H** toggles a step-by-step hint, **Space** starts a test, and **Esc** stops it. Reach the brass bell to lower the bridge.

| Bench | Rule introduced |
|---|---|
| The little bridge | Directional dominoes transfer the pulse to the adjacent square. Route around an obstacle. |
| Mind the gap | A ramp launches the signal two squares. |
| The long way home | The fan hits the first piece within three squares. More than one route can work. |
| Free bench | The whole tool tray is available without a tool budget. |

## Export WebGL

Install **Web Build Support** in Unity Hub for the Editor version you use. Open **File → Build Profiles**, select **Web**, and switch the active platform. Then select **Domino Rescue → Build Web (local)**. The script uses the included responsive template and writes to `Build/Web`. Run the resulting folder from an HTTP server, not by double-clicking its HTML file:

    python -m http.server 8000 --directory Build/Web

Open `http://localhost:8000` in desktop Chrome or Edge. No hosting or upload has been performed.

## Verification

The C# scripts compiled against Unity 6.0.58f2 reference assemblies. Forty-one executable gameplay-model checks cover all three routes, a second route in the final bench, free bench, failed chains, direction changes, undo, limits, and repeatable trials.

For the model tests with .NET 8:

    dotnet run --project Tests/Workshop.Tests.csproj

This is a source package, not a compiled Unity player or browser build. The cloud Unity Editor could not initialize its licensing service. Play Mode, shader output, input feel and WebGL performance still need a run with an activated editor.
