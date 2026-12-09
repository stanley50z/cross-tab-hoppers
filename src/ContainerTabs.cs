using System.Collections.Generic;

namespace CrossTabHoppers
{
    // Maps one tab's grid to all tab grids of the same container (Storage Bay with expansion kits,
    // HyperTech Bay, ...). The game stores each tab as its own GameGridInventory under a MachineryTabs
    // element in the container's window, so the lookup walks that UI tree.
    internal static class ContainerTabs
    {
        // All tab grids of grid's container, in tab order. A grid that is not a tab comes back alone.
        public static List<GameInventory> Of(GameInventory grid)
        {
            var result = new List<GameInventory>();
            var tabs = OwningTabs(grid);
            if (tabs == null)
            {
                if (grid != null) result.Add(grid);
                return result;
            }
            for (var i = 0; i < tabs.count; i++)
            {
                var tab = tabs.GetTabInventory(i);
                if (tab != null) result.Add(tab);
            }
            return result;
        }

        // Where an outlet in grid delivers: its own tab first, then the container's other tabs in order.
        public static List<GameInventory> DeliveryOrder(GameInventory grid)
        {
            var result = Of(grid);
            result.Remove(grid);
            result.Insert(0, grid);
            return result;
        }

        // The MachineryTabs that holds grid as one of its tab pages, or null. Grids of containers
        // nested inside a tab belong to their own window, so they fail the page check and stay alone.
        private static MachineryTabs OwningTabs(GameInventory grid)
        {
            if (!(grid is PixelElement element) || element.handler == null) return null;
            var tabs = element.handler.FindParentElement<MachineryTabs>();
            if (tabs == null) return null;
            for (var i = 0; i < tabs.count; i++)
            {
                if (tabs.GetTabInventory(i) == grid) return tabs;
            }
            return null;
        }
    }
}
