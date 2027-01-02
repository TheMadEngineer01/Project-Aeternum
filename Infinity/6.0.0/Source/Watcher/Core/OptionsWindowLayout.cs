using System;
using System.Globalization;
using System.IO;
using System.Xml;

namespace NewIEMod.Core
{
    public readonly struct OptionsWindowBounds
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Width;
        public readonly float Height;

        public OptionsWindowBounds(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    public sealed class OptionsWindowLayout
    {
        public const string FileName = "WindowLayout.xml";
        public const int MinimumOpacity = 20;
        public const int MaximumOpacity = 100;
        public const int DefaultOpacity = 85;
        public const int OpacityStep = 5;

        private const float DefaultWidth = 1190f;
        private const float DefaultHeight = 800f;
        private const float Center = 0.5f;
        private const float EdgeMargin = 12f;
        private const string Element = "WindowLayout";
        private const string Version = "1";
        private const int MaximumDocumentCharacters = 8192;
        private const int MaximumDocumentBytes = MaximumDocumentCharacters * 4 + 4;

        // Positions are fractions of available travel, not pixel offsets tied to one display.
        private float horizontalAnchor = Center;
        private float verticalAnchor = Center;
        private float preferredWidth = DefaultWidth;
        private float preferredHeight = DefaultHeight;
        private EditableXmlFile persisted;

        public int OpacityPercent { get; private set; } = DefaultOpacity;
        public bool Maximized { get; private set; }

        public OptionsWindowBounds Bounds(float screenWidth, float screenHeight, float minWidth, float minHeight)
        {
            var horizontal = new DisplayAxis(screenWidth, minWidth);
            var vertical = new DisplayAxis(screenHeight, minHeight);
            // Maximizing changes only the displayed bounds. Keep the restore geometry across displays and restarts.
            float width = Maximized ? horizontal.Maximum : horizontal.Fit(preferredWidth);
            float height = Maximized ? vertical.Maximum : vertical.Fit(preferredHeight);
            return new OptionsWindowBounds(horizontal.Position(width, horizontalAnchor),
                vertical.Position(height, verticalAnchor), width, height);
        }

        public bool SetBounds(OptionsWindowBounds requested, float screenWidth, float screenHeight, float minWidth, float minHeight)
        {
            var horizontal = new DisplayAxis(screenWidth, minWidth);
            var vertical = new DisplayAxis(screenHeight, minHeight);
            float nextHorizontalAnchor = horizontalAnchor;
            float nextVerticalAnchor = verticalAnchor;
            float width = preferredWidth;
            float height = preferredHeight;
            UpdateAxis(horizontal, requested.X, requested.Width, ref nextHorizontalAnchor, ref width);
            UpdateAxis(vertical, requested.Y, requested.Height, ref nextVerticalAnchor, ref height);

            bool changed = width != preferredWidth || height != preferredHeight
                || nextHorizontalAnchor != horizontalAnchor || nextVerticalAnchor != verticalAnchor;
            horizontalAnchor = nextHorizontalAnchor;
            verticalAnchor = nextVerticalAnchor;
            preferredWidth = width;
            preferredHeight = height;
            return changed;
        }

        public bool SetOpacity(float percent)
        {
            float bounded = Clamp(Finite(percent) ? percent : DefaultOpacity, MinimumOpacity, MaximumOpacity);
            int value = (int)Math.Round(bounded / OpacityStep, MidpointRounding.AwayFromZero) * OpacityStep;
            if (value == OpacityPercent) return false;
            OpacityPercent = value;
            return true;
        }

        public bool SetMaximized(bool value)
        {
            if (value == Maximized) return false;
            Maximized = value;
            return true;
        }

        public bool Reset()
        {
            bool changed = horizontalAnchor != Center || verticalAnchor != Center
                || preferredWidth != DefaultWidth || preferredHeight != DefaultHeight || OpacityPercent != DefaultOpacity
                || Maximized;
            horizontalAnchor = Center;
            verticalAnchor = Center;
            preferredWidth = DefaultWidth;
            preferredHeight = DefaultHeight;
            OpacityPercent = DefaultOpacity;
            Maximized = false;
            return changed;
        }

        public static OptionsWindowLayout Read(string root)
        {
            var defaults = new OptionsWindowLayout
                { persisted = new EditableXmlFile(root, FileName, MaximumDocumentBytes) };
            byte[] bytes = defaults.persisted.Read();
            if (bytes == null) return defaults;

            var document = new XmlDocument { XmlResolver = null };
            var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaximumDocumentCharacters };
            try
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var reader = XmlReader.Create(stream, options)) document.Load(reader);
            }
            catch (XmlException)
            {
                return defaults;
            }
            var entry = document.DocumentElement;
            if (entry == null || entry.Name != Element || entry.NamespaceURI.Length != 0 || entry.GetAttribute("version") != Version)
                return defaults;

            defaults.horizontalAnchor = ReadAnchor(entry, "horizontalAnchor");
            defaults.verticalAnchor = ReadAnchor(entry, "verticalAnchor");
            defaults.preferredWidth = PositiveOr(ReadNumber(entry, "width", DefaultWidth), DefaultWidth);
            defaults.preferredHeight = PositiveOr(ReadNumber(entry, "height", DefaultHeight), DefaultHeight);
            defaults.SetOpacity(ReadNumber(entry, "opacityPercent", DefaultOpacity));
            // Missing or invalid attributes keep existing v1 layouts in normal mode.
            string maximized = entry.GetAttribute("maximized").Trim();
            defaults.Maximized = maximized == "1" || string.Equals(maximized, "true", StringComparison.OrdinalIgnoreCase);
            return defaults;
        }

        public void Write(string root)
        {
            var options = new XmlWriterSettings { Indent = true };
            if (persisted == null) persisted = new EditableXmlFile(root, FileName, MaximumDocumentBytes);
            persisted.CheckRoot(root);
            persisted.Write(stream =>
            {
                using (var writer = XmlWriter.Create(stream, options))
                {
                    writer.WriteStartElement(Element);
                    writer.WriteAttributeString("version", Version);
                    writer.WriteAttributeString("horizontalAnchor", XmlConvert.ToString(horizontalAnchor));
                    writer.WriteAttributeString("verticalAnchor", XmlConvert.ToString(verticalAnchor));
                    writer.WriteAttributeString("width", XmlConvert.ToString(preferredWidth));
                    writer.WriteAttributeString("height", XmlConvert.ToString(preferredHeight));
                    writer.WriteAttributeString("opacityPercent", XmlConvert.ToString(OpacityPercent));
                    writer.WriteAttributeString("maximized", XmlConvert.ToString(Maximized));
                    writer.WriteEndElement();
                }
            });
        }

        private static void UpdateAxis(DisplayAxis display, float position, float size, ref float anchor, ref float preferred)
        {
            float displayed = display.Fit(preferred);
            float requested = display.Fit(PositiveOr(size, displayed));
            if (displayed == requested && display.Position(displayed, anchor) == position) return;

            // Moving a fitted window on a smaller screen leaves the larger preferred size intact.
            if (requested != displayed) preferred = requested;
            float travel = display.Maximum - requested;
            if (travel > 0f) anchor = Clamp((Finite(position) ? position - display.Margin : travel * Center) / travel, 0f, 1f);
        }

        private static float ReadAnchor(XmlElement entry, string name)
        {
            float value = ReadNumber(entry, name, Center);
            return value >= 0f && value <= 1f ? value : Center;
        }

        private static float ReadNumber(XmlElement entry, string name, float fallback)
        {
            float value;
            return Single.TryParse(entry.GetAttribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && Finite(value) ? value : fallback;
        }

        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }
        private static float PositiveOr(float value, float fallback) { return Finite(value) && value > 0f ? value : fallback; }
        private static float Clamp(float value, float min, float max) { return Math.Max(min, Math.Min(value, max)); }

        private readonly struct DisplayAxis
        {
            internal readonly float Margin;
            internal readonly float Minimum;
            internal readonly float Maximum;

            internal DisplayAxis(float extent, float minimum)
            {
                extent = PositiveOr(extent, 1f);
                Minimum = Math.Min(PositiveOr(minimum, 1f), extent);
                Margin = Math.Min(EdgeMargin, (extent - Minimum) / 2f);
                Maximum = Math.Max(Minimum, extent - Margin * 2f);
            }

            internal float Fit(float size) { return Clamp(size, Minimum, Maximum); }
            internal float Position(float size, float anchor) { return Margin + (Maximum - size) * anchor; }
        }
    }
}
