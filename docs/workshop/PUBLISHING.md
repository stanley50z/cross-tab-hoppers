# Publishing Cross-Tab Hoppers to Steam Workshop

Probably Stolen has no in-game Workshop uploader. Mods are published and updated with Valve's `steamcmd` CLI using a `.vdf` item file ([ModdingGuide.md#publishing-with-steamcmd](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#publishing-with-steamcmd)).

## Prerequisites

- A Steam account that owns Probably Stolen (App ID `4348910`).
- [SteamCMD](https://developer.valvesoftware.com/wiki/SteamCMD) installed locally.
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
   - No hard flags, no `DEPRECATED` line, and no `from December 10, 2026` findings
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

## 3. First upload (hidden)

1. Copy [item.vdf](item.vdf) to a working copy outside git (or plan to keep `publishedfileid` updated in it without committing personal paths).
2. Edit the working `.vdf`:
   - Set `"contentfolder"` to the absolute path of your staging folder (double backslashes on Windows, e.g. `C:\\staging\\CrossTabHoppers`).
   - Set `"previewfile"` to the absolute path of `docs\workshop\preview.png` in your checkout.
   - Leave `"publishedfileid"` as `"0"` to create a new Workshop item.
   - Leave `"visibility"` as `"2"` (Hidden / Private) for the first test upload.
   - The template has no `"description"` key on purpose: step 4 pastes the BBCode on the web page. If you prefer to upload it with steamcmd, add a `"description"` key holding the text of [description.bbcode](description.bbcode) with every `"` escaped as `\"`.
3. Run SteamCMD (pass only your username so SteamCMD prompts for your password and Steam Guard code interactively, and never store credentials in `.vdf` or shell history):

```powershell
steamcmd +login <your_steam_account> +workshop_build_item "C:\path\to\working\item.vdf" +quit
```

When upload succeeds, SteamCMD prints the new item ID and writes it into `"publishedfileid"` in your `.vdf`. Save that ID for all future updates.

Upload logs live at `<SteamCMD>\workshopbuilds\depot_build_4348910.log` ([Steamworks Workshop Implementation](https://partner.steamgames.com/doc/features/workshop/implementation)).

## 4. Finish the Workshop page on Steam

Open `https://steamcommunity.com/sharedfiles/filedetails/?id=<publishedfileid>` while signed in to the publishing account:

1. Click **Edit title & description** and paste the full BBCode from [description.bbcode](description.bbcode).
2. Click **Add/edit images & videos** and upload the screenshots described in [page.md](page.md#preview-image-and-screenshots).
3. Check whether the right sidebar offers a tag editor and apply tags if available (see [page.md](page.md#tags)).

## 5. Test the Workshop copy locally

A local folder in `<GameDir>\Mods\` with the same `<ID>` (`cross_tab_hoppers`) overrides any subscribed Workshop copy, and `dotnet build -c Release` automatically writes to `<GameDir>\Mods\CrossTabHoppers\` ([ModdingGuide.md#steam-workshop](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#steam-workshop)).

To verify the real Workshop download as a player sees it:

1. Temporarily move `<GameDir>\Mods\CrossTabHoppers\` out of `Mods\` (and deactivate or move `CrossTabHoppersTest` if installed).
2. Subscribe to your hidden item on Steam and wait for Steam to download it to `steamapps\workshop\content\4348910\<publishedfileid>\`.
3. Launch Probably Stolen and open the Mods menu.
4. Confirm **Cross-Tab Hoppers / 跨页料斗** appears with the Steam icon, shows the Workshop preview image, displays no `<GameVersions>` warning, activates without a capability prompt, and loads cleanly after restart.

When you later return to local development by restoring `<GameDir>\Mods\CrossTabHoppers\`, the local copy takes precedence again without unsubscribing. On the first launch after switching from Workshop to local, the Mods menu shows `"Not loaded: changed since you approved it (it now comes from a different place than the approved copy)"`. Click **Review and enable** once; **Developer mode** then reappears for the local copy (Workshop copies never have Developer mode) ([ModdingGuide.md#developer-mode](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#developer-mode)).

## 6. Make it public

Once the hidden Workshop copy loads and works in-game, change visibility to **Public** on the Steam Workshop item page (or set `"visibility" "0"` in the `.vdf` and upload).

## 7. Updating the mod later

1. Bump `<ModVersion>` in [manifest.xml](../../manifest.xml), and add or update `<GameVersions>` if targeting a new game update.
2. Rebuild with `dotnet build -c Release`, run `mod-scan cross_tab_hoppers` and `python tests/run_e2e.py`, and copy the new `CrossTabHoppers.dll` and `manifest.xml` into your clean staging folder.
3. In your working `.vdf`:
   - Keep `"appid"` (`"4348910"`) and `"publishedfileid"` (the saved item ID).
   - Update `"changenote"` with the release summary.
   - Omit `"title"`, `"description"`, `"visibility"`, and `"previewfile"` if you manage them on the Steam web page and do not want SteamCMD to overwrite them. Valve's docs note that `workshop_build_item` updates only the keys present in the `.vdf` ([Steamworks Workshop Implementation](https://partner.steamgames.com/doc/features/workshop/implementation)).
4. Run:
   ```powershell
   steamcmd +login <your_steam_account> +workshop_build_item "C:\path\to\working\item.vdf" +quit
   ```

Subscribers receive the update automatically. Because this mod keeps `<Capabilities />` empty, players who already approved it do not have to re-approve updates unless a future update adds a capability ([ModdingGuide.md#what-players-see](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#what-players-see)).

## Game and Steam rules relevant to this mod

- **No in-mod Workshop API calls.** Mods must never call `SteamUGC` write methods (`CreateItem`, `StartItemUpdate`, `SubmitItemUpdate`, etc.); the scanner refuses them and the runtime stops the mod. Publish with `steamcmd` only ([ModdingGuide.md#hard-refusals](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#hard-refusals)).
- **Required manifest fields and ID format.** `manifest.xml` must sit at the root of the Workshop folder with `<ID>` (ASCII letters, digits, `_`, `-`, `.`, max 64 chars, not starting with `.`), `<Assemblies>` listing every DLL in the folder, and `<Capabilities />` ([README.md#create-your-manifestxml](https://github.com/dragonpan2/probably-stolen-modding/blob/main/README.md#create-your-manifestxml)).
- **No bundled game or framework DLLs.** Shipping `0Harmony.dll`, `Assembly-CSharp.dll`, `UnityEngine*.dll`, or any unlisted DLL causes a hard refusal ([ModdingGuide.md#hard-refusals](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#hard-refusals)).
- **Whole-folder scanning.** Workshop folders are scanned in full (unlike local `Mods/` folders, dotfiles such as `.git` are not skipped). Scripts, executables, archives, and source art files trigger refusals ([ModdingGuide.md#capabilities-and-the-scanner](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#capabilities-and-the-scanner)).
- **Capabilities and verification.** Cross-Tab Hoppers declares `<Capabilities />` and uses `ModReflect` for private `HopperHelper` methods, so it avoids the deprecated capabilities (`reflection-external`, `native`, `dynamic-code`, `threads`) that the `1.0.1` / December 10, 2026 update refuses ([APIChanges.md](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.md)). Note that the developers withdrew the planned mandatory verification queue for `files`/`network` mods in `100-Rev14`; the remote signed `trust-list.json` is still used for emergency blocks and optional verified entries ([APIChanges.md](https://github.com/dragonpan2/probably-stolen-modding/blob/main/APIChanges.md)).
- **GameVersions.** The Mods menu matches `<GameVersions>` against the dotted game version (`1.0.1` covers every `1.0.1.x` revision). Open-ended ranges like `1.0+` or `*` show red; mismatches are warnings only and never block loading ([ModdingGuide.md#game-versions](https://github.com/dragonpan2/probably-stolen-modding/blob/main/ModdingGuide.md#game-versions)).
- **Code of Conduct.** Describe behavior accurately, disclose save or gameplay changes, and do not redistribute game assets or hidden unreleased content ([CodeOfConduct.md](https://github.com/dragonpan2/probably-stolen-modding/blob/main/CodeOfConduct.md)).
- **Steamworks limits.** Preview image must be JPG, PNG, or GIF and strictly under 1 MB ([ISteamUGC](https://partner.steamgames.com/doc/api/ISteamUGC)). Title limit is 128 bytes (`k_cchPublishedDocumentTitleMax`), description limit is 8,000 bytes (`k_cchPublishedDocumentDescriptionMax`), and visibility values are `0` Public, `1` Friends Only, `2` Private/Hidden, `3` Unlisted ([ISteamRemoteStorage](https://partner.steamgames.com/doc/api/ISteamRemoteStorage)).
