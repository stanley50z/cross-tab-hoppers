# Steam Workshop page plan

Ready-to-use metadata and asset specs for the Steam Workshop item page (Probably Stolen, App ID `4348910`).

## Title

```text
Cross-Tab Hoppers / 跨页料斗
```

Matches `<Name>` in [manifest.xml](../../manifest.xml) and follows the bilingual `"English / 中文"` title pattern common on app `4348910`'s Workshop (for example `Item Details / 物品详情`, `Machine Status Badges`, `Better Box Selection`). Length is 32 UTF-8 bytes, well within Steam's 128-byte `k_cchPublishedDocumentTitleMax` limit ([ISteamRemoteStorage](https://partner.steamgames.com/doc/api/ISteamRemoteStorage)).

## Short summary line

Use for release notes, social posts, or thumbnail subtitle text (Steam Workshop pages themselves do not have a separate tagline field beyond title and description):

- **EN:** Hoppers work across every tab of their container instead of only the tab they sit in.
- **ZH:** 让料斗作用于所在容器的所有分页，而不仅仅局限于自身所在的分页。

## Description

Full Steam BBCode lives in [description.bbcode](description.bbcode), English first then Simplified Chinese. Uses only standard Steam BBCode tags (`[h2]`, `[b]`, `[list]`, `[olist]`, `[*]`, `[url]`, `[hr][/hr]`) verified against [Steam Formatting Help](https://steamcommunity.com/comment/Recommendation/formattinghelp).

## Tags

App `4348910`'s live Workshop browse page ([steamcommunity.com/workshop/browse/?appid=4348910](https://steamcommunity.com/workshop/browse/?appid=4348910)) exposes a single flat `declared_tags` list of over 100 community/author-submitted tags rather than a fixed developer-curated category tree (17 of 20 locally inspected Workshop mods for this game have no tags at all).

Chosen tags (exact spellings from app `4348910`'s live `declared_tags`):

- `Mod`
- `Quality of Life`
- `Gameplay`
- `Storage`
- `Automation`

**Note on applying tags:** Valve's `workshop_build_item` documentation does not define a `tags` key in the `.vdf` ([Steamworks Workshop Implementation](https://partner.steamgames.com/doc/features/workshop/implementation)). Check the right-hand author sidebar on the Workshop web page after your first upload to see if Steam lets you apply tags there; whether app `4348910` exposes a web tag editor to item authors could not be verified without logging in and uploading an item.

## Visibility recommendation

- **First upload:** `2` (Hidden / Private) in [item.vdf](item.vdf). Subscribe from the publishing account, move the local `Mods\CrossTabHoppers\` folder aside, and verify the downloaded Workshop item loads cleanly in-game.
- **Release:** Change to `0` (Public) on the Steam Workshop web page once the hidden test passes.

(Reference: `0` = Public, `1` = Friends Only, `2` = Private/Hidden, `3` = Unlisted per [ISteamRemoteStorage](https://partner.steamgames.com/doc/api/ISteamRemoteStorage).)

## Changelog entry for 1.0.0

For `changenote` in `item.vdf`:

```text
1.0.0 - Initial release: Intake and Outlet Hoppers work across all tabs of expanded Storage Bays and the Hypertech Storage Bay, including "Keep N of each item kind" totals, "Also run whenever an item is added", and overflow. Intake and outlet in the same container keep the vanilla tab-to-tab move.
```

## Preview image and screenshots

### Primary preview image: [preview.png](preview.png)

A five-tab Storage Bay with an Outlet Hopper in tab 1, arrows from the hopper to tabs 2-5, and the caption "Hoppers work across tabs" / 料斗可以跨页. The capture came from the game running in Chinese, so the script repaints the tab labels (第1页..第5页) as plain numbers 1-5. 1280x720 PNG, about 200 KB (Steam rejects preview files of 1 MB or more with `k_EResultLimitExceeded`; see [ISteamUGC](https://partner.steamgames.com/doc/api/ISteamUGC)).

16:9 needs no safe area: the Workshop browse grid requests thumbnails at 322x181 with `ima=fit&letterbox=true` (checked on the [browse page](https://steamcommunity.com/workshop/browse/?appid=4348910)), and the in-game Mods menu fits the image into a 16:9 panel (`ModUIManager.ApplyPreview`).

To rebuild it:

1. `python tests/run_e2e.py --demo` opens the scene in a throwaway game (no player save is used or changed).
2. Capture the game screen at 4K, save the bay window (top-left, 736x900 at 4K) as `assets/bay-window.png` and the whole screen downscaled to 1280x720 as `assets/store-background.png`, then create the `demo-done.flag` the script names so the game cleans up and quits.
3. `uv run --with pillow python docs/workshop/make_preview.py` writes `preview.png`. Positions of the hopper and tabs are constants at the top of the script, in game pixels.

### Screenshots (upload via "Add/edit images & videos" on the Workshop page)

- **Format and size:** PNG or JPG at `1920x1080` or `1280x720` (16:9). Keep each file under 2 MB (exact web-uploader size cap is not stated in Valve's public `ISteamUGC` docs; community reports cite 2 MB to 5 MB for web screenshot uploads, while API additional previews require under 1 MB).
- **Shot 1 — Cross-tab intake and "Keep N":** Two expanded Storage Bays open side by side. The source bay has an Intake Hopper in tab 1 with items sitting in tab 2 (and tab 2 visible), showing items moving to the target bay while leaving the container-wide `Keep N` count intact.
- **Shot 2 — Outlet tab spillover:** Target expanded Storage Bay with tab 1 full (containing the Outlet Hopper) and tab 2 receiving the remaining transferred items in tab order.
- **Shot 3 — Same-container sorting preserved (optional):** One expanded Storage Bay with an Intake Hopper in tab 1 and an Outlet Hopper in tab 2, showing that intra-container tab-to-tab sorting still behaves like vanilla.
