# Cross-Tab Hoppers / 跨页料斗

A Probably Stolen mod. Hoppers treat every tab of their container as one inventory. Intake filters accept item tags alongside individual items.

## Filter by tag

Open an intake and choose **Only the allow list** or **Everything except the blacklist**. Click a colored tag in the rows below the filter settings. Scroll or type in **Find a tag** to narrow the choices. Click the same tag again or its entry in the list to remove it. **Add items** still picks individual items.

An item matches if its exact kind or any of its types is listed. For example, select **Food** once and the first Instant Ramen you receive will match. An item matching several rules still counts once. **Move everything** ignores the list without clearing it. **Copy settings** and **Paste settings** include the tags.

The mod saves tag choices on each intake, separately from its ordinary item list. If you disable the mod, only the individual items stay active. An allow list containing only tags then moves nothing, and a blacklist containing only tags blocks nothing. Re-enabling restores the saved tags. Other mods that replace the hopper filter or window may conflict.

## Choose which tags appear

Open **Mods → Cross-Tab Hoppers → Settings**. Under **Show in hopper**, click anywhere on a tag to switch it between included (colored with a check) and hidden (muted with a tag icon). **Reset** selects all 27 routing tags. Click **Apply** to save across runs and update open intakes, or close without applying to discard edits. Hiding a tag removes it from the picker and search results. Existing rules keep working until you remove them from the intake's list.

Food, Household Good, Medical, Water, Weapon, Material, Modules, Energy Cell (batteries) and Tool come first in both lists. Both menus sort other types by their translated names and group the three restriction levels in numerical order.

The settings menu always lists Restricted I, II and III. The hopper shows an enabled level only while the current save has an active permit at that level. No matching item needs to be in stock. Contraband stays a separate choice. The mod never grants permits or changes an item's status.

Use broad tags to sort incoming purchases into storage. For example, **Food** includes snack bars and **Ammunition** separates rounds from guns and attachments. For a machine that needs a particular input, use **Add items**. Both Junk and Scrap Metal carry the **Junk** tag, so pick the individual item when routing one to a furnace.

Starting with 1.2.2, the picker offers 24 regular tags plus the three permit levels. The 34 retired tags no longer appear in settings or search. An older intake that already uses one still shows its rule and matches it as before. Once you remove that rule, you cannot select it again in the picker.

Preferences live in `%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModConfigs\cross_tab_hoppers.json` on Windows.

## How tabs work

In vanilla, each tab of an expanded Storage Bay (and each tab of the HyperTech Bay) is a separate grid, and a hopper only sees the tab it sits in. With this mod:

- An **Intake Hopper** pulls matching items from its own tab first, then checks the other tabs in order. "Keep N" counts each item kind across the whole container.
- An **Outlet Hopper** fills its own tab first. When that tab is full, it fills the container's other tabs in tab order.
- An intake set to **run on add** also fires when an item lands in any other tab of its container.
- Overflow routing (an item that does not fit its grid, such as harvest output) asks intakes in every tab and spills across the outlet's tabs.
- When the intake and the outlet sit in **the same container** (for example tab 1 → tab 2 sorting), the vanilla tab-to-tab move is kept, so existing sorting setups keep working.
- Single-tab containers use the game's transfer logic with the same tag filters.

## License

The mod's source code is available under the [MIT License](LICENSE). The license excludes game content shown in the Workshop screenshots.

## Build and install

Requires the .NET SDK 6 or later.

1. Copy `local.props.example` to `local.props` and set `GameDir` to the folder holding `Probably Stolen.exe`. You can pass `-p:GameDir=...` or set the `PROBABLY_STOLEN_DIR` environment variable instead.
2. Run `dotnet build -c Release`. The build copies `CrossTabHoppers.dll` and `manifest.xml` to `<GameDir>/Mods/CrossTabHoppers/`.
3. Start the game, enable **Cross-Tab Hoppers** in the Mods menu, and restart.

## How it works

[TagFilters.cs](src/TagFilters.cs) merges type rules with item IDs in memory and separates them when writing the intake. The game keeps its original `HOPPER_FILTER_STRING`. Only the mod reads `CROSS_TAB_HOPPERS_TYPES_STRING`. The `Passes` patch checks the item's current types during transfers and overflow. [TagPanel.cs](src/TagPanel.cs) adds the search and tag rows above the existing removable chips.

[HopperPatches.cs](src/HopperPatches.cs) handles cross-tab transfers.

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
2. runs fifteen scenarios including a transfer for every selectable tag, a retired rule, search, saving and copying rules, compact settings layout, preferences and permit changes, and captures the settings menu and both selection layouts,
3. deletes that save slot, restores the save-index counters a new game bumps (`totalRunCount`, `totalPlayTimeSeconds`, `slotIdGenerator`), writes `results.txt` and quits.

The script prints the results, then checks that every existing save file is byte-identical and the save index is unchanged. It copies your saves to a temp folder first and keeps that copy only if the check fails. Exit code 0 means all scenarios passed. Starting a new game also fires the game's own new-game analytics event; that is the one side effect the test cannot undo.

The test mod does nothing without the trigger and needs no `dev.txt`. Run the script once to install it. Activate **Cross-Tab Hoppers Tests (dev only)** and **Cross-Tab Hoppers** in the Mods menu. The test mod uses `files` for three local screenshots and throwaway slot cleanup. The runner restores the original tag preferences after testing Apply and Reset. The gameplay mod needs no capabilities. Turn on **Developer mode** for both to load rebuilt DLLs without a new approval, then quit.

`python tests/run_e2e.py --demo` uses the same throwaway-game flow to open a five-tab Storage Bay with an Outlet Hopper for the Workshop preview image; [docs/workshop/page.md](docs/workshop/page.md) has the steps. [docs/workshop/PUBLISHING.md](docs/workshop/PUBLISHING.md) covers publishing to the Steam Workshop.

With the main mod disabled, only the single-tab and same-container scenarios should pass.

## Logs

The test run saves `settings.png`, `intake.png` and `compact.png` in `%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\ModData\cross_tab_hoppers_test\`.

- `%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\Player.log` (previous session: `Player-prev.log`): the `[ModLoader]` load result, the mod's startup line `Hoppers now reach every tab of their container.`, and stack traces for any exception thrown by a patch.
- `mod-audit.log` in the same folder: the loader's record of the mod's version, trust state, capabilities and hash at each start.
- A managed exception in a patch does not crash the game; its stack trace goes to `Player.log`. Where Unity's crash handler (`UnityCrashHandler64.exe`) puts native crash dumps for this game is not verified; Unity's default is `%TEMP%\Questing Goose Studio\Probably Stolen\Crashes`, which does not exist on this machine yet.
