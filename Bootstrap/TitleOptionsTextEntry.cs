using System;
using UnityEngine;

namespace NewIEMod
{
    internal sealed class TitleOptionsTextEntry
    {
        private object activeRequest;
        private string acceptedKey;
        private string acceptedText;

        internal bool NeedsPhysicalKeyboard { get; private set; }
        internal bool NativeEntryActive
        {
            get { return activeRequest != null && UIOnScreenKeyboardWindow.IsOpenThisFrame; }
        }

        internal void Begin(string key, string value, bool pageSearch)
        {
            if (String.IsNullOrEmpty(key) || UIOnScreenKeyboardWindow.IsOpenThisFrame) return;

            // The native window can disappear without invoking its callback during scene teardown.
            // A new request supersedes any such callback that did not complete.
            var request = new object();
            activeRequest = request;
            NeedsPhysicalKeyboard = false;
            try
            {
                if (UIOnScreenKeyboardWindow.TryOpen(pageSearch ? Loc.Text("Find a page") : "IE Mod file path", value ?? String.Empty, pageSearch ? 64 : 1024,
                    false, false, (text, result) => Finish(request, key, text, result)))
                    return;
            }
            catch (Exception error) when (error is UnityException || error is MissingReferenceException
                || error is InvalidOperationException || error is NullReferenceException || error is ArgumentException)
            {
                ModMain.FeatureError("controller text entry", error);
            }

            if (ReferenceEquals(activeRequest, request))
            {
                activeRequest = null;
                NeedsPhysicalKeyboard = true;
            }
        }

        private void Finish(object request, string key, string text, OnScreenKeyboard.ResultType result)
        {
            if (!ReferenceEquals(activeRequest, request)) return;
            activeRequest = null;
            if (result != OnScreenKeyboard.ResultType.OK || text == null) return;

            acceptedKey = key;
            acceptedText = text;
        }

        internal string Read(string key, string value)
        {
            if (acceptedKey == null || !String.Equals(acceptedKey, key, StringComparison.Ordinal)
                || Event.current == null || Event.current.type != EventType.Layout)
                return value;

            string text = acceptedText;
            acceptedKey = null;
            acceptedText = null;
            return text;
        }

        internal void Clear()
        {
            activeRequest = null;
            acceptedKey = null;
            acceptedText = null;
            NeedsPhysicalKeyboard = false;
        }
    }
}
