using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace CrossTabHoppersTest
{
    // Inert unless tests/run_e2e.py has left a trigger in ModData/cross_tab_hoppers_test/:
    //   run.flag   starts a throwaway new game, runs the scenarios and writes results.txt;
    //   demo.flag  starts a throwaway new game and leaves a five-tab Storage Bay open for a screenshot
    //              until demo-done.flag appears.
    // Either way it then deletes the new save slot, puts the save-index counters back, and quits the game.
    public sealed class TestEntry : IMod
    {
        public const string Id = "cross_tab_hoppers_test";
        public const string TriggerFile = "run.flag";
        public const string DemoTriggerFile = "demo.flag";
        public const string DemoDoneFile = "demo-done.flag";
        public const string ResultsFile = "results.txt";
        internal static ModLog Log;
        private static Func<IEnumerator> pending;

        public void Init(ModManifest manifest)
        {
            Log = new ModLog(manifest);
            pending = Consume(TriggerFile) ? () => Scenarios.RunAll(EndToEnd.Note)
                : Consume(DemoTriggerFile) ? Demo.Show
                : (Func<IEnumerator>)null;
            if (pending == null) return;
            // The loader registers a mod as running only after Init and OnEnable return, and ModHelper refuses
            // coroutines before that. OnModAssetsLoaded fires for this mod once it is registered.
            ModHook.OnModAssetsLoaded += StartWhenLoaded;
        }

        // One run per trigger, even if the game crashes mid-run.
        private static bool Consume(string trigger) =>
            ModHelper.ModDataFileExists(Id, trigger) && ModHelper.DeleteModDataFile(Id, trigger);

        private static void StartWhenLoaded(LoadedMod mod)
        {
            if (mod.Manifest.ID != Id) return;
            ModHook.OnModAssetsLoaded -= StartWhenLoaded;
            if (ModHelper.StartCoroutine(Id, EndToEnd.Run(pending(), pending != Demo.Show)) == null) Log.Log("ABORT the game refused to start the test coroutine");
        }

        public void OnEnable() { }

        public void OnDisable() { }
    }

    internal static class EndToEnd
    {
        private static readonly List<string> lines = new List<string>();

        // Wraps body (the scenarios or the demo) in a throwaway game: start it, run body in the store, clean up.
        public static IEnumerator Run(IEnumerator body, bool checkSettings)
        {
            // The script launches the game without focus; an unfocused Unity player pauses, coroutines included.
            Application.runInBackground = true;
            Note("TRIGGER found; waiting for the main menu");
            yield return WaitFor(() => MainMenuUIController.Instance != null && NewGameData.Instance != null, 120f);
            if (MainMenuUIController.Instance == null)
            {
                Finish("ABORT the main menu never appeared");
                yield break;
            }

            if (checkSettings && ModConfig.HasSettings("cross_tab_hoppers"))
            {
                var mod = ModLoader.Mods.Find(m => m.Manifest.ID == "cross_tab_hoppers");
                var menu = ModConfigWindow.Open(mod);
                yield return null;
                string error;
                try { error = Scenarios.CheckTagLayout(menu); }
                catch (Exception e) { error = e.ToString(); }
                finally { menu?.Close(); }
                if (error != null)
                {
                    Finish("ABORT main menu tag layout: " + error);
                    yield break;
                }
                Note("PASS compact tags in the main menu");
            }
            var index = IndexCounters.Take();
            Note("MENU ready; starting a throwaway Scavenger game");
            StartThrowawayGame();
            yield return WaitFor(StoreReady, 180f);
            if (!StoreReady())
            {
                Finish("ABORT the new game never reached the store");
                yield break;
            }
            yield return new WaitForSecondsRealtime(3f); // let the start-of-run sequence settle

            var slot = PlayerStore.Instance.saveSlotId;
            Note($"STORE throwaway game in save slot {slot}");
            try
            {
                yield return body;
            }
            finally
            {
                SaveFiles.DeleteSlot(slot);
                SaveFiles.IndexDeleteKey("history_" + slot);
                index.Restore();
                Note($"CLEANUP deleted save slot {slot} and restored the save index counters");
                Finish(null);
            }
        }

        // The fields the new-game screens would set, for a plain Scavenger run without intro or hints.
        private static void StartThrowawayGame()
        {
            var data = NewGameData.Instance;
            data.startType = NewGameData.StartType.SCAV;
            data.startScenarioId = "";
            data.skipIntro = true;
            data.disableTutorialHint = true;
            data.endlessMode = false;
            data.difficultyId = "normal";
            data.hardMode = false;
            data.startingPerks.Clear();
            data.saveSlot = -1;
            data.saveFile = null;
            MainMenuUIController.Instance.StartNewGameClick();
        }

        private static bool StoreReady() =>
            SceneManager.GetActiveScene().name == "InventoryScene"
            && PlayerStore.Instance != null && PlayerStore.Instance.saveSlotId >= 0
            && EmporiumEntry.Instance != null && EmporiumEntry.Instance.invElement != null;

        internal static IEnumerator WaitFor(Func<bool> condition, float seconds)
        {
            var deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
        }

        internal static void Note(string line)
        {
            lines.Add(line);
            TestEntry.Log.Log(line);
        }

        private static void Finish(string abort)
        {
            if (abort != null) Note(abort);
            ModHelper.WriteModDataFileText(TestEntry.Id, TestEntry.ResultsFile, string.Join("\n", lines) + "\n");
            Application.Quit();
        }
    }

    // The scene for the Workshop preview image: a Storage Bay expanded to five tabs with an Outlet Hopper in
    // tab 1, its window open. Stays until the capture step writes demo-done.flag (at most 15 minutes).
    internal static class Demo
    {
        public static IEnumerator Show()
        {
            ModHelper.DeleteModDataFile(TestEntry.Id, TestEntry.DemoDoneFile);
            var fixture = new List<GameItem>();
            var bay = Bay.Create(fixture, kits: 2);
            Scenarios.Hopper(bay.Tabs[0], "outlet_hopper");
            bay.Item.contentWindow.Show();
            EndToEnd.Note("DEMO ready: a five-tab Storage Bay with an Outlet Hopper in tab 1 is open");
            yield return EndToEnd.WaitFor(() => ModHelper.ModDataFileExists(TestEntry.Id, TestEntry.DemoDoneFile), 900f);
            ModHelper.DeleteModDataFile(TestEntry.Id, TestEntry.DemoDoneFile);
            Bay.Destroy(fixture);
            EndToEnd.Note("DEMO done");
        }
    }

    // Save-index values a new game bumps (InitialSave and SaveGame). Restored after the throwaway slot is deleted.
    internal sealed class IndexCounters
    {
        private int runCount;
        private float playTime;
        private int slotIdGenerator;

        public static IndexCounters Take() => new IndexCounters
        {
            runCount = SaveFiles.IndexLoad("totalRunCount", 0),
            playTime = SaveFiles.IndexLoad("totalPlayTimeSeconds", 0f),
            slotIdGenerator = SaveFiles.IndexLoad("slotIdGenerator", 0),
        };

        public void Restore()
        {
            SaveFiles.IndexSave("totalRunCount", runCount);
            SaveFiles.IndexSave("totalPlayTimeSeconds", playTime);
            SaveFiles.IndexSave("slotIdGenerator", slotIdGenerator);
        }
    }

    // Each scenario spawns its own storage bays into the store, runs the hoppers the way the game does,
    // checks item counts per tab, and destroys the bays again.
    internal static class Scenarios
    {
        private const string Ware = "metal_ingot";
        private const string Filler = "scrap_metal";

        // A label alone does not make a filter useful. Every offered type must
        // transfer a real item from the installed game, including permit tiers.
        private static readonly Dictionary<string, string> RouteExamples = new()
        {
            ["FOOD"] = "li_eat_snackbar", ["HOUSEHOLD_GOOD"] = "water_filter",
            ["MEDICAL"] = "smelling_salt", ["WATER"] = "bottled_water_premium",
            ["WEAPON"] = "handmade_pistol", ["MATERIAL"] = Ware, ["MODULE"] = "blank_module",
            ["ENERGY_CELL"] = "energy_credit", ["TOOL"] = "screwdriver", ["JUNK"] = "junk",
            ["SEED"] = "nutrifruit_seed", ["FARMING_SUPPLIES"] = "nutrient_tablet",
            ["CHEMICAL_SUPPLIES"] = "common_chemical", ["WATER_PURIFICATION_SUPPLY"] = "water_tablet",
            ["FIREARM"] = "revolver", ["AMMUNITION"] = "small_pistol_ammo", ["GUN_MOD"] = "silencer",
            ["MELEE_WEAPON"] = "kitchen_knife", ["MODDABLE"] = "handmade_pistol",
            ["SUBSTANCE"] = "red_beer", ["ALCOHOL"] = "nudka", ["NARCOTIC"] = "dream_dust",
            ["ACCESS_CARD"] = "sec_keycard", ["CONTRABAND"] = "small_pistol_ammo",
            ["RESTRICTED_1"] = "small_pistol_ammo", ["RESTRICTED_2"] = "small_pistol_ammo_p",
            ["RESTRICTED_3"] = "smg"
        };

        public static IEnumerator RunAll(Action<string> note)
        {
            var failures = 0;
            var total = 0;
            void Report(string name, string error)
            {
                total++;
                if (error != null) failures++;
                note(error == null ? $"PASS {name}" : $"FAIL {name}: {error}");
            }
            void Run(string name, Func<string> scenario)
            {
                string error;
                try { error = scenario(); }
                catch (Exception e) { error = "exception: " + e; }
                Report(name, error);
            }

            Run("single-tab containers behave as vanilla", SingleTabControl);
            Run("intake pulls from every tab of its container", IntakePullsAllTabs);
            Run("intake takes all item kinds from its own tab first", IntakePrioritizesOwnTab);
            Run("outlet spills into the other tabs when its tab is full", OutletSpillsAcrossTabs);
            Run("keep counts the whole container", KeepCountsContainerTotal);
            Run("intake and outlet in the same container keep vanilla tab-to-tab moves", SameContainerStaysVanilla);
            Run("overflow from one tab is routed through an intake in another tab", OverflowUsesSiblingIntake);
            Run("tags survive save and paste, including a later delivery", PersistentTypes);
            Run("blacklist and overflow use the same tag rules across tabs", TypeOverflow);
            Run("every selectable tag routes a real game item", RouteEachType);
            Run("retired snack rule still works and can be removed", RetiredRule);

            StoreUIManager.Instance.controlHintOverlay.SetActive(false);
            var mod = ModLoader.Mods.Find(m => m.Manifest.ID == "cross_tab_hoppers");
            var settings = ModConfigWindow.Open(mod);
            if (settings != null)
            {
                settings.Get("reset").button.onClick.Invoke();
                settings.Get("apply").button.onClick.Invoke();
                yield return null;
                Run("compact settings wrap, toggle, reset and discard", () => CheckTagLayout(settings));
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(ModHelper.GetModDataFolder(TestEntry.Id), "settings.png"));
                yield return null;
                settings.Close();
            }

            var uiFixture = new List<GameItem>();
            string uiError = null;
            CustomUIWindow window = null;
            GameItem uiIntake = null;
            try
            {
                var from = Bay.Create(uiFixture, kits: 0);
                var to = Bay.Create(uiFixture, kits: 0);
                var hopper = uiIntake = Hopper(from.Tabs[0], "intake_hopper");
                HopperHelper.Link(hopper, Hopper(to.Tabs[0], "outlet_hopper"));
                HopperHelper.SetFilterList(hopper, new List<string> { "rare_ore" });
                HopperHelper.OpenWindow(hopper);
                window = CustomUIManager.Instance.GetWindow("intake_hopper");
                window.Get("filter_1").SetBool(true, notify: true);
                var search = window.Get("cth_search");
                var food = window.Get("cth_FOOD");
                var med = window.Get("cth_MEDICAL");
                search.SetString(TypeHelper.GetTypeDisplayName("FOOD"), notify: true);
                if (!food.root.activeInHierarchy || med.root.activeInHierarchy)
                    throw new Exception("search did not narrow the tag rows");
                food.button.onClick.Invoke();
                search.SetString("", notify: true);
                med.button.onClick.Invoke();
                window.Center();
                Run("tag preferences and permit levels independently control the picker",
                    () => TagChoices(mod, window, hopper));
                if (HopperHelper.GetFilterList(hopper).Count != 3)
                    throw new Exception("expected two tags and the original item");
                Put(from.Tabs[0], "cup_noodle", 1);
                Put(from.Tabs[0], "screwdriver", 1);
                HopperHelper.RunAndRecord(hopper);
                uiError = Expect(("noodles", Count(to.Tabs, "cup_noodle"), 1),
                    ("tools", Count(from.Tabs, "screwdriver"), 1));
            }
            catch (Exception e) { uiError = e.ToString(); }
            yield return null;
            yield return null;
            if (uiError == null)
            {
                var path = ModHelper.GetModDataFolder(TestEntry.Id);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(path, "intake.png"));
                yield return null;
                var selected = HopperHelper.GetFilterList(uiIntake);
                selected.Add("screwdriver");
                selected.Add("metal_ingot");
                HopperHelper.SetFilterList(uiIntake, selected);
                window.Get("cth_TOOL").button.onClick.Invoke();
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(path, "compact.png"));
                yield return null;
                try
                {
                    var grid = window.ContentRoot.GetComponentInChildren<UnityEngine.UI.GridLayoutGroup>();
                    if (grid.transform.childCount != 6 || grid.cellSize.y * 2 + grid.spacing.y >
                        grid.GetComponentInParent<UnityEngine.UI.ScrollRect>().viewport.rect.height)
                        throw new Exception("mixed selections did not fit in two rows");
                    window.Get("cth_TOOL").button.onClick.Invoke();
                    grid = window.ContentRoot.GetComponentInChildren<UnityEngine.UI.GridLayoutGroup>();
                    grid.transform.GetChild(0).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                    window.Get("filter_0").SetBool(true, notify: true);
                    if (window.Get("cth_tags").root.activeInHierarchy) throw new Exception("tags visible on Move everything");
                    window.Get("filter_2").SetBool(true, notify: true);
                    window.Get("cth_MEDICAL").button.onClick.Invoke();
                    if (!HopperHelper.GetFilterList(uiIntake).SequenceEqual(new[] { "rare_ore", "screwdriver", "metal_ingot" }))
                        throw new Exception("removing tags changed the exact item list");
                }
                catch (Exception e) { uiError = e.ToString(); }
            }
            window?.Close();
            Bay.Destroy(uiFixture);
            Report("inline search, tag selection, chip removal and mode changes", uiError);

            // "Run on add" schedules the intake for the next frame, so this one waits.
            var fixture = new List<GameItem>();
            string onAddError = null;
            Bay source = null, target = null;
            try
            {
                source = Bay.Create(fixture, kits: 1);
                target = Bay.Create(fixture, kits: 0);
                var intake = Hopper(source.Tabs[0], "intake_hopper");
                HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
                intake.ModifyTag("HOPPER_ON_ADD_BOOL", s => s.Enable().SetBool(val: true));
                HopperHelper.RunAndRecord(intake); // also (re)registers the add listeners
                Put(source.Tabs[2], Ware, 2);
            }
            catch (Exception e) { onAddError = "setup exception: " + e; }
            for (var frame = 0; frame < 5; frame++) yield return null;
            if (onAddError == null)
            {
                var left = Count(source.Tabs, Ware);
                var arrived = Count(target.Tabs, Ware);
                if (left != 0 || arrived != 2) onAddError = $"expected 0 left / 2 arrived, got {left} / {arrived}";
            }
            Bay.Destroy(fixture);
            Report("run-on-add fires when an item lands in another tab", onAddError);

            note($"RESULT {total - failures}/{total} passed");
        }

        // Exercise the entire tag as a click target, including the space around its label.
        private static void ClickTag(CustomUIElement tag)
        {
            tag.toggle.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
        }

        // Check the measured game layout and leave some unsaved edits for the capture.
        internal static string CheckTagLayout(CustomUIWindow settings)
        {
            settings.Get("reset").button.onClick.Invoke();
            var scroll = settings.ContentRoot.GetComponentInChildren<UnityEngine.UI.ScrollRect>();
            var spare = scroll.viewport.rect.height - UnityEngine.UI.LayoutUtility.GetPreferredHeight(scroll.content);
            if (spare > 1) return $"unfilled space below tags: {spare}";
            var food = settings.Get("show_FOOD");
            var group = food.Rect.parent as RectTransform;
            var tags = RouteExamples.Keys.Select(t => settings.Get("show_" + t)).ToList();
            if (group.childCount != tags.Count) return "unexpected choices in settings";
            if (tags.Any(t => t.Rect.parent != group || t.toggle.targetGraphic != t.image ||
                !t.image.raycastTarget || t.toggle.graphic != null || t.text == null || !t.GetBool()))
                return "expected one full clickable plate per type";
            var areas = tags.Select(t =>
            {
                var r = t.Rect.rect;
                r.position += (Vector2)t.Rect.localPosition;
                return r;
            }).ToList();
            if (areas.Any(r => r.width <= 0 || r.height <= 0 || r.xMin < group.rect.xMin - .1f ||
                    r.xMax > group.rect.xMax + .1f || r.yMin < group.rect.yMin - .1f ||
                    r.yMax > group.rect.yMax + .1f) || areas.SelectMany((r, i) => areas.Skip(i + 1)
                    .Where(other => r.Overlaps(other))).Any()) return "tags clipped or overlapping";
            if (areas.Select(r => r.yMin).Distinct().Count() >= tags.Count) return "only one tag per line";
            int first = settings.Get("show_RESTRICTED_1").Rect.GetSiblingIndex();
            if (settings.Get("show_RESTRICTED_2").Rect.GetSiblingIndex() != first + 1 ||
                settings.Get("show_RESTRICTED_3").Rect.GetSiblingIndex() != first + 2)
                return "restricted tags are out of level order";
            var included = food.image.color;
            ClickTag(food);
            if (food.GetBool() || food.image.color == included) return "tag did not mute on click";
            settings.Get("reset").button.onClick.Invoke();
            if (!food.GetBool() || food.image.color != included) return "reset did not restore tag color";
            foreach (var type in new[] { "WATER", "ALCOHOL", "ACCESS_CARD" })
                ClickTag(settings.Get("show_" + type));
            return null;
        }

        // Exercise native config controls on the throwaway run. The runner restores the
        // player's config file after the game exits, including when a check fails.
        private static string TagChoices(LoadedMod mod, CustomUIWindow window, GameItem intake)
        {
            var config = ModConfig.Find(mod.Manifest.ID);
            var main = new[] { "FOOD", "HOUSEHOLD_GOOD", "MEDICAL", "WATER", "WEAPON", "MATERIAL", "MODULE", "ENERGY_CELL", "TOOL" };
            if (!config.Entries.Take(main.Length).Select(e => e.Key).SequenceEqual(main.Select(t => "show_" + t)))
                return "main tag order in settings";
            if (config.Entries.Count != RouteExamples.Count ||
                RouteExamples.Keys.Any(t => !(config.Get("show_" + t) is ConfigEntry<bool> { Value: true })))
                return "expected every tag to be included by default";
            var buttons = window.Get("cth_tags").root.GetComponentsInChildren<UnityEngine.UI.Button>();
            bool Visible(string type) => window.Get("cth_" + type).root.activeInHierarchy;
            if (!buttons.Take(main.Length).SequenceEqual(main.Select(t => window.Get("cth_" + t).button)))
                return "main tag order in hopper";
            if (window.Get("cth_tags").root.GetComponentsInChildren<UnityEngine.UI.Button>(true).Length != RouteExamples.Count)
                return "unexpected choices in the hopper";
            if (RouteExamples.Keys.Any(t => Visible(t) == t.StartsWith("RESTRICTED_", StringComparison.Ordinal)))
                return "expected all ordinary tags and no restricted tags before permits";

            var rules = HopperHelper.GetFilterList(intake);
            var options = ModConfigWindow.Open(mod);
            try
            {
                if (!options.Get("show_WATER").GetBool()) return "closing saved an unapplied edit";
                ClickTag(options.Get("show_FOOD"));
                ClickTag(options.Get("show_RESTRICTED_2"));
                if (!Visible("FOOD")) return "preferences changed before Apply";
                options.Get("apply").button.onClick.Invoke();
                if (Visible("FOOD") || !Visible("CONTRABAND")) return "excluded or unrelated tag changed incorrectly";
                var search = window.Get("cth_search");
                search.SetString(TypeHelper.GetTypeDisplayName("FOOD"), notify: true);
                if (Visible("FOOD")) return "search exposed a hidden choice";
                search.SetString("", notify: true);
                PermitHelper.OnPermitGranted(1, "AMMUNITION");
                PermitHelper.OnPermitGranted(2, "AMMUNITION");
                if (!Visible("RESTRICTED_1") || Visible("RESTRICTED_2") || Visible("RESTRICTED_3"))
                    return "permit or preference was ignored";
                ClickTag(options.Get("show_RESTRICTED_2"));
                options.Get("apply").button.onClick.Invoke();
                if (!Visible("RESTRICTED_2")) return "re-enabled permit tag stayed hidden";
                PermitHelper.OnPermitRevoked(1, "AMMUNITION");
                if (Visible("RESTRICTED_1") || !Visible("RESTRICTED_2")) return "incorrect level hidden on revocation";
                foreach (var type in RouteExamples.Keys)
                    if (options.Get("show_" + type).GetBool()) ClickTag(options.Get("show_" + type));
                options.Get("apply").button.onClick.Invoke();
                if (RouteExamples.Keys.Any(Visible) || search.root.activeInHierarchy ||
                    !window.Get("add_items").root.activeInHierarchy) return "empty picker blocked ordinary filtering";
                options.Close();
                options = ModConfigWindow.Open(mod);
                if (RouteExamples.Keys.Any(t => options.Get("show_" + t).GetBool()))
                    return "settings did not survive reopening the menu";
                if (!rules.SequenceEqual(HopperHelper.GetFilterList(intake))) return "hiding choices rewrote a filter";
            }
            finally
            {
                if (PermitHelper.HavePermit("AMMUNITION", 1)) PermitHelper.OnPermitRevoked(1, "AMMUNITION");
                if (PermitHelper.HavePermit("AMMUNITION", 2)) PermitHelper.OnPermitRevoked(2, "AMMUNITION");
                options.Get("reset").button.onClick.Invoke();
                options.Get("apply").button.onClick.Invoke();
                options.Close();
            }
            return Visible("FOOD") && !Visible("RESTRICTED_2") ? null : "incorrect choices after reset";
        }

        // Exercise the game's own classification and transfer path, with one rule at a time.
        private static string RouteEachType() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 0);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            intake.ModifyTag(HopperHelper.FILTER_MODE_INT, s => s.Enable().SetInt(HopperHelper.FILTER_ALLOW));
            foreach (var pair in RouteExamples)
            {
                int level = pair.Key switch { "RESTRICTED_1" => 1, "RESTRICTED_2" => 2, "RESTRICTED_3" => 3, _ => 0 };
                string permit = level == 3 ? "FIREARM" : "AMMUNITION";
                if (level != 0) PermitHelper.OnPermitGranted(level, permit);
                try
                {
                    HopperHelper.SetFilterList(intake, new List<string> { "cth:type:" + pair.Key });
                    Put(source.Tabs[0], pair.Value, 1);
                    HopperHelper.RunAndRecord(intake);
                    var delivered = target.Tabs[0].childItems.SingleOrDefault(i => i.identifier == pair.Value);
                    if (delivered == null) return $"{pair.Key} did not transfer {pair.Value}";
                    delivered.Destroy();
                }
                finally
                {
                    if (level != 0) PermitHelper.OnPermitRevoked(level, permit);
                }
            }
            return null;
        });

        // A tag removed from the menus can still be the only rule on an older intake.
        private static string RetiredRule() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 0);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            intake.ModifyTag(HopperHelper.FILTER_MODE_INT, s => s.Enable().SetInt(HopperHelper.FILTER_ALLOW));
            HopperHelper.SetFilterList(intake, new List<string> { "cth:type:TREAT" });
            Put(source.Tabs[0], "li_eat_snackbar", 1);
            Put(source.Tabs[0], "cup_noodle", 1);
            HopperHelper.RunAndRecord(intake);
            HopperHelper.OpenWindow(intake);
            var window = CustomUIManager.Instance.GetWindow("intake_hopper");
            try
            {
                var grid = window.ContentRoot.GetComponentInChildren<UnityEngine.UI.GridLayoutGroup>();
                grid.transform.GetChild(0).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                return Expect(("snack", Count(target.Tabs, "li_eat_snackbar"), 1),
                    ("other food left", Count(source.Tabs, "cup_noodle"), 1),
                    ("rules left", HopperHelper.GetFilterList(intake).Count, 0));
            }
            finally { window.Close(); }
        });

        // Round-trip an intake through the game's item serializer before copying its settings.
        private static string PersistentTypes() => WithFixture(fixture =>
        {
            var original = Owned(ItemSpawner.Spawn("intake_hopper"));
            fixture.Add(original);
            original.ModifyTag("HOPPER_FILTER_MODE_INT", s => s.Enable().SetInt(1));
            var rules = new List<string> { "cth:type:FOOD", "cth:type:PROCESSED_FOOD", Ware };
            HopperHelper.SetFilterList(original, rules);
            var nodes = SaveManager.EncodeNodes(original);
            foreach (var node in nodes) { node.OnBeforeSerialize(); node.OnAfterDeserialize(); }
            EndToEnd.Note("Saved filter fields: " + original.ReadTagString(HopperHelper.FILTER_STRING) + " | "
                + original.ReadTagString("CROSS_TAB_HOPPERS_TYPES_STRING"));
            var restored = SaveManager.DecodeNodes(nodes);
            fixture.Add(restored);
            if (restored.ReadTagString("HOPPER_FILTER_STRING") != Ware) return "vanilla list contains tag entries";
            HopperHelper.CopySettings(restored);
            var source = Bay.Create(fixture, kits: 1);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            HopperHelper.PasteSettings(intake);
            if (!HopperHelper.GetFilterList(intake).SequenceEqual(rules)) return "saved rules changed";
            Put(source.Tabs[1], Ware, 1);
            Put(source.Tabs[1], "processed_milk", 1);
            Put(source.Tabs[1], "screwdriver", 1);
            HopperHelper.RunAndRecord(intake);
            Put(source.Tabs[2], "cup_noodle", 1);
            HopperHelper.RunAndRecord(intake);
            return Expect(("exact", Count(target.Tabs, Ware), 1), ("overlap", Count(target.Tabs, "processed_milk"), 1),
                ("later delivery", Count(target.Tabs, "cup_noodle"), 1), ("other", Count(source.Tabs, "screwdriver"), 1));
        });

        private static string TypeOverflow() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 1);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            intake.ModifyTag("HOPPER_FILTER_MODE_INT", s => s.Enable().SetInt(2));
            HopperHelper.SetFilterList(intake, new List<string> { "cth:type:MATERIAL" });
            var ore = Owned(ItemSpawner.Spawn(Ware));
            if (HopperHelper.TryRouteOverflow(source.Tabs[2], ore)) return "blacklisted item routed";
            intake.ModifyTag("HOPPER_FILTER_MODE_INT", s => s.Enable().SetInt(1));
            if (!HopperHelper.TryRouteOverflow(source.Tabs[2], ore)) { ore.Destroy(); return "allowed item rejected"; }
            return Expect(("allowed", Count(target.Tabs, Ware), 1));
        });

        private static string SingleTabControl() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 0);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            Put(source.Tabs[0], Ware, 3);
            HopperHelper.RunAndRecord(intake);
            return Expect(("source", Count(source.Tabs, Ware), 0), ("target", Count(target.Tabs, Ware), 3));
        });

        private static string IntakePullsAllTabs() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 1);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            Put(source.Tabs[1], Ware, 3);
            Put(source.Tabs[2], Ware, 2);
            HopperHelper.RunAndRecord(intake);
            return Expect(("source", Count(source.Tabs, Ware), 0), ("target", Count(target.Tabs, Ware), 5));
        });

        // Both tabs hold the same two kinds. Grouping transfers by kind would start on
        // tab 1 before the second kind from the intake's own tab reaches the outlet.
        private static string IntakePrioritizesOwnTab() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 1);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[1], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            foreach (var tab in source.Tabs.Take(2))
            {
                Put(tab, Ware, 1);
                Put(tab, Filler, 1);
            }

            var received = new HashSet<string>();
            var leftOnFirst = -1;
            target.Tabs[0].onSlotAddItemEndFunc += (item, _, __) =>
            {
                if (received.Add(item.identifier) && received.Count == 2)
                    leftOnFirst = source.Tabs[0].childItems.Count();
            };
            HopperHelper.RunAndRecord(intake);
            return Expect(("tab 1 when both kinds arrived", leftOnFirst, 2),
                ("ingots delivered", Count(target.Tabs, Ware), 2),
                ("scrap delivered", Count(target.Tabs, Filler), 2));
        });

        private static string OutletSpillsAcrossTabs() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 0);
            var target = Bay.Create(fixture, kits: 1);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            Put(source.Tabs[0], Ware, 5);
            FillWith(target.Tabs[0], Filler, Ware);
            HopperHelper.RunAndRecord(intake);
            return Expect(("source", Count(source.Tabs, Ware), 0),
                ("target tab 1", Count(new[] { target.Tabs[0] }, Ware), 0),
                ("target tabs 2-3", Count(target.Tabs.Skip(1), Ware), 5));
        });

        private static string KeepCountsContainerTotal() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 1);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[1], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            intake.ModifyTag("HOPPER_KEEP_INT", s => s.Enable().SetInt(3));
            Put(source.Tabs[0], Ware, 2);
            Put(source.Tabs[1], Ware, 1);
            Put(source.Tabs[2], Ware, 2);
            HopperHelper.RunAndRecord(intake);
            return Expect(("tab 1", Count(new[] { source.Tabs[0] }, Ware), 1),
                ("intake tab", Count(new[] { source.Tabs[1] }, Ware), 0),
                ("tab 3", Count(new[] { source.Tabs[2] }, Ware), 2),
                ("target", Count(target.Tabs, Ware), 2));
        });

        private static string SameContainerStaysVanilla() => WithFixture(fixture =>
        {
            var bay = Bay.Create(fixture, kits: 1);
            var intake = Hopper(bay.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(bay.Tabs[1], "outlet_hopper"));
            Put(bay.Tabs[0], Ware, 2);
            Put(bay.Tabs[2], Ware, 3);
            HopperHelper.RunAndRecord(intake);
            return Expect(("tab 1", Count(new[] { bay.Tabs[0] }, Ware), 0),
                ("tab 2", Count(new[] { bay.Tabs[1] }, Ware), 2),
                ("tab 3", Count(new[] { bay.Tabs[2] }, Ware), 3));
        });

        private static string OverflowUsesSiblingIntake() => WithFixture(fixture =>
        {
            var source = Bay.Create(fixture, kits: 1);
            var target = Bay.Create(fixture, kits: 0);
            var intake = Hopper(source.Tabs[0], "intake_hopper");
            HopperHelper.Link(intake, Hopper(target.Tabs[0], "outlet_hopper"));
            var routed = HopperHelper.TryRouteOverflow(source.Tabs[2], Owned(ItemSpawner.Spawn(Ware)));
            return Expect(("routed", routed ? 1 : 0, 1), ("target", Count(target.Tabs, Ware), 1));
        });

        private static string WithFixture(Func<List<GameItem>, string> scenario)
        {
            var fixture = new List<GameItem>();
            try { return scenario(fixture); }
            finally { Bay.Destroy(fixture); }
        }

        private static string Expect(params (string what, int actual, int expected)[] checks)
        {
            var wrong = checks.Where(c => c.actual != c.expected).Select(c => $"{c.what} expected {c.expected}, got {c.actual}").ToList();
            return wrong.Count == 0 ? null : string.Join("; ", wrong);
        }

        private static GameItem Owned(GameItem item)
        {
            GeneralHelper.SetItemOwned(item);
            return item;
        }

        internal static GameItem Hopper(GameInventory grid, string id)
        {
            var hopper = Owned(ItemSpawner.Spawn(id));
            if (GraphUtils.TryAcceptAll(grid, hopper) > 0) throw new InvalidOperationException($"could not place {id}");
            return hopper;
        }

        private static void Put(GameInventory grid, string id, int count)
        {
            for (var i = 0; i < count; i++)
            {
                if (GraphUtils.TryAcceptAll(grid, Owned(ItemSpawner.Spawn(id))) > 0)
                    throw new InvalidOperationException($"could not place {id} #{i + 1}");
            }
        }

        // Fills grid with filler until an item of blockedId no longer fits.
        private static void FillWith(GameInventory grid, string filler, string blockedId)
        {
            var probe = Owned(ItemSpawner.Spawn(blockedId));
            try
            {
                for (var i = 0; i < 2000 && GraphUtils.CanAccept(grid, probe); i++)
                {
                    var item = Owned(ItemSpawner.Spawn(filler));
                    if (GraphUtils.TryAcceptAll(grid, item) > 0)
                    {
                        item.Destroy();
                        break;
                    }
                }
                if (GraphUtils.CanAccept(grid, probe)) throw new InvalidOperationException("could not fill the tab");
            }
            finally { probe.Destroy(); }
        }

        private static int Count(IEnumerable<GameInventory> grids, string id) =>
            grids.SelectMany(g => g.childItems).Where(i => i.identifier == id).Sum(i => Math.Max(1, i.unitCount));
    }

    // A storage bay placed in the store, with its tab grids in tab order.
    internal sealed class Bay
    {
        public GameItem Item;
        public List<GameInventory> Tabs;

        public static Bay Create(List<GameItem> fixture, int kits)
        {
            var item = ItemSpawner.Spawn("storage_bay");
            GeneralHelper.SetItemOwned(item);
            for (var i = 0; i < kits; i++)
            {
                var kit = ItemSpawner.Spawn("storage_bay_expansion_kit");
                GeneralHelper.SetItemOwned(kit);
                StorageExpansionHelper.Expand(item, kit);
            }
            if (!Place(item))
            {
                item.Destroy();
                throw new InvalidOperationException("no room in the store for a storage bay");
            }
            fixture.Add(item);
            var bay = new Bay { Item = item, Tabs = TabsOf(item) };
            if (bay.Tabs.Count != 1 + 2 * kits) throw new InvalidOperationException($"expected {1 + 2 * kits} tabs, found {bay.Tabs.Count}");
            return bay;
        }

        public static void Destroy(List<GameItem> fixture)
        {
            foreach (var item in fixture) item.Destroy();
            fixture.Clear();
        }

        private static bool Place(GameItem item)
        {
            var store = EmporiumEntry.Instance;
            foreach (var grid in new GameInventory[] { store.invElement, store.backInvinvElement, store.frontInvinvElement })
            {
                if (grid != null && GraphUtils.CanAccept(grid, item) && GraphUtils.TryAcceptAll(grid, item) <= 0) return true;
            }
            return false;
        }

        private static List<GameInventory> TabsOf(GameItem bay)
        {
            var window = bay.contentWindow;
            if (window?.childElement is GameInventory single) return new List<GameInventory> { single };
            var content = (window?.childElement as MachineryPanelRow)?.GetPanel("storage")?.content;
            var tabs = content as MachineryTabs ?? (content as MachineryIntake)?.content as MachineryTabs;
            var result = new List<GameInventory>();
            if (tabs == null) return result;
            for (var i = 0; i < tabs.count; i++)
            {
                var grid = tabs.GetTabInventory(i);
                if (grid != null) result.Add(grid);
            }
            return result;
        }
    }
}
