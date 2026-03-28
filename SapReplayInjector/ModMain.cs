using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.Networking;

[assembly: MelonInfo(typeof(SapReplayInjector.ModMain), "SAP Replay Injector", "0.1.0", "you")]
[assembly: MelonGame(null, "Super Auto Pets")]

namespace SapReplayInjector
{
    public class ModMain : MelonMod
    {
        private HarmonyLib.Harmony _harmony;

        public override void OnInitializeMelon()
        {
            MelonLogger.Msg("Replay Injector initializing (verbose diagnostics enabled)...");
            _harmony = new HarmonyLib.Harmony("sap.replay.injector");
            _harmony.PatchAll();
            LocalReplayServer.Start();

            // Attach UI controller so OnGUI can run even in IL2CPP.
            ReplayUiController.Spawn();
            MelonLogger.Msg("Replay Injector loaded. F8 toggle UI, F9 reload last.json, F10 clear active replay.");
        }

        public override void OnDeinitializeMelon()
        {
            _harmony?.UnpatchSelf();
            MelonLogger.Msg("Replay Injector deinitialized.");
            LocalReplayServer.Stop();
        }
    }
}
