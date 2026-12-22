# Ship Engine Optimization

A Kerbal Space Program 1.12.5 editor mod: given the payload, a target Δv, and a target thrust-to-weight ratio, it picks the **lightest** engine configuration and staging plan.

```
In-game name: Ship Engine Optimization
Install as:   GameData/StagingEngineConfig
Assembly:     StagingEngineConfig.dll (2.2.1.0)
```

A fork of [BComFly/ShipEngineOp](https://github.com/BComFly/ShipEngineOp): on top of 2.0.2 it replaces the automatic staging algorithm, fixes the per-stage mass model, and adds calculation caches.

## What it does

- **Engine limit curves** — enter the payload mass and plot each engine's total mass against a target Δv or TWR, then read the knee of the curve.
- **Multi-engine comparison** — up to three engines side by side (solid boosters excluded).
- **Automatic engine choice** — for the current stage's Δv / TWR requirement, pick the engine and cluster size with the lowest stage mass.
- **Automatic staging optimisation** — redistribute the vessel's total Δv across stages to minimise total mass.
- **Stage splitting** — when one stage carries too much Δv, try splitting it for a cheaper plan.
- **Onion staging** — multiple engines sharing one tank set within a stage.
- **Extra mass** — fold decouplers, power, and radiators into the cost.
- **Body and atmosphere** — switch target body and atmospheric conditions; TWR uses the matching gravity.
- **Career filtering** — only parts unlocked in R&D are considered.
- **Engine blacklist** — exclude engines from automatic selection.
- **Read Current Vessel** — read active stage numbers, vacuum Δv, TWR and mass, estimate payload, then optimise automatically.
- **Compare plans** — preview engines, Δv, TWR, mass and estimated savings. Applying a plan updates the calculator only.
- **Retrofit / Redesign** — Retrofit keeps stages, fixed structure and, by default, original engines. Redesign allows new engine choices and optional adjacent merging.
- **Fuel mass-ratio config** — wet/dry ratios per propellant live in a config file.

## Install

1. Download **ShipEngineOp-2.2.1.zip** from [v2.2.1](https://github.com/QUNIXNG/ShipEngineOp/releases/tag/v2.2.1), not a source archive.
2. Quit KSP. When upgrading, move the old `GameData/StagingEngineConfig` outside the game folder to avoid stale language files. Keep any custom propellant settings.
3. Merge the archive's `GameData` folder into the KSP root. Check for `GameData/StagingEngineConfig/StagingEngineConfig.dll`.
4. Start KSP and open the staging window in the VAB or SPH.

No hard dependency. With **RealFuels** / **SolverEngines** installed, the matching engine configurations are supported; without them those branches stay off.

## Quick start

1. Wait for the editor to finish calculating Δv. Click "Read Current Vessel". A successful read starts optimisation automatically.
2. Check the payload, selected stages and total Δv. After editing inputs, click "Optimize Staging". "Use current craft" updates only the vacuum Δv target, without reimporting stages.
3. If a lighter plan is available, compare stages and estimated savings before clicking "Apply plan". The editor craft stays unchanged; make any part changes yourself.

- No lighter plan and no feasible plan are different outcomes. Check the status message before changing targets or relaxing limits.
- Stage splitting ignores decoupler mass. For a closer estimate: split first, enter the decoupler mass as "extra stage mass", then optimise again.

## Reading the craft

- **Stages:** The reader uses `VesselDeltaV.OperatingStageInfo` and keeps powered stages with positive vacuum Δv. Stage numbers match the game and may skip numbers, e.g. 0, 3, 5.
- **Payload:** Estimated from the upper engine and tank connections. If detection fails, the existing input stays in place. Check complex designs manually.
- **Comparison:** Both columns show vacuum Δv and TWR at matching pressure. Ground launch uses surface pressure at liftoff and about 0.1 atm for upper stages. Vacuum maneuver uses vacuum throughout. Estimated savings appear only for comparable retrofits with matching payload, target and structure. This is not a trajectory simulation.
- **Constraints:** TWR targets are minimums. Use Lock Δv to fix an allocation or Lock TWR to preserve a stage's individual floor. The engine count limit is a maximum.

Candidate filter:

- solid-fuel engines are excluded (`SolidFuel`);
- air-breathing engines are excluded (`IntakeAir` — no thrust in vacuum);
- engines that can only be radially attached, with no stack node, are excluded (`attachRules.allowStack = false`, e.g. Mk-55, Twitch).

Each retained stage participating in redistribution gets at least **30 m/s**.

## Configuration

`Config/defaultPropMR.cfg` holds the default mass ratio per propellant:

```
SECODEFAULTMR
{
    propellant = LiquidFuel
    ratio = 9
    priority = 0
}
```

`priority` decides which entry wins when a propellant is defined more than once. Entries ship for LiquidFuel, Oxidizer, MonoPropellant, XenonGas, ArgonGas, Lithium, LqdHydrogen, LqdMethane and more.

## Localisation

`Localization/` ships the English and Simplified Chinese UI files: `en-us.cfg` and `zh-cn.cfg`. Their localization keys are kept in sync.

## What this fork changes

- `SEO_ShipReader.cs` reads the editor’s vacuum data. If stage values disagree with the total Δv, inputs are preserved. Retry once KSP finishes its calculation.
- `SEO_StageMath.cs` shares mass, thrust and engine count calculations between stages and graphs. For a given Δv, wet mass is `(P + nE) × R × (w − 1) / (w − R)`, where P is payload, nE is total engine mass, w is tank wet/dry ratio, and R is the required rocket equation mass ratio. R ≥ w is infeasible.
- `SEO_AutoStageOptimizer.cs` searches allocations subject to the total Δv and stage minimums. `SEO_OptimizationCache.cs` caches engine and environmental data.
- `SEO_StageWindow.cs` evaluates stage copies and ranks plans by mass. Input changes invalidate old previews. Cancelling a search leaves trial values unapplied.

## Building

The project is an old-style csproj (`ToolsVersion 15.0`, `TargetFrameworkVersion v4.7.2`) producing `StagingEngineConfig.dll`.

References needed:

- `Assembly-CSharp.dll`, `Assembly-CSharp-firstpass.dll`, `UnityEngine*.dll` from your KSP install;
- `RealFuels.dll`, `SolverEngines.dll` from those mods — or **stub assemblies with the same names** carrying only the types and members actually called, which is how the fork's verification build was produced.

The committed csproj still carries the original author's HintPaths; repoint them or build from the command line. Without a .NET SDK, Roslyn's `csc.exe` works:

```powershell
csc /nologo /target:library /platform:anycpu /optimize+ /langversion:latest `
    /out:StagingEngineConfig.dll `
    /reference:"<KSP>\KSP_x64_Data\Managed\mscorlib.dll" `
    /reference:"<KSP>\KSP_x64_Data\Managed\Assembly-CSharp.dll" `
    /reference:"<KSP>\KSP_x64_Data\Managed\UnityEngine.CoreModule.dll" `
    ... ShipEngineOp\*.cs
```

Two things to watch:

1. A binary without a **Win32 file-version resource** makes KSP's plugin loader throw `ArgumentNullException` inside `AssemblyLoader.LoadPluginInfo`, which looks like a hang. A normal csproj build adds it; a hand-rolled `csc` build needs it added.
2. Keep the `TargetFramework` attribute in `AssemblyInfo.cs`; its absence can also upset plugin detection.

## Known limitations

- Tanks of the same propellant are assumed to share one wet/dry ratio; variable-ratio tanks skew the result.
- Unrecognised mod propellants (notably some RealFuels ones) show a ratio of 1 and are missing from the charts.
- Multi-mode engines (e.g. RAPIER) are computed on their first mode only.
- Engines whose Isp varies continuously with conditions are unsupported.
- Solid-fuel engines take part in neither the curves nor automatic selection.

## Version

Current release: [v2.2.1](https://github.com/QUNIXNG/ShipEngineOp/releases/tag/v2.2.1), assembly version `2.2.1.0`.

## License and provenance

Upstream: [BComFly/ShipEngineOp](https://github.com/BComFly/ShipEngineOp) (2.0.2). CKAN metadata lists this mod as MIT, but the upstream repository carries no LICENSE file; confirm terms with the original author before redistributing or using commercially.
