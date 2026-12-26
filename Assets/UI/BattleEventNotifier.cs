using UnityEngine;
using AncientWarfare.Presentation;
using Loc = AncientWarfare.Data.Localization;

namespace AncientWarfare.UI
{
    // Rome II-style notification strip below the top bar (and below any active siege/capture
    // rules chip so they never overlap). Styled with carved stone and bronze trim; clicking a
    // notification smoothly glides the camera to the event's battlefield location.
    public class BattleEventNotifier : MonoBehaviour
    {
        private const float Lifetime = 7f;
        private const float FadeSeconds = 1.5f;
        private const int MaxVisible = 4;
        private const float RowHeight = 28f;
        private const float RowGap = 4f;

        private BattleBootstrap _boot;
        private BattleEventFeed _feed;
        private GUIStyle _text;
        private int _styleVersion = -1;

        private void OnEnable()
        {
            _boot = GetComponentInParent<BattleBootstrap>();
        }

        private void OnGUI()
        {
            if (_boot == null || _boot.MenuVisible || _boot.UiModalOpen) return;
            if (_boot.Flow != null && _boot.Flow.IsEnd()) return;
            if (_feed == null) _feed = _boot.GetComponent<BattleEventFeed>();
            if (_feed == null) return;
            var events = _feed.Events;
            if (events.Count == 0) return;
            EnsureStyles();

            float now = Time.unscaledTime;
            float width = Mathf.Min(540f, Screen.width * 0.52f);
            float x = (Screen.width - width) * 0.5f;
            // Seat cleanly below BattleHudView's battle rules chip when one is active.
            float y = ComputeTopOffset();
            int shown = 0;
            for (int i = events.Count - 1; i >= 0 && shown < MaxVisible; i--)
            {
                BattleEventInfo e = events[i];
                float age = now - e.Time;
                if (age > Lifetime) continue;
                shown++;
                float alpha = age <= Lifetime - FadeSeconds ? 1f : Mathf.Clamp01((Lifetime - age) / FadeSeconds);
                Rect plate = new Rect(x, y, width, RowHeight);
                bool hover = plate.Contains(Event.current.mousePosition);
                Color edge = SeverityColor(e.Severity);
                edge.a *= alpha;

                Color prevColor = GUI.color;
                // Stone banner body + subtle bronze border + severity side crest.
                Color bg = hover
                    ? new Color(0.14f, 0.11f, 0.08f, 0.88f * alpha)
                    : new Color(0.08f, 0.07f, 0.06f, 0.82f * alpha);
                GUI.color = bg;
                GUI.DrawTexture(plate, Texture2D.whiteTexture);
                GUI.color = new Color(RomanTheme.GoldDim.r, RomanTheme.GoldDim.g, RomanTheme.GoldDim.b, 0.65f * alpha);
                GUI.DrawTexture(new Rect(plate.x, plate.y, plate.width, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(plate.x, plate.yMax - 1f, plate.width, 1f), Texture2D.whiteTexture);
                GUI.color = edge;
                GUI.DrawTexture(new Rect(plate.x, plate.y, 4f, plate.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(plate.xMax - 4f, plate.y, 4f, plate.height), Texture2D.whiteTexture);
                GUI.color = prevColor;

                _text.normal.textColor = edge;
                string label = string.IsNullOrEmpty(e.Subject)
                    ? Loc.T(e.TextKey)
                    : Loc.T(e.Subject) + " — " + Loc.T(e.TextKey);
                GUI.Label(plate, label, _text);

                // Click banner to glide camera directly to the battle event.
                if (hover && Event.current.type == EventType.MouseDown && Event.current.button == 0)
                {
                    if (_boot.Camera != null) _boot.Camera.FocusOn(e.Position);
                    Event.current.Use();
                }

                y += RowHeight + RowGap;
            }
        }

        private float ComputeTopOffset()
        {
            bool hasRulesChip = _boot != null && _boot.Flow != null && _boot.Flow.IsBattle()
                && (_boot.Rules.Mode == AncientWarfare.Sim.BattleMode.HoldGround
                    || _boot.Rules.Mode == AncientWarfare.Sim.BattleMode.CitySiege
                    || _boot.Rules.TimeLimitSeconds > 0f);
            // BattleHudView top bar = 40f (BarH) + rules chip (y=BarH+6, h=30 -> yMax=BarH+36).
            return hasRulesChip ? BattleHudView.BarH + 42f : BattleHudView.BarH + 8f;
        }

        private static Color SeverityColor(int severity)
        {
            switch (severity)
            {
                case 2: return new Color(1f, 0.90f, 0.56f);   // general fallen / army breaking
                case 1: return new Color(0.96f, 0.64f, 0.34f); // formation routed
                default: return new Color(0.93f, 0.86f, 0.66f); // gate breached
            }
        }

        private void EnsureStyles()
        {
            if (_text != null && _styleVersion == Loc.StyleVersion) return;
            _styleVersion = Loc.StyleVersion;
            _text = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
            };
            Loc.ApplyFonts(_text);
        }
    }
}
