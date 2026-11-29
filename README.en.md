# Ship Engine Optimization

A Kerbal Space Program 1.12.5 editor mod: given the payload, a target Δv, and a target thrust-to-weight ratio, it picks the **lightest** engine configuration and staging plan.

```
In-game name: Ship Engine Optimization
Install as:   GameData/StagingEngineConfig
Assembly:     StagingEngineConfig.dll (v2.0.2)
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
- **Read the current craft** — pull stage count, per-stage Δv / TWR / mass and the payload straight from the editor.
- **Per-stage comparison table** — each row shows "current → optimised", with the total vessel mass change at the bottom.
- **Vacuum / atmospheric per stage** — each stage chooses vacuum Isp or sea-level TWR independently.
- **TWR lock** — pin a stage's own TWR target so the global "per-stage TWR" switch does not unify it.
- **Fuel mass-ratio config** — wet/dry ratios per propellant live in a config file.

## Install

1. Close the game.
2. Copy the `StagingEngineConfig` folder into `Kerbal Space Program/GameData/`.
3. Start the game, enter the VAB or SPH, and click the mod icon (`SEO_appIcon`) in the right toolbar.

No hard dependency. With **RealFuels** / **SolverEngines** installed, the matching engine configurations are supported; without them those branches stay off.

## Usage notes

- "Limit dv" and "Limit TWR" are mutually exclusive: the first hits Δv exactly and lets TWR float, the second does the opposite.
- **Automatic staging optimisation** only works in "Limit dv" mode and unifies the selected stages' TWR target and atmospheric condition to the lowest-numbered stage. Do not use it for planning when stages run under different conditions.
- Optimisation **actively removes stages** to find a cheaper plan. If you dislike the result, edit it by hand or blacklist engines.
- Stage splitting ignores decoupler mass. For a closer estimate: split first, enter the decoupler mass as "extra stage mass", then optimise again.

## Reading the craft

"Read the current craft" uses the game's own `VesselDeltaV`, so nothing is typed by hand:

- **Payload mass** — every part above the top engine's tank (capsule, chutes, science, service module), measured by `MeasurePayloadMass`; the "load from editor" button uses the same routine, so the two numbers always agree.
- **Per-stage data** — vacuum Δv, sea-level Δv, TWR, vessel mass at ignition, and that stage's engines.
- **Comparison table** — ordered top of the rocket first, each row `stage | Δv | TWR | mass | engines`, cells written as `current → optimised`.

Per-stage switches:

| Switch | Effect |
|---|---|
| Vacuum / atmosphere | Compute with vacuum Isp or sea-level TWR; blue = vacuum, amber = atmosphere |
| Lock | Keep this stage's own TWR target; with the global "per-stage TWR" switch off, only locked stages are exempt from unification |

A "target total Δv" box redistributes the whole vessel's Δv against whatever you type; "use current craft Δv" adopts the measured value.

Candidate filter:

- solid-fuel engines are excluded (`SolidFuel`);
- air-breathing engines are excluded (`IntakeAir` — no thrust in vacuum);
- engines that can only be radially attached, with no stack node, are excluded (`attachRules.allowStack = false`, e.g. Mk-55, Twitch).

Every stage gets at least **30 m/s**, so the optimiser cannot turn a stage into dead weight flying a few metres per second.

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

`Localization/` ships `en-us.cfg`, `zh-cn.cfg`, and `ru.cfg` — 104 `#LOC_SHIPENGOP_*` entries. A new language is a copy of one file with the same keys translated.

## What this fork changes

**`0b628fe` — read the craft and fix the per-stage mass model**

- New `SEO_ShipReader.cs`: reuse the game's `VesselDeltaV` instead of estimating Δv independently.
- The mass recursion becomes the rocket-equation form `W = (P+E)·R·(1−a) / (1−R·a)` with `a = 1/(wet-dry ratio − 1)` and `R = exp(Δv/(g0·Isp))`, rejecting physically impossible configurations where `R·a ≥ 1`.
- The payload chain is solved bottom-up: the top stage's payload is measured from the craft, lower stages inherit the stage above, the top stage is no longer overwritten by the chain, and explosive values are refused outright (above 1,000,000 t the plan is infeasible).
- Candidate pool excludes solid, air-breathing, and radial-only engines; each stage gets a 30 m/s floor.
- Per-stage vacuum/atmosphere switching, TWR lock, the comparison table, and the target total Δv box.

**`c519530` — replace random PSO with a deterministic optimiser**

Upstream 2.0.2 allocates Δv with a random particle swarm (50 particles × up to 1000 iterations): the same craft can yield different plans, and a single run may take tens of thousands of objective evaluations. This fork instead:

- **Deterministic search** from four starting plans (current / uniform / increasing / decreasing), pairwise golden-section line searches plus repeated sweeps until no improvement — same input, same output.
- **Objective cache** keyed by the allocation vector.
- **Engine data cache** for part lookups, atmospheric pressure, and per-engine Isp/thrust.
- **PSO kept as a fallback**: if the new optimiser throws, the original runs, so the feature never dies from an algorithm bug.
- Fixed the final stage's Δv going negative — clamped and re-settled.

Offline tests (synthetic objectives, 2–8 stages) need 72–7,030 evaluations, an order of magnitude below the ~50,000 worst case; more stages, bigger gain.

**`372b9cb` — number stages like the game and drop stale results**

- Stage numbers follow the game's real stage indices (`VesselDeltaV.WorkingStageInfo.stage`, which skips numbers like 5/3/1), top stage first.
- Optimisation results are validated by signature (`resultSignature`) instead of a one-shot flag, so a closing cache refresh cannot present a stale result as fresh.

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

Documentation release `v2.0.3`; the assembly stays at 2.0.2 — this release changes documentation only.

## License and provenance

Upstream: [BComFly/ShipEngineOp](https://github.com/BComFly/ShipEngineOp) (2.0.2). CKAN metadata lists this mod as MIT, but the upstream repository carries no LICENSE file; confirm terms with the original author before redistributing or using commercially.
