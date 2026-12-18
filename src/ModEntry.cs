namespace CrossTabHoppers
{
    // Loaded by the game's mod loader, which also applies every [HarmonyPatch] class in this assembly.
    public sealed class ModEntry : IMod
    {
        internal static ModLog Log;
        private string modId;

        public void Init(ModManifest manifest)
        {
            Log = new ModLog(manifest);
            modId = manifest.ID;
            TagVisibility.Register(ModHelper.GetConfig(modId));
            Log.Log("Hoppers now reach every tab of their container.");
        }

        public void OnEnable() => ModHook.OnModConfigApplied += SettingsApplied;

        private void SettingsApplied(string id)
        {
            if (id == modId) TagPanel.RefreshChoices();
        }

        public void OnDisable()
        {
            ModHook.OnModConfigApplied -= SettingsApplied;
            TagPanel.Dispose();
        }
    }
}
