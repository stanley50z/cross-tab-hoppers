using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace CrossTabHoppers
{
    // Settings describe the player's preferred picker across all saves. Only the picker
    // consults them. Hiding an option must never rewrite an intake's existing filters.
    [HarmonyPatch]
    internal static class TagVisibility
    {
        private static readonly string[] MainTypes =
        {
            "FOOD", "HOUSEHOLD_GOOD", "MEDICAL", "WATER", "WEAPON",
            "MATERIAL", "MODULE", "ENERGY_CELL", "TOOL"
        };

        // Only offer categories used for hopper routes. Internal game types and
        // narrower variations remain readable by TagFilters for existing saves.
        private static readonly string[] OtherTypes =
        {
            "JUNK", "SEED", "FARMING_SUPPLIES", "CHEMICAL_SUPPLIES", "WATER_PURIFICATION_SUPPLY",
            "FIREARM", "AMMUNITION", "GUN_MOD", "MELEE_WEAPON", "MODDABLE",
            "SUBSTANCE", "ALCOHOL", "NARCOTIC", "ACCESS_CARD", "CONTRABAND",
            "RESTRICTED_1", "RESTRICTED_2", "RESTRICTED_3"
        };
        private static readonly Dictionary<string, ConfigEntry<bool>> included = new();
        internal static ModConfig Config { get; private set; }

        // The game's string tables are still loading during Init. Sort settings by
        // stable ID then resolve their labels when the player opens the menu.
        internal static IEnumerable<string> OrderedTypes(bool localized)
        {
            var rest = OtherTypes.Intersect(TypeHelper.ALL_TYPES_LIST);
            return MainTypes.Intersect(TypeHelper.ALL_TYPES_LIST).Concat(
                localized ? rest.OrderBy(SortLabel).ThenBy(RestrictionLevel) : rest.OrderBy(type => type));
        }

        // Sort the three permit levels as a group. Localized numerals can sort I, III, II.
        private static string SortLabel(string type) =>
            TypeHelper.GetTypeDisplayName(RestrictionLevel(type) == 0 ? type : TypeHelper.RESTRICTED_1);

        private static int RestrictionLevel(string type) => type switch
        {
            TypeHelper.RESTRICTED_1 => 1,
            TypeHelper.RESTRICTED_2 => 2,
            TypeHelper.RESTRICTED_3 => 3,
            _ => 0
        };

        internal static void Register(ModConfig config)
        {
            Config = config;
            const string section = "Show in hopper / 在料斗中显示";
            foreach (var type in OrderedTypes(localized: false))
                included[type] = config.Define("show_" + type, true, section,
                    () => TypeHelper.GetTypeDisplayName(type));
        }

        // Permits can cover ammunition and supplies independently of firearms. Count
        // any active permit of this level, even when the player owns no matching items.
        internal static bool Show(string type)
        {
            if (!included[type].Value) return false;
            int level = RestrictionLevel(type);
            return level == 0 || PlayerStore.Instance?.ActivePermits?.Exists(p => p.Item2 == level) == true;
        }

        // No permit event is exposed. Refresh an open picker after the game changes
        // the active permits, without taking part in the grant or revocation itself.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return ModReflect.Target(typeof(PermitHelper), nameof(PermitHelper.GrantedFromPermit));
            yield return ModReflect.Target(typeof(PermitHelper), nameof(PermitHelper.OnPermitGranted));
            yield return ModReflect.Target(typeof(PermitHelper), nameof(PermitHelper.OnPermitRevoked));
        }

        private static void Postfix() => TagPanel.RefreshChoices();
    }
}
