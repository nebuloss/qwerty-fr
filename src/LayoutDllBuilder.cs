using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace QwertyFr.Installer
{
    /// <summary>
    /// Builds the layout DLL. It holds data and a function of three instructions, so it is
    /// written directly rather than with a compiler and a linker.
    /// </summary>
    public sealed class LayoutDllBuilder
    {
        // Windows expects these identifiers in the registration of the layout.
        public const int DescriptionStringId = 1000;
        public const int LanguageStringId = 1100;

        private const string FunctionName = "KbdLayerDescriptor";
        private const int SectionAlignment = 0x1000;
        private const int FileAlignment = 0x200;
        private const int DosHeaderSize = 0x40;
        private const int CoffHeaderSize = 24;
        private const int ChecksumOffset = DosHeaderSize + CoffHeaderSize + 64;

        private sealed class Section
        {
            public readonly string Name;
            public readonly uint Rva;
            public readonly uint Flags;
            public readonly byte[] Content;

            public Section(string name, uint rva, uint flags, byte[] content)
            {
                Name = name;
                Rva = rva;
                Flags = flags;
                Content = content;
            }

            public uint End
            {
                get { return RoundUp(Rva + (uint)Content.Length, SectionAlignment); }
            }

            public uint FileSize
            {
                get { return RoundUp((uint)Content.Length, FileAlignment); }
            }
        }

        private readonly KeyboardLayout layout;
        private readonly Version version;

        public LayoutDllBuilder(KeyboardLayout layout, Version version)
        {
            this.layout = layout;
            this.version = version;
        }

        public byte[] Build(Architecture architecture)
        {
            const uint CodeFlags = 0x60000020, DataFlags = 0x40000040, DiscardableFlags = 0x42000040;

            // Like in the layouts of Windows, everything it reads is in the .data section,
            // which is executable because it contains the function too.
            SectionWriter data = new SectionWriter(architecture, SectionAlignment);
            int tables = LayoutTableWriter.Write(data, layout);
            data.Align(16);
            int function = data.Position;
            architecture.WriteGetAddress(data, tables);
            int exports = WriteExports(data, function);
            int exportsSize = data.Position - exports;
            Section dataSection = new Section(".data", SectionAlignment, CodeFlags, data.ToArray());

            SectionWriter resources = new SectionWriter(architecture, dataSection.End);
            CreateResources().Write(resources);
            Section resourceSection = new Section(".rsrc", dataSection.End, DataFlags, resources.ToArray());

            byte[] relocations = CreateRelocations(data.Relocations, architecture.RelocationType);
            Section relocationSection = new Section(".reloc", resourceSection.End, DiscardableFlags, relocations);

            Section[] sections = { dataSection, resourceSection, relocationSection };
            Dictionary<int, KeyValuePair<uint, int>> directories = new Dictionary<int, KeyValuePair<uint, int>>
            {
                { 0, new KeyValuePair<uint, int>(data.RvaOf(exports), exportsSize) },
                { 2, new KeyValuePair<uint, int>(resourceSection.Rva, resourceSection.Content.Length) },
                { 5, new KeyValuePair<uint, int>(relocationSection.Rva, relocationSection.Content.Length) },
            };
            return WriteImage(architecture, sections, directories);
        }

        private ResourceSet CreateResources()
        {
            ResourceSet resources = new ResourceSet();
            resources.AddString(DescriptionStringId, layout.Description);
            resources.AddString(LanguageStringId, layout.Language);
            resources.AddVersion(version, new Dictionary<string, string>
            {
                { "CompanyName", Product.Manufacturer },
                { "FileDescription", layout.Description },
                { "FileVersion", version.ToString() },
                { "OriginalFilename", Product.DllName },
                { "ProductName", Product.ProductTitle },
                { "ProductVersion", version.ToString() },
            });
            return resources;
        }

        private static int WriteExports(SectionWriter section, int function)
        {
            const int DirectorySize = 40;
            section.Align(4);
            int directory = section.Position;
            int functions = directory + DirectorySize;
            int names = functions + 4;
            int ordinals = names + 4;
            int dllName = ordinals + 2;
            int functionName = dllName + Product.DllName.Length + 1;

            section.WriteBytes(new byte[12]);
            section.WriteRva(dllName);
            section.WriteUInt32(1); // Windows looks for ordinal 1.
            section.WriteUInt32(1);
            section.WriteUInt32(1);
            section.WriteRva(functions);
            section.WriteRva(names);
            section.WriteRva(ordinals);

            section.WriteRva(function);
            section.WriteRva(functionName);
            section.WriteUInt16(0);
            section.WriteBytes(Encoding.ASCII.GetBytes(Product.DllName + "\0" + FunctionName + "\0"));
            return directory;
        }

        private static byte[] CreateRelocations(IEnumerable<uint> addresses, int type)
        {
            const uint PageMask = 0xFFF;
            ByteWriter content = new ByteWriter();
            foreach (IGrouping<uint, uint> page in addresses.OrderBy(address => address).GroupBy(address => address & ~PageMask))
            {
                int entries = page.Count() + 1 & ~1; // Blocks are 32-bit aligned.
                content.WriteUInt32(page.Key);
                content.WriteUInt32((uint)(8 + 2 * entries));
                foreach (uint address in page)
                {
                    content.WriteUInt16(type << 12 | (int)(address & PageMask));
                }
                content.Align(4);
            }
            return content.ToArray();
        }

        private static byte[] WriteImage(
            Architecture architecture, Section[] sections, Dictionary<int, KeyValuePair<uint, int>> directories)
        {
            const int DirectoryCount = 16;
            ByteWriter image = new ByteWriter();
            image.WriteBytes((byte)'M', (byte)'Z');
            image.WriteBytes(new byte[DosHeaderSize - 6]);
            image.WriteUInt32(DosHeaderSize);

            image.WriteBytes((byte)'P', (byte)'E', 0, 0);
            image.WriteUInt16(architecture.Machine);
            image.WriteUInt16(sections.Length);
            image.WriteBytes(new byte[12]); // No timestamp, so that builds are reproducible.
            image.WriteUInt16((architecture.Is64Bit ? 112 : 96) + 8 * DirectoryCount);
            image.WriteUInt16(architecture.Is64Bit ? 0x2022 : 0x2102); // An executable DLL.

            image.WriteUInt16(architecture.Is64Bit ? 0x20B : 0x10B);
            image.WriteBytes(14, 0);
            image.WriteUInt32(sections[0].FileSize);
            image.WriteUInt32((uint)sections.Skip(1).Sum(section => section.FileSize));
            image.WriteUInt32(0);
            image.WriteUInt32(0); // No entry point.
            image.WriteUInt32(sections[0].Rva);
            if (architecture.Is64Bit)
            {
                image.WriteUInt64(architecture.ImageBase);
            }
            else
            {
                image.WriteUInt32(sections[1].Rva);
                image.WriteUInt32((uint)architecture.ImageBase);
            }
            image.WriteUInt32(SectionAlignment);
            image.WriteUInt32(FileAlignment);
            image.WriteUInt32(10); // Windows 10
            image.WriteUInt32(0);
            image.WriteUInt32(10);
            image.WriteUInt32(0);
            image.WriteUInt32(sections.Last().End);
            image.WriteUInt32(FileAlignment); // All headers fit in one unit.
            image.WriteUInt32(0); // Checksum, set below.
            image.WriteUInt16(1); // Native subsystem
            image.WriteUInt16(architecture.Is64Bit ? 0x160 : 0x540); // ASLR and NX.
            foreach (uint size in new uint[] { 0x100000, 0x1000, 0x100000, 0x1000 }) // Stack and heap.
            {
                if (architecture.Is64Bit)
                {
                    image.WriteUInt64(size);
                }
                else
                {
                    image.WriteUInt32(size);
                }
            }
            image.WriteUInt32(0);
            image.WriteUInt32(DirectoryCount);
            for (int index = 0; index < DirectoryCount; index++)
            {
                KeyValuePair<uint, int> directory;
                directories.TryGetValue(index, out directory);
                image.WriteUInt32(directory.Key);
                image.WriteUInt32((uint)directory.Value);
            }

            uint filePosition = FileAlignment;
            foreach (Section section in sections)
            {
                image.WriteBytes(Encoding.ASCII.GetBytes(section.Name.PadRight(8, '\0')));
                image.WriteUInt32((uint)section.Content.Length);
                image.WriteUInt32(section.Rva);
                image.WriteUInt32(section.FileSize);
                image.WriteUInt32(filePosition);
                image.WriteBytes(new byte[12]);
                image.WriteUInt32(section.Flags);
                filePosition += section.FileSize;
            }
            foreach (Section section in sections)
            {
                image.Align(FileAlignment);
                image.WriteBytes(section.Content);
            }
            image.Align(FileAlignment);
            return WithChecksum(image.ToArray());
        }

        private static byte[] WithChecksum(byte[] image)
        {
            uint sum = 0;
            for (int index = 0; index < image.Length; index += 2)
            {
                sum += BitConverter.ToUInt16(image, index);
                sum = (sum & 0xFFFF) + (sum >> 16);
            }
            BitConverter.GetBytes(sum + (uint)image.Length).CopyTo(image, ChecksumOffset);
            return image;
        }

        private static uint RoundUp(uint value, uint alignment)
        {
            return (value + alignment - 1) / alignment * alignment;
        }
    }
}
