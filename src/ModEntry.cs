namespace CrossTabHoppers
{
    // Loaded by the game's mod loader, which also applies every [HarmonyPatch] class in this assembly.
    public sealed class ModEntry : IMod
    {
        internal static ModLog Log;

        public void Init(ModManifest manifest)
        {
            Log = new ModLog(manifest);
            Log.Log("Hoppers now reach every tab of their container.");
        }

        public void OnEnable() { }

        public void OnDisable() { }
    }
}
