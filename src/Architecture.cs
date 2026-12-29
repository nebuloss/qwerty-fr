namespace QwertyFr.Installer
{
    /// <summary>
    /// What differs between processors in a layout DLL: the image format and the only
    /// function, which returns the address of the layout tables.
    /// </summary>
    public abstract class Architecture
    {
        public static readonly Architecture X64 = new X64Architecture();
        public static readonly Architecture Arm64 = new Arm64Architecture();

        /// <summary>32-bit DLL for the 32-bit programs of 64-bit Windows.</summary>
        public static readonly Architecture Wow64 = new Wow64Architecture();

        public static readonly Architecture[] All = { X64, Arm64, Wow64 };

        public readonly string Name;
        public readonly ushort Machine;
        public readonly bool Is64Bit;

        private Architecture(string name, ushort machine, bool is64Bit)
        {
            Name = name;
            Machine = machine;
            Is64Bit = is64Bit;
        }

        public ulong ImageBase
        {
            get { return Is64Bit ? 0x180000000UL : 0x10000000UL; }
        }

        /// <summary>IMAGE_REL_BASED_DIR64 or IMAGE_REL_BASED_HIGHLOW.</summary>
        public int RelocationType
        {
            get { return Is64Bit ? 10 : 3; }
        }

        /// <summary>Writes a function returning the address of a position of the section.</summary>
        public abstract void WriteGetAddress(SectionWriter section, int target);

        private sealed class X64Architecture : Architecture
        {
            public X64Architecture() : base("x64", 0x8664, true)
            {
            }

            public override void WriteGetAddress(SectionWriter section, int target)
            {
                section.WriteBytes(0x48, 0x8D, 0x05); // lea rax, [rip + offset]
                section.WriteUInt32((uint)(target - (section.Position + 4)));
                section.WriteBytes(0xC3); // ret
            }
        }

        private sealed class Arm64Architecture : Architecture
        {
            public Arm64Architecture() : base("arm64", 0xAA64, true)
            {
            }

            public override void WriteGetAddress(SectionWriter section, int target)
            {
                uint address = section.RvaOf(target);
                uint pages = (address >> 12) - (section.RvaOf(section.Position) >> 12);
                section.WriteUInt32(0x90000000 | (pages & 3) << 29 | (pages >> 2 & 0x7FFFF) << 5); // adrp x0, page
                section.WriteUInt32(0x91000000 | (address & 0xFFF) << 10); // add x0, x0, offset
                section.WriteUInt32(0xD65F03C0); // ret
            }
        }

        private sealed class Wow64Architecture : Architecture
        {
            public Wow64Architecture() : base("wow64", 0x014C, false)
            {
            }

            public override void WriteGetAddress(SectionWriter section, int target)
            {
                section.WriteBytes(0xB8); // mov eax, address
                section.WriteAddress32(target);
                section.WriteBytes(0x33, 0xD2); // xor edx, edx
                section.WriteBytes(0xC3); // ret
            }
        }
    }
}
