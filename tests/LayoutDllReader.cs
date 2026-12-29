using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace QwertyFr.Installer.Tests
{
    /// <summary>
    /// Decodes a layout DLL, whether built here or by Microsoft Keyboard Layout Creator.
    /// It shares no code with the builder, so that one mistake cannot hide in both.
    /// </summary>
    public sealed class LayoutDllReader
    {
        private const int NoCharacter = 0xF000;
        private const int DeadCharacter = 0xF001;

        private struct Section
        {
            public uint Rva;
            public uint Size;
            public uint FilePosition;
        }

        public readonly ushort Machine;
        public readonly ushort Subsystem;
        public readonly ushort Characteristics;

        /// <summary>Text form of each table, for comparisons.</summary>
        public readonly SortedDictionary<string, string> Tables = new SortedDictionary<string, string>();

        /// <summary>Outputs by virtual key, then column.</summary>
        public readonly Dictionary<int, KeyOutput[]> Characters = new Dictionary<int, KeyOutput[]>();
        public readonly Dictionary<int, int> CapsLock = new Dictionary<int, int>();
        public readonly List<ushort> ScanCodes = new List<ushort>();

        /// <summary>Results by dead key and base character.</summary>
        public readonly Dictionary<string, char> Compositions = new Dictionary<string, char>();

        private readonly byte[] image;
        private readonly ulong imageBase;
        private readonly uint exports;
        private readonly List<Section> sections = new List<Section>();

        public LayoutDllReader(string path)
        {
            image = File.ReadAllBytes(path);
            int header = BitConverter.ToInt32(image, 0x3C);
            int optional = header + 24;
            Machine = BitConverter.ToUInt16(image, header + 4);
            bool is64Bit = BitConverter.ToUInt16(image, optional) == 0x20B;
            imageBase = is64Bit ? BitConverter.ToUInt64(image, optional + 24) : BitConverter.ToUInt32(image, optional + 28);
            Subsystem = BitConverter.ToUInt16(image, optional + 68);
            Characteristics = BitConverter.ToUInt16(image, optional + 70);
            exports = BitConverter.ToUInt32(image, optional + (is64Bit ? 112 : 96));
            int sectionHeader = optional + BitConverter.ToUInt16(image, header + 20);
            for (int index = 0; index < BitConverter.ToUInt16(image, header + 6); index++, sectionHeader += 40)
            {
                Section section = new Section();
                section.Rva = BitConverter.ToUInt32(image, sectionHeader + 12);
                section.Size = BitConverter.ToUInt32(image, sectionHeader + 16);
                section.FilePosition = BitConverter.ToUInt32(image, sectionHeader + 20);
                sections.Add(section);
            }
            ReadTables(FindTables());
        }

        public static string CompositionKey(char accent, char baseCharacter)
        {
            return ((int)accent).ToString("x4") + "+" + ((int)baseCharacter).ToString("x4");
        }

        private uint FindTables()
        {
            uint ordinalBase = UInt32(exports + 16);
            uint function = UInt32(UInt32(exports + 28) + 4 * (1 - ordinalBase));
            switch (Machine)
            {
                case 0x8664:
                    Expect(Byte(function) == 0x48 && Byte(function + 1) == 0x8D && Byte(function + 2) == 0x05);
                    return function + 7 + UInt32(function + 3);
                case 0xAA64:
                    uint page = UInt32(function), offset = UInt32(function + 4);
                    Expect((page & 0x9F00001F) == 0x90000000 && (offset & 0xFFC003FF) == 0x91000000);
                    int pages = (int)((page >> 5 & 0x7FFFF) << 2 | page >> 29 & 3) << 11 >> 11;
                    return (uint)((function & ~0xFFFu) + (pages << 12)) + (offset >> 10 & 0xFFF);
                default:
                    while (Byte(function) != 0xB8)
                    {
                        function++;
                    }
                    return UInt32(function + 1) - (uint)imageBase;
            }
        }

        private void ReadTables(uint tables)
        {
            ReadModifiers(Pointer(tables));
            ReadCharacters(Pointer(tables + 8));
            ReadDeadKeys(Pointer(tables + 16));
            Tables["key names"] = ReadKeyNames(Pointer(tables + 24));
            Tables["extended key names"] = ReadKeyNames(Pointer(tables + 32));
            ReadScanCodes(Pointer(tables + 48), Byte(tables + 56));
            Tables["scan codes E0"] = ReadPrefixedScanCodes(Pointer(tables + 64));
            Tables["scan codes E1"] = ReadPrefixedScanCodes(Pointer(tables + 72));
            Tables["flags"] = UInt32(tables + 80).ToString("x8");
            Tables["ligatures"] = UInt16(tables + 84) + " " + Pointer(tables + 88);
        }

        private void ReadModifiers(uint modifiers)
        {
            StringBuilder text = new StringBuilder();
            for (uint key = Pointer(modifiers); Byte(key) != 0; key += 2)
            {
                text.AppendFormat("{0:x2}={1} ", Byte(key), Byte(key + 1));
            }
            for (uint state = 0; state <= UInt16(modifiers + 8); state++)
            {
                text.AppendFormat("{0} ", Byte(modifiers + 10 + state));
            }
            Tables["modifiers"] = text.ToString();
        }

        private void ReadCharacters(uint tables)
        {
            StringBuilder text = new StringBuilder();
            for (; Pointer(tables) != 0; tables += 16)
            {
                int columns = Byte(tables + 8);
                uint size = Byte(tables + 9);
                for (uint row = Pointer(tables); Byte(row) != 0; row += size)
                {
                    int virtualKey = Byte(row);
                    int capsLock = Byte(row + 1);
                    int[] values = Enumerable.Range(0, columns).Select(column => (int)UInt16(row + 2 + 2 * (uint)column)).ToArray();
                    bool hasDeadKeys = values.Contains(DeadCharacter);
                    uint accents = row + size;
                    KeyOutput[] outputs = values.Select((value, column) =>
                        value == NoCharacter ? KeyOutput.None :
                        value == DeadCharacter ? new KeyOutput((char)UInt16(accents + 2 + 2 * (uint)column), true) :
                        new KeyOutput((char)value, false)).ToArray();
                    Expect(!Characters.ContainsKey(virtualKey));
                    Characters.Add(virtualKey, outputs);
                    CapsLock.Add(virtualKey, capsLock);
                    // Trailing empty columns depend on how rows are grouped, not on the layout.
                    IEnumerable<KeyOutput> significant = outputs.Reverse().SkipWhile(output => output.IsNone).Reverse();
                    text.AppendFormat("{0:x2}/{1}: {2}\n", virtualKey, capsLock, string.Join(" ", significant));
                    if (hasDeadKeys)
                    {
                        row += size;
                    }
                }
            }
            Tables["characters"] = SortLines(text.ToString());
        }

        private void ReadDeadKeys(uint row)
        {
            for (; UInt32(row) != 0; row += 8)
            {
                Expect(UInt16(row + 6) == 0);
                string key = CompositionKey((char)UInt16(row + 2), (char)UInt16(row));
                if (!Compositions.ContainsKey(key)) // Windows uses the first one.
                {
                    Compositions.Add(key, (char)UInt16(row + 4));
                }
            }
            Tables["dead keys"] = SortLines(string.Join("\n", Compositions.Select(
                composition => composition.Key + "=" + ((int)composition.Value).ToString("x4"))));
        }

        private string ReadKeyNames(uint row)
        {
            StringBuilder text = new StringBuilder();
            for (; Byte(row) != 0; row += 16)
            {
                text.AppendFormat("{0:x2}={1}\n", Byte(row), Text(Pointer(row + 8)));
            }
            return SortLines(text.ToString());
        }

        private void ReadScanCodes(uint codes, int count)
        {
            for (uint index = 0; index < count; index++)
            {
                ScanCodes.Add(UInt16(codes + 2 * index));
            }
            Tables["scan codes"] = string.Join(" ", ScanCodes.Select(code => code.ToString("x3")));
        }

        private string ReadPrefixedScanCodes(uint row)
        {
            StringBuilder text = new StringBuilder();
            for (; Byte(row) != 0; row += 4)
            {
                text.AppendFormat("{0:x2}={1:x3}\n", Byte(row), UInt16(row + 2));
            }
            return SortLines(text.ToString());
        }

        private static string SortLines(string text)
        {
            return string.Join("\n", text.Split('\n').OrderBy(line => line, StringComparer.Ordinal));
        }

        private int FilePosition(uint rva)
        {
            Section section = sections.First(candidate => rva >= candidate.Rva && rva < candidate.Rva + candidate.Size);
            return (int)(rva - section.Rva + section.FilePosition);
        }

        private byte Byte(uint rva)
        {
            return image[FilePosition(rva)];
        }

        private ushort UInt16(uint rva)
        {
            return BitConverter.ToUInt16(image, FilePosition(rva));
        }

        private uint UInt32(uint rva)
        {
            return BitConverter.ToUInt32(image, FilePosition(rva));
        }

        private uint Pointer(uint rva)
        {
            ulong address = BitConverter.ToUInt64(image, FilePosition(rva));
            return address == 0 ? 0 : (uint)(address - imageBase);
        }

        private string Text(uint rva)
        {
            StringBuilder text = new StringBuilder();
            for (; UInt16(rva) != 0; rva += 2)
            {
                text.Append((char)UInt16(rva));
            }
            return text.ToString();
        }

        private static void Expect(bool condition)
        {
            if (!condition)
            {
                throw new InvalidDataException("Unexpected content in the layout DLL");
            }
        }
    }
}
