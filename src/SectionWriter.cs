using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text;

namespace QwertyFr.Installer
{
    /// <summary>Growing little-endian buffer.</summary>
    public class ByteWriter
    {
        private readonly List<byte> bytes = new List<byte>();

        public int Position
        {
            get { return bytes.Count; }
        }

        public byte[] ToArray()
        {
            return bytes.ToArray();
        }

        public void Align(int alignment)
        {
            while (bytes.Count % alignment != 0)
            {
                bytes.Add(0);
            }
        }

        public void WriteBytes(params byte[] values)
        {
            bytes.AddRange(values);
        }

        public void WriteUInt16(int value)
        {
            WriteBytes((byte)value, (byte)(value >> 8));
        }

        public void WriteUInt32(uint value)
        {
            WriteUInt16((int)(value & 0xFFFF));
            WriteUInt16((int)(value >> 16));
        }

        public void WriteUInt64(ulong value)
        {
            WriteUInt32((uint)value);
            WriteUInt32((uint)(value >> 32));
        }

        public void WriteText(string text)
        {
            WriteBytes(Encoding.Unicode.GetBytes(text));
        }

        public void WriteTerminatedText(string text)
        {
            WriteText(text + "\0");
        }

        public void PatchUInt16(int position, int value)
        {
            bytes[position] = (byte)value;
            bytes[position + 1] = (byte)(value >> 8);
        }
    }

    /// <summary>
    /// Content of an image section, which can refer to its own positions by address.
    /// </summary>
    public sealed class SectionWriter : ByteWriter
    {
        private readonly Architecture architecture;
        private readonly uint sectionRva;
        private readonly List<uint> relocations = new List<uint>();

        public SectionWriter(Architecture architecture, uint sectionRva)
        {
            this.architecture = architecture;
            this.sectionRva = sectionRva;
        }

        /// <summary>Relative addresses of what Windows must adjust when it moves the image.</summary>
        public ReadOnlyCollection<uint> Relocations
        {
            get { return relocations.AsReadOnly(); }
        }

        public uint RvaOf(int position)
        {
            return sectionRva + (uint)position;
        }

        public void WriteRva(int target)
        {
            WriteUInt32(RvaOf(target));
        }

        /// <summary>
        /// Writes a pointer of the layout tables. They always are 64-bit because 64-bit
        /// Windows reads the tables of the 32-bit DLL too.
        /// </summary>
        public void WritePointer(int target)
        {
            Align(8);
            relocations.Add(RvaOf(Position));
            WriteUInt64(architecture.ImageBase + RvaOf(target));
        }

        public void WriteNullPointer()
        {
            Align(8);
            WriteUInt64(0);
        }

        public void WriteAddress32(int target)
        {
            relocations.Add(RvaOf(Position));
            WriteUInt32((uint)architecture.ImageBase + RvaOf(target));
        }
    }
}
