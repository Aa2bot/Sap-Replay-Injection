using System;
using System.IO;
using System.Text;
using MelonLoader;
using UnityEngine;
using Il2CppInterop.Runtime.Injection;

namespace SapReplayInjector
{
    public class ReplayUiController : MonoBehaviour
    {
        // Il2Cpp requires this constructor
        public ReplayUiController(IntPtr ptr) : base(ptr) { }
        public ReplayUiController() { }

        private static ReplayUiController _instance;
        private bool _visible = true; // start visible on launch
        private string _text = string.Empty;
        private string _status = "No replay loaded";
        private int _framesLogged;
        private bool _everDrew;
        private static bool _registered;
        private static GUIStyle _panelStyle;
        private static GUIStyle _headerStyle;
        private static GUIStyle _labelStyle;
        private static GUIStyle _buttonStyle;

        internal static void Spawn()
        {
            if (_instance != null) return;
            if (!_registered && !TryRegister())
                return;
            CreateInstance();
            // Attempt to preload battle override if present
            BattleOverrideStore.TryLoad();
        }

        private static bool TryRegister()
        {
            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<ReplayUiController>();
                _registered = true;
                MelonLogger.Msg("[ReplayUI] Type registered in Il2Cpp.");
                return true;
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[ReplayUI] Type registration failed: {ex}");
                return false;
            }
        }

        internal static void EnsureInstance()
        {
            if (_instance == null)
            {
                MelonLogger.Warning("[ReplayUI] Instance missing; recreating.");
                CreateInstance();
            }
        }

        private static void CreateInstance()
        {
            if (!_registered && !TryRegister()) return;
            try
            {
                var go = new GameObject("ReplayUiController");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _instance = go.AddComponent<ReplayUiController>();
                _instance._visible = true;
                _instance._status = "UI auto-shown on launch";
                MelonLogger.Msg("[ReplayUI] Spawned controller GameObject.");
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[ReplayUI] Failed to spawn controller: {ex}");
            }
        }

        internal static void ForceShow(string status = null)
        {
            EnsureInstance();
            if (_instance == null) return;
            _instance._visible = true;
            if (!string.IsNullOrEmpty(status))
                _instance._status = status;
            MelonLogger.Msg("[ReplayUI] ForceShow called.");
        }

        private void Update()
        {
            _framesLogged++;
            if (_framesLogged <= 200 && _framesLogged % 20 == 0)
            {
                MelonLogger.Msg($"[ReplayUI] Update heartbeat frame {_framesLogged}, visible={_visible}");
            }

            if (Input.GetKeyDown(KeyCode.F7))
            {
                _visible = !_visible;
                MelonLogger.Msg($"[ReplayUI] F7 toggle -> visible={_visible}");
            }
            if (Input.GetKeyDown(KeyCode.F9))
            {
                if (ReplayStore.TryLoadFromDisk())
                {
                    _text = File.ReadAllText(ReplayStore.ModsReplayPath, Encoding.UTF8);
                    _status = "Loaded last.json";
                    MelonLogger.Msg("Replay loaded from disk.");
                }
                else
                {
                    _status = ReplayStore.LastError;
                    MelonLogger.Warning(_status);
                }
            }
            if (Input.GetKeyDown(KeyCode.F10))
            {
                ReplayStore.Clear();
                _status = ReplayStore.LastError;
                MelonLogger.Msg("Replay cleared.");
            }
        }

        private void OnGUI()
        {
            // Always render a small watermark so we know OnGUI is alive
            GUI.depth = -9999; // render on top of other IMGUI
            GUI.Label(new Rect(8, 8, 420, 20), $"SAP Replay Injector (visible={_visible}) Local server: {LocalReplayServer.BaseUrl}");
            if (!_visible) return;

            EnsureStyles();

            if (!_everDrew)
            {
                _everDrew = true;
                MelonLogger.Msg("[ReplayUI] OnGUI drawing full overlay for first time.");
            }

            const int width = 560;
            const int height = 400;
            var margin = 16;
            var rect = new Rect(margin, margin, width, height);
            // Drop shadow
            var shadow = rect; shadow.x += 4; shadow.y += 6;
            var prevColor = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.35f);
            GUI.Box(shadow, GUIContent.none, _panelStyle);
            GUI.color = prevColor;

            // Main panel
            GUI.Box(rect, GUIContent.none, _panelStyle);

            // Header bar
            var headerRect = new Rect(rect.x, rect.y, rect.width, 40);
            GUI.color = new Color(0.07f, 0.5f, 0.82f, 0.9f); // SAP-ish teal/blue
            GUI.Box(headerRect, GUIContent.none, _panelStyle);
            GUI.color = prevColor;
            GUI.Label(new Rect(headerRect.x + 12, headerRect.y + 10, headerRect.width - 24, 22), "Replay Injector", _headerStyle);

            // Preview (no text input to avoid IL2CPP unstrip issues)
            var preview = string.IsNullOrEmpty(_text)
                ? "(no active replay)"
                : _text.Length > 240 ? _text.Substring(0, 240) + "..." : _text;
            GUI.Label(new Rect(margin + 12, margin + 50, width - 24, 200), preview, _labelStyle);

            // Import options
            var btnY = margin + 280;
            if (GUI.Button(new Rect(margin + 12, btnY, 200, 28), "Import from clipboard", _buttonStyle))
            {
                var clip = GUIUtility.systemCopyBuffer ?? string.Empty;
                if (ReplayStore.TrySetActiveFromRaw(clip))
                {
                    _text = ReplayStore.HasActive ? ReplayStore.GetPatchedJson("preview") : clip;
                    _status = "Loaded active from clipboard";
                    ReplayStore.TrySaveToDisk();
                    MelonLogger.Msg("Active replay updated from clipboard.");
                }
                else
                {
                    _text = clip;
                    _status = ReplayStore.LastError;
                    MelonLogger.Warning(_status);
                }
            }

            if (GUI.Button(new Rect(margin + 224, btnY, 200, 28), "Import from last.json", _buttonStyle))
            {
                var raw = File.Exists(ReplayStore.ModsReplayPath)
                    ? System.IO.File.ReadAllText(ReplayStore.ModsReplayPath, Encoding.UTF8)
                    : string.Empty;

                if (ReplayStore.TrySetActiveFromRaw(raw))
                {
                    _text = raw;
                    _status = "Loaded last.json";
                    MelonLogger.Msg("Active replay loaded from disk.");
                }
                else
                {
                    _text = raw;
                    _status = ReplayStore.LastError;
                    MelonLogger.Warning(_status);
                }
            }

            // Injection toggle
            var toggleY = btnY + 40;
            var enabled = ReplayStore.InjectionEnabled;
            var newEnabled = GUI.Toggle(new Rect(margin + 12, toggleY, 260, 24), enabled, "Enable replay injection (default off)");
            if (newEnabled != enabled)
            {
                ReplayStore.InjectionEnabled = newEnabled;
                _status = newEnabled ? "Injection enabled" : "Injection disabled";
            }

            // Status labels
            GUI.Label(new Rect(margin + 12, btnY + 72, width - 24, 20), $"Status: {_status}", _labelStyle);
            GUI.Label(new Rect(margin + 12, btnY + 92, width - 24, 20), "Hotkeys: F7 toggle UI, F9 import last.json, F10 clear cache, Shift+F7 force show.", _labelStyle);
        }

        private static void EnsureStyles()
        {
            if (_panelStyle != null) return;

            _panelStyle = new GUIStyle();
            _panelStyle.normal.background = Texture2D.whiteTexture;
            _panelStyle.border = new RectOffset(8, 8, 8, 8);

            _headerStyle = new GUIStyle();
            _headerStyle.fontSize = 14;
            _headerStyle.fontStyle = FontStyle.Bold;
            _headerStyle.normal.textColor = Color.black;

            _labelStyle = new GUIStyle();
            _labelStyle.fontSize = 11;
            _labelStyle.wordWrap = true;
            _labelStyle.normal.textColor = Color.black;

            _buttonStyle = new GUIStyle();
            _buttonStyle.fontSize = 11;
            _buttonStyle.normal.textColor = Color.black;
            _buttonStyle.active.textColor = Color.black;
            _buttonStyle.hover.textColor = Color.black;
            _buttonStyle.normal.background = Texture2D.whiteTexture;
            _buttonStyle.hover.background = Texture2D.whiteTexture;
            _buttonStyle.active.background = Texture2D.whiteTexture;
            
            _toggleStyle = new GUIStyle();
            _toggleStyle.fontSize = 11;
            _toggleStyle.normal.textColor = Color.black;
        }

        private static GUIStyle _toggleStyle;
    }
}
