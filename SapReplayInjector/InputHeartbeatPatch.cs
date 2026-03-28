using HarmonyLib;
using MelonLoader;
using UnityEngine.EventSystems;
using UnityEngine;

namespace SapReplayInjector
{
    /// <summary>
    /// Provides an additional hook path for key handling in case our MonoBehaviour isn't updating.
    /// Ensures the UI controller exists and logs toggle attempts.
    /// </summary>
    [HarmonyPatch(typeof(EventSystem), "Update")]
    internal static class InputHeartbeatPatch
    {
        static void Postfix()
        {
            // Make sure controller is alive
            ReplayUiController.EnsureInstance();

            if (Input.GetKeyDown(KeyCode.F7))
            {
                ReplayUiController.EnsureInstance();
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    // Shift+F7 force show
                    ReplayUiController.ForceShow("Shift+F7 force show");
                    MelonLogger.Msg("[ReplayUI] Shift+F7 -> force show.");
                }
            }
        }
    }
}
