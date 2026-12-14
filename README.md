# Cross-Tab Hoppers / 跨页料斗

A Probably Stolen mod. Hoppers treat every tab of their container as one inventory.

In vanilla, each tab of an expanded Storage Bay (and each tab of the HyperTech Bay) is a separate grid, and a hopper only sees the tab it sits in. With this mod:

- An **Intake Hopper** pulls matching items from its own tab first, then checks the other tabs in order. "Keep N" counts each item kind across the whole container.
- An **Outlet Hopper** fills its own tab first. When that tab is full, it fills the container's other tabs in tab order.
- An intake set to **run on add** also fires when an item lands in any other tab of its container.
- Overflow routing (an item that does not fit its grid, such as harvest output) asks intakes in every tab and spills across the outlet's tabs.
- When the intake and the outlet sit in **the same container** (for example tab 1 → tab 2 sorting), the vanilla tab-to-tab move is kept, so existing sorting setups keep working.
- Containers without tabs behave exactly as in vanilla.

The mod stores nothing in saves, so you can turn it off at any time.

## License

The mod's source code is available under the [MIT License](LICENSE). The license excludes game content shown in the Workshop screenshots.

## Build and install

Requires the .NET SDK 6 or later.

1. Copy `local.props.example` to `local.props` and set `GameDir` to the folder holding `Probably Stolen.exe`. You can pass `-p:GameDir=...` or set the `PROBABLY_STOLEN_DIR` environment variable instead.
2. Run `dotnet build -c Release`. The build copies `CrossTabHoppers.dll` and `manifest.xml` to `<GameDir>/Mods/CrossTabHoppers/`.
3. Start the game, enable **Cross-Tab Hoppers** in the Mods menu, and restart.

## How it works

Harmony patches on `HopperHelper`, in [src/HopperPatches.cs](src/HopperPatches.cs):

| Patch | Effect |
| --- | --- |
| `RunUnguarded` prefix | Runs the intake over all source tabs and delivers across all outlet tabs. Falls through to vanilla when both sides have one tab, or both hoppers share a container. |
| `TryRouteOverflow` postfix | Runs only when vanilla failed to place the item; retries with intakes from every tab and spills across outlet tabs. |
| `Watch` postfix | Adds the "run on add" listener to the sibling tabs of an intake's tab. |
| `StorageExpansionHelper.Expand` postfix | Listens to tabs added by an expansion kit. |

[src/ContainerTabs.cs](src/ContainerTabs.cs) finds a grid's sibling tabs through the `MachineryTabs` element in the container's window. The mod calls vanilla's private `HopperHelper.Passes` and `HopperHelper.Schedule` through `ModReflect`, so it needs no capabilities.

After an update, compare `Transfer` with `HopperHelper.RunUnguarded` in the local `../reference/game-src/` extraction. On `1.0.1.5`, both skip pinned items and flush pending auto-blends. The patch counts surplus across tabs and preserves tab order. Check `Watch`, `TryRouteOverflow`, `StorageExpansionHelper.Expand` and the two private delegates as well.

## Testing in game

`python tests/run_e2e.py` runs the regression tests end to end in the real game (Windows). It builds and installs both mods, leaves a trigger file, and launches the game. The dev-only test mod in [tests/InGameTest](tests/InGameTest) then:

1. starts a throwaway new game (Scavenger, intro skipped) in a fresh save slot,
2. spawns storage bays, expansion kits, hoppers and items, and runs eight scenarios,
3. deletes that save slot, restores the save-index counters a new game bumps (`totalRunCount`, `totalPlayTimeSeconds`, `slotIdGenerator`), writes `results.txt` and quits.

The script prints the results, then checks that every existing save file is byte-identical and the save index is unchanged. It copies your saves to a temp folder first and keeps that copy only if the check fails. Exit code 0 means all scenarios passed. Starting a new game also fires the game's own new-game analytics event; that is the one side effect the test cannot undo.

The test mod does nothing without the trigger, and it needs no `dev.txt`. One-time setup per machine, because the game lets only the player approve mods: run the script once (it installs the test mod and stops), activate **Cross-Tab Hoppers Tests (dev only)** and **Cross-Tab Hoppers** in the Mods menu (the test mod asks for the `files` capability, which it uses only to delete its own throwaway slot), turn on **Developer mode** for both so rebuilt DLLs load without a new approval, and quit.

`python tests/run_e2e.py --demo` uses the same throwaway-game flow to open a five-tab Storage Bay with an Outlet Hopper for the Workshop preview image; [docs/workshop/page.md](docs/workshop/page.md) has the steps. [docs/workshop/PUBLISHING.md](docs/workshop/PUBLISHING.md) covers publishing to the Steam Workshop.

With the main mod disabled, only the single-tab and same-container scenarios should pass.

## Logs

- `%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\Player.log` (previous session: `Player-prev.log`): the `[ModLoader]` load result, the mod's startup line `Hoppers now reach every tab of their container.`, and stack traces for any exception thrown by a patch.
- `mod-audit.log` in the same folder: the loader's record of the mod's version, trust state, capabilities and hash at each start.
- A managed exception in a patch does not crash the game; its stack trace goes to `Player.log`. Where Unity's crash handler (`UnityCrashHandler64.exe`) puts native crash dumps for this game is not verified; Unity's default is `%TEMP%\Questing Goose Studio\Probably Stolen\Crashes`, which does not exist on this machine yet.
