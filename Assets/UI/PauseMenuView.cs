using UnityEngine;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // In-battle pause menu (Esc): auto-pauses the clock, darkens the field and offers
    // Resume / Restart / Settings / Main Menu / Quit. It registers itself as a modal owner so
    // the gate (BattleBootstrap.UiModalOpen) is computed from all open panels and closing a
    // panel on top of it cannot release the gate. Escape is resolved once per frame by the
    // bootstrap's boundary, so an active gesture cancels first and otherwise this menu toggles
    // regardless of selection or Update ordering.
    public class PauseMenuView : MonoBehaviour
    {
        private const float DesignW = 1920f;
        private const float DesignH = 1080f;
        private const float PanelW = 460f;
        private const float PanelH = 470f;
        private const float ButtonW = 320f;
        private const float ButtonH = 52f;
        private const float ButtonGap = 12f;
        private const float FirstButtonY = 130f;
        private const int PanelDepth = -30; // below Settings (-40) so Settings always draws on top

        public const int ButtonCount = 5;

        private BattleBootstrap _b;
        private bool _open;
        private float _resumeSpeed = 1f;
        private int _focus;

        private GUIStyle _title, _button, _caption;
        private Texture2D _panelTex, _btnTex, _btnHoverTex;

        public bool IsOpen => _open;

        private void Awake()
        {
            _b = GetComponentInParent<BattleBootstrap>();
            if (_b != null) _b.RegisterEscapeHandler(this, BattleBootstrap.EscapePriorityPause, HandleEscape);
        }

        public void Open()
        {
            if (_b == null) _b = GetComponentInParent<BattleBootstrap>();
            if (_open || _b == null || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()) return;
            _open = true;
            _focus = 0;
            _b.RegisterModal(this);
            // Auto-pause: remember the exact pre-menu speed (including "already paused" = 0)
            // and freeze the clock while the menu is up.
            if (_b.Clock != null)
            {
                _resumeSpeed = _b.Clock.GameSpeed;
                _b.Clock.GameSpeed = 0f;
            }
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            if (_b != null) _b.UnregisterModal(this);
            RestoreResumeSpeed();
        }

        private void RestoreResumeSpeed()
        {
            if (_b != null && _b.Clock != null && _b.Flow != null && !_b.Flow.IsEnd())
                _b.Clock.GameSpeed = _resumeSpeed;
        }

        // Single Escape boundary entry for this view. The bootstrap calls it only when no
        // higher-priority modal (Settings) handled the press in this frame.
        private bool HandleEscape()
        {
            if (_b == null || _b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()) return false;
            if (_open) { Close(); return true; }
            // An active tactical gesture owns the first Escape press; SimpleBattleInput's
            // higher-priority handler cancels it and this press never opens the menu.
            if (_b.FormationGestureActive) return false;
            Open();
            return true;
        }

        private void Update()
        {
            if (_b == null) _b = GetComponentInParent<BattleBootstrap>();
            if (_b == null) return;

            // A new battle/restart clears the bootstrap registry: drop local state without
            // restoring the old speed into the fresh battle.
            if (_open && !_b.IsModalOwner(this))
            {
                _open = false;
                _resumeSpeed = 1f;
                return;
            }
            // Leaving the battle or ending it also owns the clock; never re-apply a menu speed.
            if (_open && (_b.MenuVisible || _b.Flow == null || _b.Flow.IsEnd()))
            {
                _open = false;
                _b.UnregisterModal(this);
                return;
            }

            _b.HandleEscapeOnce();
        }

        // ---- Geometry (shared by OnGUI and the PlayMode layout regression test) ----

        public static float LayoutScale(float width, float height)
            => Mathf.Max(0.0001f, Mathf.Min(width / DesignW, height / DesignH));

        public static Rect PanelRect(float width, float height)
        {
            float scale = LayoutScale(width, height);
            float w = PanelW * scale, h = PanelH * scale;
            return new Rect((width - w) * 0.5f, (height - h) * 0.5f, w, h);
        }

        public static Rect ButtonRect(int index, float width, float height)
        {
            float scale = LayoutScale(width, height);
            Rect panel = PanelRect(width, height);
            float bw = ButtonW * scale, bh = ButtonH * scale, gap = ButtonGap * scale;
            float x = panel.x + (panel.width - bw) * 0.5f;
            float y = panel.y + FirstButtonY * scale + index * (bh + gap);
            return new Rect(x, y, bw, bh);
        }

        private static readonly string[] Labels =
            { "RESUME", "RESTART BATTLE", "SETTINGS", "MAIN MENU", "QUIT" };

        private void Activate(int index)
        {
            switch (index)
            {
                case 0:
                    Close();
                    break;
                case 1:
                    Close();
                    if (_b != null) _b.Restart();
                    break;
                case 2:
                    OpenSettings();
                    break;
                case 3:
                    Close();
                    if (_b != null) _b.ReturnToMenu();
                    break;
                case 4:
                    Application.Quit();
                    break;
            }
        }

        private void OpenSettings()
        {
            var settings = GetComponent<SettingsView>();
            if (settings == null) settings = gameObject.AddComponent<SettingsView>();
            settings.Open(); // registered on top; this menu stays open underneath
        }

        private void OnGUI()
        {
            if (_b == null) return;
            if (!_open) return;
            if (!_b.IsModalOwner(this)) { _open = false; _resumeSpeed = 1f; return; }

            EnsureStyles();

            int prevDepth = GUI.depth;
            Color prevColor = GUI.color;
            Matrix4x4 prevMatrix = GUI.matrix;
            bool prevEnabled = GUI.enabled;
            try
            {
                bool top = _b.IsTopModal(this);
                float scale = LayoutScale(Screen.width, Screen.height);
                ApplyFontScale(scale);
                Loc.ApplyFonts(_title, _button, _caption);

                GUI.depth = PanelDepth;
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;

                Rect panel = PanelRect(Screen.width, Screen.height);
                GUI.DrawTexture(panel, _panelTex, ScaleMode.StretchToFill);
                GUI.color = new Color(0.85f, 0.68f, 0.32f, 0.9f);
                GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(panel.x, panel.yMax - 2f, panel.width, 2f), Texture2D.whiteTexture);
                GUI.color = Color.white;

                GUI.Label(new Rect(panel.x, panel.y + 26f * scale, panel.width, 60f * scale), Loc.T("PAUSED"), _title);
                GUI.Label(new Rect(panel.x, panel.y + 86f * scale, panel.width, 24f * scale),
                    Loc.T("The battle waits for your command"), _caption);

                // A higher panel on the stack (Settings) owns clicks: draw the buttons but
                // disable IMGUI so the underlying pause buttons cannot activate.
                GUI.enabled = top;
                if (top) HandleKeyboard();
                if (!_open) return; // keyboard activation may have resumed/restarted/left

                for (int i = 0; i < ButtonCount; i++)
                {
                    Rect rect = ButtonRect(i, Screen.width, Screen.height);
                    if (rect.Contains(Event.current.mousePosition)) _focus = Mathf.Clamp(i, 0, ButtonCount - 1);
                    if (GUI.Button(rect, Loc.T(Labels[i]), _button))
                    {
                        _focus = i;
                        Activate(i);
                        return; // the panel/modal may have changed; redraw on the next pass
                    }
                }

                if (top)
                {
                    Rect focusRect = ButtonRect(_focus, Screen.width, Screen.height);
                    GUI.color = new Color(0.95f, 0.80f, 0.35f, 0.85f);
                    GUI.DrawTexture(new Rect(focusRect.x, focusRect.y, focusRect.width, 2f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(focusRect.x, focusRect.yMax - 2f, focusRect.width, 2f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(focusRect.x, focusRect.y, 2f, focusRect.height), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(focusRect.xMax - 2f, focusRect.y, 2f, focusRect.height), Texture2D.whiteTexture);
                }
            }
            finally
            {
                GUI.enabled = prevEnabled;
                GUI.depth = prevDepth;
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
            }
        }

        // Up/Down move the focused row, Enter activates it. Escape is deliberately not read
        // here: the bootstrap boundary already resolved it before OnGUI runs.
        private void HandleKeyboard()
        {
            Event e = Event.current;
            if (e == null || e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.DownArrow)
            {
                _focus = (_focus + 1) % ButtonCount;
                e.Use();
            }
            else if (e.keyCode == KeyCode.UpArrow)
            {
                _focus = (_focus + ButtonCount - 1) % ButtonCount;
                e.Use();
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                int index = _focus;
                e.Use();
                Activate(index);
            }
        }

        private void ApplyFontScale(float scale)
        {
            _title.fontSize = Mathf.Max(20, Mathf.RoundToInt(44f * scale));
            _button.fontSize = Mathf.Max(12, Mathf.RoundToInt(19f * scale));
            _caption.fontSize = Mathf.Max(11, Mathf.RoundToInt(15f * scale));
        }

        private void EnsureStyles()
        {
            if (_title != null) return;
            _panelTex = Solid(new Color(0.07f, 0.06f, 0.045f, 0.96f));
            _btnTex = Solid(new Color(0.16f, 0.14f, 0.10f, 0.95f));
            _btnHoverTex = Solid(new Color(0.30f, 0.26f, 0.17f, 0.98f));
            var serif = Loc.FontFor(44);
            _title = new GUIStyle(GUI.skin.label)
            {
                font = serif, fontSize = 44, alignment = TextAnchor.MiddleCenter
            };
            _title.normal.textColor = new Color(0.93f, 0.88f, 0.76f);
            _caption = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            _caption.normal.textColor = new Color(0.85f, 0.68f, 0.32f);
            _button = new GUIStyle(GUI.skin.button)
            {
                fontSize = 19, alignment = TextAnchor.MiddleCenter, border = new RectOffset(2, 2, 2, 2)
            };
            _button.normal.background = _btnTex;
            _button.normal.textColor = new Color(0.93f, 0.88f, 0.76f);
            _button.hover.background = _btnHoverTex;
            _button.hover.textColor = new Color(0.95f, 0.80f, 0.35f);
            _button.active.background = _btnHoverTex;
            _button.focused.background = _btnTex;
            _button.focused.textColor = new Color(0.93f, 0.88f, 0.76f);
        }

        private static Texture2D Solid(Color color)
        {
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var px = new Color32[16];
            var c32 = (Color32)color;
            for (int i = 0; i < px.Length; i++) px[i] = c32;
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        private void OnDestroy()
        {
            if (_b != null)
            {
                _b.UnregisterEscapeHandler(this);
                _b.UnregisterModal(this);
            }
            // _title.font is owned by Localization's shared font cache; never destroy it here.
            if (_panelTex != null) Destroy(_panelTex);
            if (_btnTex != null) Destroy(_btnTex);
            if (_btnHoverTex != null) Destroy(_btnHoverTex);
        }
    }
}