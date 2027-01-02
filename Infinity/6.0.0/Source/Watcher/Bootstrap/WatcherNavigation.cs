using System;
using UnityEngine;

namespace NewIEMod
{
    // Keep one ordered list for the Watcher sidebar. The shared rail scrolls
    // itself, so its entries must not adjust the Watcher category scrollbar.
    internal sealed partial class TitleMenuFocus
    {
        private const string RailHeader = "menu.infinity";
        private string adjustment, returnCategory;
        private bool enterAfterRepaint;

        private static string FeatureLabel(string page)
        {
            return page == "Overview" ? RailHeader : RailHeader + "." + page;
        }

        private bool OnRail
        {
            get { return Selected?.Pane == OptionsPane.Categories &&
                (Label == RailHeader || Label.StartsWith(RailHeader + ".", StringComparison.Ordinal)); }
        }

        internal int FeatureIndex(string[] pages)
        {
            if (!OnRail) return -1;
            for (int i = 0; i < pages.Length; ++i)
                if (Label == FeatureLabel(pages[i])) return i;
            return -1;
        }

        internal void RecordRail(string[] pages, bool collapsed)
        {
            if (Event.current.type != EventType.Repaint || !GUI.enabled) return;
            for (int i = 0; i < pages.Length && (i == 0 || !collapsed); ++i)
                repaintRows.Add(Control(FeatureLabel(pages[i]), i == 0 ? "Infinity features" : pages[i]));
        }

        internal void ReturnToFeature(string page)
        {
            ClearPending();
            UseNavigation();
            SelectLabel(RailHeader);
            SelectLabel(FeatureLabel(page));
        }

        internal bool OnCategory { get { return Selected?.Pane == OptionsPane.Categories; } }
        internal bool CanAdjust { get { return ControllerMode && NavigationActive &&
            Selected?.Pane == OptionsPane.Content && Selected.Adjustable; } }
        internal bool Adjusting { get { return CanAdjust && adjustment == SelectedKey(); } }
        internal void EndAdjustment() { adjustment = null; }

        internal void EnterPage()
        {
            ClearPending();
            returnCategory = SelectedKey();
            // The page currently drawn can still belong to the previous category.
            enterAfterRepaint = true;
        }

        private void RestoreCategory()
        {
            int index = rows.FindIndex(item => item.Pane == OptionsPane.Categories && item.Key == returnCategory);
            if (index >= 0) { Index = index; followFocus = true; }
            else SelectFirst(OptionsPane.Categories);
        }

        private bool NavigateController(TitleMenuCommand command)
        {
            if (command == TitleMenuCommand.Up || command == TitleMenuCommand.Down)
            {
                EndAdjustment();
                int direction = command == TitleMenuCommand.Down ? 1 : -1;
                int target = Index + direction;
                if (target < 0 || target >= rows.Count) return true;
                // Up from the top of the sidebar deliberately reaches chrome.
                // Holding Down never rolls into a different column or toolbar.
                if (Selected.Pane != rows[target].Pane &&
                    (Selected.Pane == OptionsPane.Content || rows[target].Pane == OptionsPane.Content))
                    return true;
                return false;
            }
            if (command == TitleMenuCommand.Accept && CanAdjust)
            {
                adjustment = Adjusting ? null : SelectedKey();
                return true;
            }
            if (command == TitleMenuCommand.Left && OnCategory) return true;
            if (Selected.Pane != OptionsPane.Content || Adjusting) return false;
            if (command == TitleMenuCommand.Left) { RestoreCategory(); return true; }
            return command == TitleMenuCommand.Right;
        }
    }
}
