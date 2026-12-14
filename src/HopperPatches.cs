using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CrossTabHoppers
{
    // The game's own private hopper helpers, called so filter checks and scheduling match vanilla exactly.
    internal static class Vanilla
    {
        private static Func<int, HashSet<string>, GameItem, bool> passes;
        private static Action<GameItem> schedule;

        public static bool Passes(int mode, HashSet<string> filter, GameItem item) =>
            (passes ??= ModReflect.StaticMethod<Func<int, HashSet<string>, GameItem, bool>>(typeof(HopperHelper), "Passes"))(mode, filter, item);

        public static void Schedule(GameItem intake) =>
            (schedule ??= ModReflect.StaticMethod<Action<GameItem>>(typeof(HopperHelper), "Schedule"))(intake);

        public static bool IsAway() => MapUIManager.Instance != null && MapUIManager.Instance.IsOutside;

        public static int Units(GameItem item) => Mathf.Max(1, item.unitCount);

        public static void FlushAutoBlend(IEnumerable<GameInventory> grids)
        {
            foreach (var grid in grids)
            {
                MachineFeedDispenser.FlushPendingAutoBlend(grid);
                MachineBlender.FlushPendingAutoBlend(grid);
            }
        }

        // Moves up to amount units of item into the grids in order. Returns the units placed.
        public static int Deliver(List<GameInventory> grids, GameItem item, int amount)
        {
            var placed = 0;
            foreach (var grid in grids)
            {
                if (placed >= amount) break;
                if (!GraphUtils.CanAccept(grid, item)) continue;
                var want = amount - placed;
                placed += want - Mathf.Max(0, GraphUtils.TryAcceptAll(grid, item, want));
            }
            return placed;
        }
    }

    // One intake run (manual click, "run on add/move", or the nightly windows). Replaces vanilla only when
    // the intake's container or the outlet's container has more than one tab and the two are different
    // containers. Mirrors HopperHelper.RunUnguarded with tab lists in place of single grids.
    [HarmonyPatch(typeof(HopperHelper), "RunUnguarded")]
    internal static class RunUnguardedPatch
    {
        private static bool Prefix(GameItem intake, ref (int moved, int stuck) __result)
        {
            if (!HopperHelper.IsIntake(intake) || !GeneralHelper.IsItemOwned(intake)) return true;
            var source = intake.parentInventory;
            var target = HopperHelper.FindOutlet(intake)?.parentInventory;
            if (source == null || target == null) return true;

            var sources = ContainerTabs.HopperOrder(source);
            if (sources.Contains(target)) return true; // same container: keep vanilla tab-to-tab moves
            var targets = ContainerTabs.HopperOrder(target);
            if (sources.Count == 1 && targets.Count == 1) return true;

            __result = Transfer(intake, sources, targets);
            return false;
        }

        private static (int moved, int stuck) Transfer(GameItem intake, List<GameInventory> sources, List<GameInventory> targets)
        {
            var keep = HopperHelper.GetKeep(intake);
            var mode = HopperHelper.GetFilterMode(intake);
            var filter = new HashSet<string>(HopperHelper.GetFilterList(intake));
            var candidates = sources
                .SelectMany(grid => grid.childItems)
                .Where(i => i != intake && !HopperHelper.IsHopper(i) && GeneralHelper.IsItemOwned(i)
                    && !string.IsNullOrEmpty(i.identifier) && i.MayRemove() && !ItemPinHelper.IsPinned(i)
                    && Vanilla.Passes(mode, filter, i))
                .ToList();

            Vanilla.FlushAutoBlend(targets);
            var moved = 0;
            var stuck = 0;
            // Count Keep across all tabs, but move items in tab order even when item kinds repeat.
            var surplus = candidates.GroupBy(i => i.identifier)
                .ToDictionary(group => group.Key, group => group.Sum(Vanilla.Units) - keep);
            foreach (var item in candidates)
            {
                var kind = item.identifier;
                if (surplus[kind] <= 0) continue;
                var want = Mathf.Min(Vanilla.Units(item), surplus[kind]);
                var placed = Vanilla.Deliver(targets, item, want);
                moved += placed;
                stuck += want - placed;
                surplus[kind] -= placed;
            }
            if (moved > 0) Vanilla.FlushAutoBlend(targets);
            return (moved, stuck);
        }
    }

    // An item that did not fit its grid (harvest output, store adds) is offered to the hoppers.
    // Vanilla only asks intakes in that exact grid and only fills the outlet's own tab. When vanilla
    // fails, this retries with intakes from every tab of the container and spills across the outlet's tabs.
    [HarmonyPatch(typeof(HopperHelper), nameof(HopperHelper.TryRouteOverflow))]
    internal static class TryRouteOverflowPatch
    {
        private static void Postfix(GameInventory grid, GameItem item, ref bool __result, ref bool ___transferring)
        {
            if (__result || grid == null || item == null || ___transferring || Vanilla.IsAway()) return;
            var sources = ContainerTabs.Of(grid);
            var intakes = sources
                .SelectMany(g => g.childItems)
                .Where(i => HopperHelper.IsIntake(i) && GeneralHelper.IsItemOwned(i))
                .OrderBy(HopperHelper.GetOrder)
                .ThenBy(i => i.uniqueId)
                .ToList();

            ___transferring = true;
            try
            {
                foreach (var intake in intakes)
                {
                    if (!Vanilla.Passes(HopperHelper.GetFilterMode(intake), new HashSet<string>(HopperHelper.GetFilterList(intake)), item)) continue;
                    var target = HopperHelper.FindOutlet(intake)?.parentInventory;
                    if (target == null || sources.Contains(target)) continue;
                    var targets = ContainerTabs.HopperOrder(target);
                    if (sources.Count == 1 && targets.Count == 1) continue; // vanilla already tried this pair

                    Vanilla.FlushAutoBlend(targets);
                    var amount = item.unitCount; // Deliver lowers unitCount as units move
                    if (amount > 0 && Vanilla.Deliver(targets, item, amount) < amount) continue;
                    if (item.parentInventory == null) GraphUtils.DestroyIfUnplaced(item);
                    __result = true;
                    return;
                }
            }
            finally
            {
                ___transferring = false;
            }
        }
    }

    // Vanilla "run on add" intakes listen only to their own tab's grid. HopperHelper.Watch runs when an
    // intake is placed, runs, or has its window opened; this adds the same listener to the sibling tabs.
    [HarmonyPatch(typeof(HopperHelper), "Watch")]
    internal static class WatchPatch
    {
        private static readonly HashSet<(GameItem, GameInventory)> watched = new HashSet<(GameItem, GameInventory)>();

        private static void Postfix(GameItem intake, GameInventory inv)
        {
            if (intake == null || inv == null) return;
            WatchSiblingTabs(intake, inv);
        }

        public static void WatchSiblingTabs(GameItem intake, GameInventory home)
        {
            foreach (var tab in ContainerTabs.Of(home))
            {
                if (tab == home || !watched.Add((intake, tab))) continue;
                tab.onSlotAddItemEndFunc += (added, where, _) =>
                {
                    var current = intake.parentInventory;
                    if (added == null || added == intake || HopperHelper.IsHopper(added) || SaveManager.IsDecoding
                        || current == null || current == where || !HopperHelper.IsOnAdd(intake)
                        || !ContainerTabs.Of(current).Contains(where)) return;
                    Vanilla.Schedule(intake);
                };
            }
        }
    }

    // An expansion kit adds tabs to a bay that may already hold "run on add" intakes; listen to the new tabs too.
    [HarmonyPatch(typeof(StorageExpansionHelper), nameof(StorageExpansionHelper.Expand))]
    internal static class ExpandPatch
    {
        private static void Postfix(GameItem bay)
        {
            if (bay == null) return;
            foreach (var grid in GraphUtils.FindAllChildrenType<GameInventory>(bay))
            {
                foreach (var intake in grid.childItems.Where(HopperHelper.IsIntake).ToList())
                {
                    WatchPatch.WatchSiblingTabs(intake, grid);
                }
            }
        }
    }
}
