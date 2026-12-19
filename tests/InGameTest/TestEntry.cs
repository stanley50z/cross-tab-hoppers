using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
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
            if (ModHelper.StartCoroutine(Id, EndToEnd.Run(pending())) == null) Log.Log("ABORT the game refused to start the test coroutine");
        }

        public void OnEnable() { }

        public void OnDisable() { }
    }

    internal static class EndToEnd
    {
        private static readonly List<string> lines = new List<string>();

        // Wraps body (the scenarios or the demo) in a throwaway game: start it, run body in the store, clean up.
        public static IEnumerator Run(IEnumerator body)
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
