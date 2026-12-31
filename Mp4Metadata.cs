using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace MediaMetadataEditor
{
    internal static class Mp4Metadata
    {
        public static bool IsExtendedKey(string key)
        {
            return !MediaTools.NativeMp4Tags.Contains(key) &&
                !new[] { "major_brand", "minor_version", "compatible_brands", "creation_time", "duration" }
                    .Contains(key, StringComparer.OrdinalIgnoreCase);
        }

        // Keep the native iTunes metadata and cover art. Store additional fields in
        // a separate QuickTime metadata box inside the final moov atom.
        public static void Append(string path, Dictionary<string, string> previous, Dictionary<string, string> changes)
        {
            var tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in previous.Where(t => IsExtendedKey(t.Key))) tags[entry.Key] = entry.Value;
            foreach (var entry in changes.Where(t => !MediaTools.NativeMp4Tags.Contains(t.Key)))
            {
                if (entry.Value.Length == 0) tags.Remove(entry.Key);
                else tags[entry.Key] = entry.Value;
            }
            if (tags.Count == 0) return;
            var keys = new List<byte[]> { Number(0), Number((uint)tags.Count) };
            var items = new List<byte[]>();
            uint index = 0;
            foreach (var entry in tags)
            {
                keys.Add(Box("mdta", Encoding.UTF8.GetBytes(entry.Key)));
                items.Add(Box(Number(++index), Box("data", Number(1), Number(0), Encoding.UTF8.GetBytes(entry.Value))));
            }
            byte[] metadata = Box("meta", Number(0),
                Box("hdlr", Number(0), Number(0), Encoding.ASCII.GetBytes("mdta"), new byte[13]),
                Box("keys", keys.ToArray()), Box("ilst", items.ToArray()));

            using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var header = new byte[8];
                while (file.Position <= file.Length - header.Length)
                {
                    long position = file.Position;
                    if (file.Read(header, 0, header.Length) != header.Length) break;
                    uint size = ((uint)header[0] << 24) | ((uint)header[1] << 16) | ((uint)header[2] << 8) | header[3];
                    string type = Encoding.ASCII.GetString(header, 4, 4);
                    long boxLength = size;
                    if (size == 1)
                    {
                        if (file.Read(header, 0, header.Length) != header.Length) break;
                        for (int i = 0; i < header.Length; i++)
                            boxLength = i == 0 ? header[i] : checked(boxLength * 256 + header[i]);
                    }
                    if (boxLength < 8 || boxLength > file.Length - position) break;
                    if (type == "moov" && position + boxLength == file.Length && size > 1)
                    {
                        byte[] length = Number(checked(size + (uint)metadata.Length));
                        file.Position = position;
                        file.Write(length, 0, length.Length);
                        file.Position = file.Length;
                        file.Write(metadata, 0, metadata.Length);
                        return;
                    }
                    file.Position = position + boxLength;
                }
            }
            throw new InvalidOperationException("Extended tags require a final MP4 movie header.");
        }

        private static byte[] Number(uint value)
        {
            return new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
        }

        private static byte[] Box(string kind, params byte[][] contents)
        {
            return Box(Encoding.ASCII.GetBytes(kind), contents);
        }

        private static byte[] Box(byte[] kind, params byte[][] contents)
        {
            using (var stream = new MemoryStream())
            {
                byte[] length = Number(checked((uint)(8L + contents.Sum(x => (long)x.Length))));
                stream.Write(length, 0, length.Length);
                stream.Write(kind, 0, kind.Length);
                foreach (var bytes in contents) stream.Write(bytes, 0, bytes.Length);
                return stream.ToArray();
            }
        }
    }
}
