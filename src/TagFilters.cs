using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace CrossTabHoppers
{
    // Present one list to the picker, clipboard and transfer paths. Only literal item IDs
    // belong in the vanilla save field so an unmodded game never tries to spawn a tag.
    [HarmonyPatch(typeof(HopperHelper))]
    internal static class TagFilters
    {
        private const string SavedTypes = "CROSS_TAB_HOPPERS_TYPES_STRING";
        private const string Prefix = "cth:type:";
        // Include retired picker choices here so older rules still match and can be removed.
        private static readonly Dictionary<string, string> Keys =
            TypeHelper.ALL_TYPES_LIST.ToDictionary(type => type, type => Prefix + type);

        internal static string Key(string type) => Keys[type];
        internal static bool IsType(string id) => id.StartsWith(Prefix, StringComparison.Ordinal);
        internal static string TypeOf(string id) => id.Substring(Prefix.Length);

        [HarmonyPostfix, HarmonyPatch(nameof(HopperHelper.GetFilterList))]
        private static void IncludeTypes(GameItem intake, List<string> __result)
        {
            var types = intake.ReadTagString(SavedTypes);
            if (types.Length > 0) __result.InsertRange(0, types.Split(';'));
        }

        [HarmonyPrefix, HarmonyPatch(nameof(HopperHelper.SetFilterList))]
        private static void SeparateTypes(GameItem intake, ref List<string> identifiers)
        {
            var types = string.Join(";", identifiers.Where(IsType).Distinct());
            if (types != intake.ReadTagString(SavedTypes))
                intake.ModifyTag(SavedTypes, s => s.Reset().SetString(types).SetEnabled(types.Length > 0));
            if (types.Length > 0) identifiers = identifiers.FindAll(id => !IsType(id));
        }

        // Keep exact matches and Move everything intact. An overlapping type counts once.
        [HarmonyPostfix, HarmonyPatch("Passes")]
        private static void MatchType(int mode, HashSet<string> list, GameItem item, ref bool __result)
        {
            bool allow = mode == HopperHelper.FILTER_ALLOW;
            if (mode == HopperHelper.FILTER_ALL || list.Count == 0 || __result == allow) return;
            foreach (var type in item.GetGameItemType())
            {
                if (!Keys.TryGetValue(type, out var key) || !list.Contains(key)) continue;
                __result = allow;
                return;
            }
        }

        // The original item grid already supports removal, wrapping and tooltips.
        [HarmonyPrefix, HarmonyPatch("Describe")]
        private static bool DescribeType(string identifier, ref (string name, Sprite sprite) __result)
        {
            if (!IsType(identifier)) return true;
            var type = TypeOf(identifier);
            var name = Keys.ContainsKey(type) ? TypeHelper.GetTypeDisplayName(type) : type;
            __result = ("[" + name + "]", TagPanel.Icon);
            return false;
        }
    }
}
