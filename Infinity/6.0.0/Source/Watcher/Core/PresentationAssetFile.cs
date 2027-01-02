using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace NewIEMod.Core
{
    public readonly struct PngDimensions
    {
        public readonly int Width, Height;
        internal PngDimensions(int width, int height) { Width = width; Height = height; }
    }

    public readonly struct HudFrameBorders
    {
        public readonly int Left, Bottom, Right;
        internal HudFrameBorders(int left, int bottom, int right) { Left = left; Bottom = bottom; Right = right; }
    }

    public static class PresentationAssetFile
    {
        public const int MaximumPngBytes = 32 * 1024 * 1024;
        public const int MaximumTextureDimension = 8192;
        // Unity's decoded four-channel, 8-bit image is at most 128 MiB without mipmaps.
        public const int MaximumTexturePixels = 32 * 1024 * 1024;
        public const int MaximumExpandedPngMetadataBytes = 4 * 1024 * 1024;
        public const int MaximumFrameBytes = 16 * 1024;
        public const int MaximumFrameLineLength = 256;
        public const int MaximumNameListBytes = 1024 * 1024;
        public const int MaximumNameEntries = 4096;
        public const int MaximumNameLineLength = 1024;
        public const int MaximumNameLength = 150;

        private const int PngHeaderBytes = 33;
        private static readonly byte[] PngSignature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        public static byte[] ReadPng(Stream stream, out PngDimensions dimensions, int maximumDimension = MaximumTextureDimension)
        {
            const string description = "Custom PNG";
            int length = GetBoundedLength(stream, MaximumPngBytes, description);
            if (length < PngHeaderBytes) throw new InvalidDataException("Custom PNG has an incomplete image header.");

            var header = new byte[PngHeaderBytes];
            ReadExactly(stream, header, 0, header.Length, description);
            dimensions = InspectPngHeader(header, maximumDimension);

            var bytes = new byte[length];
            Buffer.BlockCopy(header, 0, bytes, 0, header.Length);
            ReadExactly(stream, bytes, header.Length, length - header.Length, description);
            RequireEnd(stream, length, description);
            RequirePngChunkBoundaries(bytes);
            return bytes;
        }

        private static void RequirePngChunkBoundaries(byte[] bytes)
        {
            const uint ihdr = 0x49484452, idat = 0x49444154, iend = 0x49454E44;
            const uint iccp = 0x69434350, ztxt = 0x7A545874, itxt = 0x69545874;
            const int chunkOverhead = 12;
            int offset = PngHeaderBytes;
            bool imageData = false;
            int compressedMetadata = 0, remainingMetadata = MaximumExpandedPngMetadataBytes;
            byte[] scratch = null;
            // Check framing here; Unity's PNG decoder still verifies compression and pixel data.
            while (offset <= bytes.Length - chunkOverhead)
            {
                uint length = ReadBigEndian(bytes, offset);
                uint type = ReadBigEndian(bytes, offset + 4);
                if (type == ihdr || length > bytes.Length - offset - chunkOverhead) break;
                if (type == iccp || type == ztxt || type == itxt)
                {
                    int start = offset + 8, end = start + (int)length;
                    int data = CompressedMetadataStart(bytes, start, end, type == itxt);
                    if (data >= 0)
                    {
                        if (++compressedMetadata > 256) throw new InvalidDataException("Custom PNG contains more than 256 compressed metadata chunks.");
                        if (scratch == null) scratch = new byte[8192];
                        CheckZlibMetadata(bytes, data, end, scratch, ref remainingMetadata);
                    }
                }
                offset += chunkOverhead + (int)length;
                if (type == iend)
                {
                    if (imageData && length == 0 && offset == bytes.Length) return;
                    break;
                }
                if (type == idat && length > 0) imageData = true;
            }
            throw new InvalidDataException("Custom PNG has incomplete or invalid image chunks.");
        }

        private static int CompressedMetadataStart(byte[] bytes, int start, int end, bool internationalText)
        {
            const string badMetadata = "Custom PNG has malformed compressed metadata.";
            int nameEnd = Array.IndexOf(bytes, (byte)0, start, end - start);
            if (nameEnd <= start || nameEnd - start > 79 || nameEnd + 1 >= end) throw new InvalidDataException(badMetadata);
            if (!internationalText)
            {
                if (bytes[nameEnd + 1] != 0) throw new InvalidDataException(badMetadata);
                return nameEnd + 2;
            }

            int flag = bytes[nameEnd + 1];
            if (nameEnd + 2 >= end || flag > 1) throw new InvalidDataException(badMetadata);
            if (flag == 0) return -1;
            if (bytes[nameEnd + 2] != 0) throw new InvalidDataException(badMetadata);
            int languageStart = nameEnd + 3;
            int languageEnd = Array.IndexOf(bytes, (byte)0, languageStart, end - languageStart);
            if (languageEnd < 0) throw new InvalidDataException(badMetadata);
            int translatedStart = languageEnd + 1;
            int translatedEnd = Array.IndexOf(bytes, (byte)0, translatedStart, end - translatedStart);
            if (translatedEnd < 0) throw new InvalidDataException(badMetadata);
            return translatedEnd + 1;
        }

        private static void CheckZlibMetadata(byte[] bytes, int start, int end, byte[] buffer, ref int remaining)
        {
            const string badMetadata = "Custom PNG has malformed compressed metadata.";
            if (end - start < 8) throw new InvalidDataException(badMetadata);
            int method = bytes[start], flags = bytes[start + 1];
            if ((method & 15) != 8 || (method >> 4) > 7 || ((method << 8) + flags) % 31 != 0 || (flags & 32) != 0)
                throw new InvalidDataException(badMetadata);

            // PNG wraps raw deflate in zlib. Bound total expanded data and preserve the original color profile and text chunks.
            uint first = 1, second = 0;
            using (var payload = new MemoryStream(bytes, start + 2, end - start - 6, writable: false))
            using (var inflater = new DeflateStream(payload, CompressionMode.Decompress))
            {
                int read;
                while ((read = inflater.Read(buffer, 0, Math.Min(buffer.Length, remaining + 1))) != 0)
                {
                    if (read > remaining) throw new InvalidDataException("Custom PNG compressed metadata exceeds four MiB after decompression.");
                    remaining -= read;
                    for (int i = 0; i < read; i++)
                    {
                        first = (first + buffer[i]) % 65521;
                        second = (second + first) % 65521;
                    }
                }
            }
            if (((second << 16) | first) != ReadBigEndian(bytes, end - 4)) throw new InvalidDataException(badMetadata);
        }

        private static PngDimensions InspectPngHeader(byte[] bytes, int maximumDimension)
        {
            for (int i = 0; i < PngSignature.Length; i++)
                if (bytes[i] != PngSignature[i]) throw new InvalidDataException("Custom textures must be PNG files.");
            if (ReadBigEndian(bytes, 8) != 13 || ReadBigEndian(bytes, 12) != 0x49484452)
                throw new InvalidDataException("Custom PNG must start with a valid IHDR chunk.");

            uint width = ReadBigEndian(bytes, 16), height = ReadBigEndian(bytes, 20);
            int limit = Math.Min(maximumDimension, MaximumTextureDimension);
            if (limit < 1 || width == 0 || height == 0 || width > (uint)limit || height > (uint)limit
                || (long)width * height > MaximumTexturePixels)
                throw new InvalidDataException("Custom PNG dimensions exceed the supported texture size or pixel count.");
            if (!ValidPngSampleFormat(bytes[24], bytes[25]) || bytes[26] != 0 || bytes[27] != 0 || bytes[28] > 1)
                throw new InvalidDataException("Custom PNG has an unsupported sample format or image header setting.");
            return new PngDimensions((int)width, (int)height);
        }

        private static uint ReadBigEndian(byte[] bytes, int offset)
        {
            return ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) | ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];
        }

        private static bool ValidPngSampleFormat(int depth, int colorType)
        {
            switch (colorType)
            {
                case 0: return depth == 1 || depth == 2 || depth == 4 || depth == 8 || depth == 16;
                case 2:
                case 4:
                case 6: return depth == 8 || depth == 16;
                case 3: return depth == 1 || depth == 2 || depth == 4 || depth == 8;
                default: return false;
            }
        }

        public static HudFrameBorders ReadFrameBorders(Stream stream, PngDimensions dimensions)
        {
            const string description = "A frame's companion .txt";
            byte[] bytes = ReadBytes(stream, MaximumFrameBytes, description);
            using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                var line = new char[MaximumFrameLineLength];
                int left, bottom, right;
                if (!int.TryParse(ReadLine(reader, line, description), NumberStyles.Integer, CultureInfo.InvariantCulture, out left)
                    || !int.TryParse(ReadLine(reader, line, description), NumberStyles.Integer, CultureInfo.InvariantCulture, out bottom)
                    || !int.TryParse(ReadLine(reader, line, description), NumberStyles.Integer, CultureInfo.InvariantCulture, out right)
                    || left < 0 || bottom < 0 || right < 0 || (long)left + right >= dimensions.Width || bottom >= dimensions.Height)
                    throw new InvalidDataException(description + " must contain valid left width, bottom height, and right width in pixels.");
                return new HudFrameBorders(left, bottom, right);
            }
        }

        public static string[] ReadNames(Stream stream, string listName)
        {
            string description = "Backer name list " + listName;
            byte[] bytes = ReadBytes(stream, MaximumNameListBytes, description);
            var names = new List<string>();
            using (var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                var line = new char[MaximumNameLineLength];
                string name;
                while ((name = ReadLine(reader, line, description)) != null)
                {
                    name = name.Trim();
                    if (name.Length == 0) continue;
                    if (name.Length > MaximumNameLength)
                        throw new InvalidDataException(description + " contains a name longer than 150 characters.");
                    if (names.Count == MaximumNameEntries)
                        throw new InvalidDataException(description + " contains more than 4096 names.");
                    names.Add(name);
                }
            }
            if (names.Count == 0) throw new InvalidDataException(description + " is empty.");
            return names.ToArray();
        }

        private static string ReadLine(StreamReader reader, char[] buffer, string description)
        {
            int length = 0;
            int next;
            while ((next = reader.Read()) != -1)
            {
                if (next == '\r' || next == '\n')
                {
                    if (next == '\r' && reader.Peek() == '\n') reader.Read();
                    return new string(buffer, 0, length);
                }
                if (length == buffer.Length) throw new InvalidDataException(description + " contains an overly long line.");
                buffer[length++] = (char)next;
            }
            return length == 0 ? null : new string(buffer, 0, length);
        }

        public static byte[] ReadBytes(Stream stream, int maximumBytes, string description)
        {
            int length = GetBoundedLength(stream, maximumBytes, description);
            var bytes = new byte[length];
            ReadExactly(stream, bytes, 0, length, description);
            RequireEnd(stream, length, description);
            return bytes;
        }

        private static int GetBoundedLength(Stream stream, int maximumBytes, string description)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            long length = stream.Length;
            if (length < 0 || length > maximumBytes)
                throw new InvalidDataException(description + " exceeds " + maximumBytes.ToString(CultureInfo.InvariantCulture) + " bytes.");
            return (int)length;
        }

        private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count, string description)
        {
            int end = offset + count;
            while (offset < end)
            {
                int read = stream.Read(buffer, offset, end - offset);
                if (read == 0) throw new InvalidDataException(description + " became shorter while it was being read.");
                offset += read;
            }
        }

        private static void RequireEnd(Stream stream, int length, string description)
        {
            if (stream.ReadByte() != -1 || stream.Length != length)
                throw new InvalidDataException(description + " changed size while it was being read.");
        }
    }
}
