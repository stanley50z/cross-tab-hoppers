# Publishing Cross-Tab Hoppers to Steam Workshop

Publish [Cross-Tab Hoppers](https://steamcommunity.com/sharedfiles/filedetails/?id=3854637658) with the desktop uploader described in `tools/README.md` in the Probably Stolen Mods library. Run the build commands in this repository and the uploader commands from the library root.

## Prerequisites

- A Steam account that owns Probably Stolen (App ID `4348910`).
- A signed-in Steam desktop client and 64-bit Python 3.11 or later on Windows.
- The [Steam Workshop Legal Agreement](https://steamcommunity.com/sharedfiles/workshoplegalagreement) accepted once on that Steam account (required before an item can become public).
- .NET SDK 6.0 or later, with `local.props` (or `PROBABLY_STOLEN_DIR` / `-p:GameDir=...`) pointing to the folder holding `Probably Stolen.exe`.
- The preview image [preview.png](preview.png) (1280x720, under 1 MB; [page.md](page.md#preview-image-and-screenshots) says how to rebuild it).

## 1. Build and run the mod scanner

Build a Release DLL from the repository root:

```powershell
dotnet build -c Release
```

This produces `bin\Release\netstandard2.1\CrossTabHoppers.dll` and copies `CrossTabHoppers.dll` plus `manifest.xml` into `<GameDir>\Mods\CrossTabHoppers\`.

Before uploading, check the built mod with the game's own scanner:

1. Place an empty `dev.txt` next to `Probably Stolen.exe` to enable the F8 debug console ([ModdingGuide.md#turning-the-tools-on-with-devtxt](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#turning-the-tools-on-with-devtxt)).
2. Start the game, open the console with `F8`, and run:
   ```text
   mod-scan cross_tab_hoppers
   ```
3. Confirm the output shows:
   - `declared`: none (`<Capabilities />`)
   - `detected`: none
   - No scanner errors, `HARD FLAGS` or `UNDECLARED` findings
   - No unlisted DLLs in the folder
   - `<GameVersions>` matching the running `1.0.1.x` build
4. Run `python tests/run_e2e.py` if code changed since the last test run.

## 2. Prepare a clean upload folder

Never point `contentfolder` at this repository root or at `bin\Release\netstandard2.1\`. The game's scanner checks every file in a Workshop item folder, including hidden folders like `.git`, and refuses unlisted DLLs, scripts, executables, and archive/source-art formats ([ModdingGuide.md#capabilities-and-the-scanner](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#capabilities-and-the-scanner)). Never include anything from `tests/InGameTest/` (that dev-only test mod declares the `files` capability).

Create a staging directory outside the repository (or in a scratch folder outside git) containing only these two files at its root:

```text
CrossTabHoppers/
├── CrossTabHoppers.dll   (from bin\Release\netstandard2.1\CrossTabHoppers.dll)
└── manifest.xml          (from repo root)
```

Do not include `CrossTabHoppers.deps.json`, `0Harmony.dll`, `Assembly-CSharp.dll`, `UnityEngine*.dll`, `.git/`, `src/`, or `tests/`.

Optional: placing `preview.png` inside the staging folder is allowed by the scanner and acts as an offline fallback in the Mods menu, though online players see the `previewfile` uploaded to Steam instead ([ModdingGuide.md#steam-workshop](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#steam-workshop)). Keeping `preview.png` outside the staging folder keeps the uploaded content folder minimal.

## 3. Preview an update

Use the published ID `3854637658`. From the library root, set `$stage` to the clean directory from step 2 and `$note` to the release summary.

```powershell
python tools/workshop.py 3854637658 --content "$stage" --note "$note"
```

## 4. Update the listing

Include only the fields that changed. Use `--cover` for [preview.png](preview.png), `--description` for [the listing](description.bbcode) and one `--image` per screenshot. Review the public text and images before adding `--submit` to the authorized command.

```powershell
python tools/workshop.py 3854637658 --verify "$stage"
```

Check the public listing separately. The desktop client records transfers in `logs/workshop_log.txt` under its installation directory.

## 5. Test the Workshop copy locally

A local folder in `<GameDir>\Mods\` with the same `<ID>` (`cross_tab_hoppers`) overrides any subscribed Workshop copy, and `dotnet build -c Release` automatically writes to `<GameDir>\Mods\CrossTabHoppers\` ([ModdingGuide.md#steam-workshop](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#steam-workshop)).

To verify the real Workshop download as a player sees it:

1. Temporarily move `<GameDir>\Mods\CrossTabHoppers\` out of `Mods\` (and deactivate or move `CrossTabHoppersTest` if installed).
2. Subscribe to the item on Steam and wait for Steam to download it to `steamapps\workshop\content\4348910\<publishedfileid>\`.
3. Launch Probably Stolen and open the Mods menu.
4. Confirm **Cross-Tab Hoppers / 跨页料斗** appears with the Steam icon, shows the Workshop preview image, displays no `<GameVersions>` warning, activates without a capability prompt, and loads cleanly after restart.

When you later return to local development by restoring `<GameDir>\Mods\CrossTabHoppers\`, the local copy takes precedence again without unsubscribing. On the first launch after switching from Workshop to local, the Mods menu shows `"Not loaded: changed since you approved it (it now comes from a different place than the approved copy)"`. Click **Review and enable** once; **Developer mode** then reappears for the local copy (Workshop copies never have Developer mode) ([ModdingGuide.md#developer-mode](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#developer-mode)).

## 6. Updating the mod later

Bump `<ModVersion>` in [manifest.xml](../../manifest.xml) and update `<GameVersions>` when targeting a new game version. Repeat the build, scanner, staging and verification steps with the existing ID. Omit `--visibility` to keep the current visibility.

## Game and Steam rules relevant to this mod

- **No in-mod Workshop API calls.** Mods must never call `SteamUGC` write methods (`CreateItem`, `StartItemUpdate`, `SubmitItemUpdate`, etc.); the scanner refuses them and the runtime stops the mod. Publish from the separate author tool ([ModdingGuide.md#hard-refusals](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#hard-refusals)).
- **Required manifest fields and ID format.** `manifest.xml` must sit at the root of the Workshop folder with `<ID>` (ASCII letters, digits, `_`, `-`, `.`, max 64 chars, not starting with `.`), `<Assemblies>` listing every DLL in the folder, and `<Capabilities />` ([README.md#create-your-manifestxml](https://github.com/dragonpan2/probably-stolen-modding/blob/main/README.md#create-your-manifestxml)).
- **No bundled game or framework DLLs.** Shipping `0Harmony.dll`, `Assembly-CSharp.dll`, `UnityEngine*.dll`, or any unlisted DLL causes a hard refusal ([ModdingGuide.md#hard-refusals](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#hard-refusals)).
- **Whole-folder scanning.** Workshop folders are scanned in full (unlike local `Mods/` folders, dotfiles such as `.git` are not skipped). Scripts, executables, archives, and source art files trigger refusals ([ModdingGuide.md#capabilities-and-the-scanner](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#capabilities-and-the-scanner)).
- **Capabilities and verification.** Cross-Tab Hoppers declares `<Capabilities />` and uses `ModReflect` for private `HopperHelper` methods, so it avoids the four capabilities refused in `1.0.1.5` (`reflection-external`, `native`, `dynamic-code`, `threads`) ([APIChanges.md](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.md)). Note that the developers withdrew the planned mandatory verification queue for `files`/`network` mods in `100-Rev14`; the remote signed `trust-list.json` is still used for emergency blocks and optional verified entries ([APIChanges.md](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.md)).
- **GameVersions.** The Mods menu matches `<GameVersions>` against the dotted game version (`1.0.1` covers every `1.0.1.x` revision). Open-ended ranges like `1.0+` or `*` show red; mismatches are warnings only and never block loading ([ModdingGuide.md#game-versions](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#game-versions)).
- **Code of Conduct.** Describe behavior accurately, disclose save or gameplay changes, and do not redistribute game assets or hidden unreleased content ([CodeOfConduct.md](https://github.com/dragonpan2/probably-stolen-modding/blob/main/CodeOfConduct.md)).
- **Steamworks limits.** Preview image must be JPG, PNG, or GIF and strictly under 1 MB ([ISteamUGC](https://partner.steamgames.com/doc/api/ISteamUGC)). Title limit is 128 bytes (`k_cchPublishedDocumentTitleMax`), description limit is 8,000 bytes (`k_cchPublishedDocumentDescriptionMax`), and visibility values are `0` Public, `1` Friends Only, `2` Private/Hidden, `3` Unlisted ([ISteamRemoteStorage](https://partner.steamgames.com/doc/api/ISteamRemoteStorage)).
