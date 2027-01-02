using UnityEngine;

namespace NewIEMod
{
    internal static partial class StrongholdPanel
    {
        // Negative values belong to the overview only. The existing eight page IDs
        // stay in their original order in the detail switcher.
        private const int OverviewPage = -1, MorePage = -2;
        private static GUIStyle buttonBase, headingBase, menuButton, activeRow, caption;
        private static int rowIconSize;

        private static void Navigate(int target)
        {
            requestedPage = target;
            if (page >= 0 && target >= 0) return;
            // The first selectable row occupies the same slot on either side of
            // this transition. Never leave focus on a newly exposed save action.
            var focus = OptionsGui.Focus;
            focus?.SelectLabel(page == OverviewPage ? "Upgrades" : "Overview");
            focus?.ResetScroll();
        }

        internal static bool BackToOverview()
        {
            if (page == OverviewPage || !ModMain.Active || !GameState.IsInGameSession ||
                GameState.InCombat || !Ready(GameState.Stronghold) || !GameState.PlayerInventory || !GlobalVariables.Instance)
                return false;
            requestedPage = OverviewPage;
            return true;
        }

        internal static void DrawUnavailable()
        {
            GUILayout.Label(Loc.Text("Enable IE Mod and unlock Caed Nua. Manage it outside combat after loading."));
            DrawOverview(null, false);
        }

        private static void DrawOverview(Stronghold h, bool more)
        {
            float width = Mathf.Max(1f, WatcherTheme.ContentWidth - 12f);
            float scale = WatcherTheme.TextScale;
            bool wide = width >= Mathf.Max(560f, 440f * scale);
            float diameter = wide ? Mathf.Min(width * .44f, 405f * scale) : Mathf.Min(width, 245f * scale);
            float menuWidth = wide ? width - diameter - 38f : width;
            int icon = Mathf.RoundToInt(Mathf.Min(menuWidth * .15f, 34f * scale));
            EnsureMenuStyles(icon);

            if (wide) GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(menuWidth));
            GUILayout.Space(4);
            GUILayout.Label(Loc.Text("Caed Nua"), WatcherTheme.Heading);
            GUILayout.Space(6f);

            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && h != null;
            try
            {
                DrawMenuRow("Overview", "Overview", OverviewPage, menuWidth, !more);
                if (more)
                {
                    DrawMenuRow(Pages[0], null, 0, menuWidth);
                    DrawMenuRow(Pages[3], null, 3, menuWidth);
                    DrawMenuRow(Pages[5], null, 5, menuWidth);
                    DrawMenuRow(Pages[6], null, 6, menuWidth);
                    DrawMenuRow(Pages[7], null, 7, menuWidth);
                }
                else
                {
                    DrawMenuRow("Upgrades", "Upgrades", 4, menuWidth);
                    DrawMenuRow("Hirelings", "Hirelings", 2, menuWidth);
                    DrawMenuRow("Visitors", "Visitors", 1, menuWidth);
                    DrawMenuRow("More", "More", MorePage, menuWidth);
                }
            }
            finally { GUI.enabled = wasEnabled; }

            if (h != null)
            {
                GUILayout.Space(8f);
                string prestige = Loc.Text("Prestige") + "   " + Number(h.GetPrestige());
                string security = Loc.Text("Security") + "   " + Number(h.GetSecurity());
                bool together = GUI.skin.label.CalcSize(new GUIContent(prestige)).x +
                    GUI.skin.label.CalcSize(new GUIContent(security)).x + 34f <= menuWidth;
                if (together) GUILayout.BeginHorizontal();
                GUILayout.Label(prestige);
                if (together) GUILayout.FlexibleSpace();
                GUILayout.Label(security);
                if (together) GUILayout.EndHorizontal();
                Upcoming(h);
                GUILayout.Label(Loc.Text("Turn") + " " + Number(h.CurrentTurn) + "   •   " + Number(h.AvailableCP) + " CP");
            }
            GUILayout.EndVertical();

            if (wide)
            {
                GUILayout.Space(18f);
                Rect divider = GUILayoutUtility.GetRect(1f, 1f, GUILayout.Width(1), GUILayout.ExpandHeight(true));
                if (Event.current.type == EventType.Repaint)
                {
                    Color previous = GUI.color;
                    GUI.color = new Color(.9f, .77f, .48f, .84f);
                    GUI.DrawTexture(divider, Texture2D.whiteTexture);
                    GUI.color = previous;
                }
                GUILayout.Space(18f);
            }
            else GUILayout.Space(12f);

            GUILayout.BeginVertical(GUILayout.Width(diameter));
            Rect keep = GUILayoutUtility.GetRect(diameter, diameter, GUILayout.ExpandWidth(false));
            if (Event.current.type == EventType.Repaint) WatcherTheme.DrawKeep(keep);
            GUILayout.Label(Loc.Text("Caed Nua"), caption, GUILayout.Width(diameter));
            GUILayout.EndVertical();
            if (wide) GUILayout.EndHorizontal();
        }

        private static void EnsureMenuStyles(int icon)
        {
            if (buttonBase == GUI.skin.button && headingBase == WatcherTheme.Heading && rowIconSize == icon) return;
            buttonBase = GUI.skin.button;
            headingBase = WatcherTheme.Heading;
            rowIconSize = icon;
            menuButton = new GUIStyle(buttonBase)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = Mathf.RoundToInt(19 * WatcherTheme.TextScale),
                fixedWidth = 0,
                fixedHeight = 0,
                wordWrap = true,
                padding = new RectOffset(icon + 28, 12, 6, 6)
            };
            activeRow = new GUIStyle(menuButton) { normal = buttonBase.onNormal, hover = buttonBase.onNormal };
            caption = new GUIStyle(headingBase) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
        }

        private static void DrawMenuRow(string label, string symbol, int target, float width, bool selected = false)
        {
            GUIStyle style = selected ? activeRow : menuButton;
            float minHeight = rowIconSize + 14f;
            float height = Mathf.Max(minHeight, Mathf.Ceil(style.CalcHeight(new GUIContent(Loc.Text(label)), width)));
            if (selected)
                GUILayout.Label(Loc.Text(label), style, GUILayout.Width(width), GUILayout.Height(height));
            else if (OptionsGui.StyledButton(label, label, "Caed Nua", style, GUILayout.Width(width), GUILayout.Height(height)))
                Navigate(target);
            if (symbol != null && Event.current.type == EventType.Repaint)
            {
                var row = GUILayoutUtility.GetLastRect();
                WatcherTheme.DrawIcon(new Rect(row.x + 14f, row.center.y - rowIconSize * .5f, rowIconSize, rowIconSize), symbol);
            }
            GUILayout.Space(4f);
        }
    }
}
