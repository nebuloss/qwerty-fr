using System;
using System.Collections.Generic;
using System.Linq;

namespace QwertyFr.Installer
{
    /// <summary>Resources of the layout DLL: its display names and version.</summary>
    public sealed class ResourceSet
    {
        private const int StringType = 6;
        private const int VersionType = 16;
        private const int UsEnglish = 0x409;
        private const int StringsPerBlock = 16;

        // Type, then identifier, then content.
        private readonly SortedDictionary<int, SortedDictionary<int, byte[]>> types =
            new SortedDictionary<int, SortedDictionary<int, byte[]>>();

        public void AddString(int id, string text)
        {
            ByteWriter block = new ByteWriter();
            for (int index = 0; index < StringsPerBlock; index++)
            {
                string value = index == id % StringsPerBlock ? text : "";
                block.WriteUInt16(value.Length);
                block.WriteText(value);
            }
            Add(StringType, id / StringsPerBlock + 1, block.ToArray());
        }

        public void AddVersion(Version version, IEnumerable<KeyValuePair<string, string>> values)
        {
            ByteWriter content = new ByteWriter();
            WriteVersionNode(content, "VS_VERSION_INFO", CreateFixedVersion(version), false, delegate
            {
                WriteVersionNode(content, "StringFileInfo", null, true, delegate
                {
                    WriteVersionNode(content, "040904b0", null, true, delegate
                    {
                        foreach (KeyValuePair<string, string> value in values)
                        {
                            WriteVersionText(content, value.Key, value.Value);
                        }
                    });
                });
                WriteVersionNode(content, "VarFileInfo", null, true, delegate
                {
                    ByteWriter translation = new ByteWriter();
                    translation.WriteUInt16(UsEnglish);
                    translation.WriteUInt16(0x4B0); // Unicode.
                    WriteVersionNode(content, "Translation", translation.ToArray(), false, delegate { });
                });
            });
            Add(VersionType, 1, content.ToArray());
        }

        /// <summary>Writes the three levels of directories, then the content.</summary>
        public void Write(SectionWriter section)
        {
            const int DirectorySize = 16, EntrySize = 8, DataEntrySize = 16;
            const uint Subdirectory = 0x80000000;

            KeyValuePair<int, byte[]>[] resources = types.Values.SelectMany(type => type).ToArray();
            int typeDirectories = DirectorySize + EntrySize * types.Count;
            int languageDirectories = typeDirectories + DirectorySize * types.Count + EntrySize * resources.Length;
            int dataEntries = languageDirectories + (DirectorySize + EntrySize) * resources.Length;
            int data = dataEntries + DataEntrySize * resources.Length;

            WriteDirectory(section, types.Count);
            int next = typeDirectories;
            foreach (KeyValuePair<int, SortedDictionary<int, byte[]>> type in types)
            {
                section.WriteUInt32((uint)type.Key);
                section.WriteUInt32(Subdirectory | (uint)next);
                next += DirectorySize + EntrySize * type.Value.Count;
            }
            int index = 0;
            foreach (SortedDictionary<int, byte[]> type in types.Values)
            {
                WriteDirectory(section, type.Count);
                foreach (int id in type.Keys)
                {
                    section.WriteUInt32((uint)id);
                    section.WriteUInt32(Subdirectory | (uint)(languageDirectories + (DirectorySize + EntrySize) * index++));
                }
            }
            for (index = 0; index < resources.Length; index++)
            {
                WriteDirectory(section, 1);
                section.WriteUInt32(UsEnglish);
                section.WriteUInt32((uint)(dataEntries + DataEntrySize * index));
            }
            foreach (KeyValuePair<int, byte[]> resource in resources)
            {
                section.WriteRva(data);
                section.WriteUInt32((uint)resource.Value.Length);
                section.WriteUInt64(0);
                data += resource.Value.Length + 7 & ~7;
            }
            foreach (KeyValuePair<int, byte[]> resource in resources)
            {
                section.WriteBytes(resource.Value);
                section.Align(8);
            }
        }

        private void Add(int type, int id, byte[] content)
        {
            if (!types.ContainsKey(type))
            {
                types.Add(type, new SortedDictionary<int, byte[]>());
            }
            types[type].Add(id, content);
        }

        private static void WriteDirectory(SectionWriter section, int entries)
        {
            section.WriteBytes(new byte[14]);
            section.WriteUInt16(entries);
        }

        private static byte[] CreateFixedVersion(Version version)
        {
            ByteWriter content = new ByteWriter();
            content.WriteUInt32(0xFEEF04BD);
            content.WriteUInt32(0x10000);
            for (int copy = 0; copy < 2; copy++) // File, then product version.
            {
                content.WriteUInt32((uint)(version.Major << 16 | version.Minor));
                content.WriteUInt32((uint)(version.Build << 16));
            }
            content.WriteUInt32(0x3F);
            content.WriteUInt32(0);
            content.WriteUInt32(0x40004); // VOS_NT_WINDOWS32
            content.WriteUInt32(2); // VFT_DLL
            content.WriteUInt32(2); // VFT2_DRV_KEYBOARD
            content.WriteUInt64(0);
            return content.ToArray();
        }

        private static void WriteVersionText(ByteWriter content, string key, string value)
        {
            int start = WriteVersionHeader(content, key, value.Length + 1, true);
            content.WriteTerminatedText(value);
            content.PatchUInt16(start, content.Position - start);
        }

        private static void WriteVersionNode(ByteWriter content, string key, byte[] value, bool isText, Action writeChildren)
        {
            int start = WriteVersionHeader(content, key, value == null ? 0 : value.Length, isText);
            content.WriteBytes(value ?? new byte[0]);
            writeChildren();
            content.PatchUInt16(start, content.Position - start);
        }

        private static int WriteVersionHeader(ByteWriter content, string key, int valueLength, bool isText)
        {
            content.Align(4);
            int start = content.Position;
            content.WriteUInt16(0);
            content.WriteUInt16(valueLength);
            content.WriteUInt16(isText ? 1 : 0);
            content.WriteTerminatedText(key);
            content.Align(4);
            return start;
        }
    }
}
