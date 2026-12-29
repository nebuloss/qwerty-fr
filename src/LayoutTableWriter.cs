using System;
using System.Collections.Generic;
using System.Linq;

namespace QwertyFr.Installer
{
    /// <summary>
    /// Writes a layout as the tables Windows reads, whose structures are declared in
    /// kbd.h of the Windows SDK. Each table is written before those pointing to it.
    /// </summary>
    public sealed class LayoutTableWriter
    {
        private const int NoCharacter = 0xF000;
        private const int DeadCharacter = 0xF001;
        private const byte DeadKeyRow = 0xFF;
        private const byte InvalidShiftState = 0x0F;
        private const ushort NumericKeypadFlag = 0x800;
        private const uint AltGrFlag = 1;
        private const uint TableVersion = 1;

        // Standard PC scan codes. The high byte holds the KBDEXT (1), KBDMULTIVK (2),
        // KBDSPECIAL (4) and KBDNUMPAD (8) flags.
        private static readonly ushort[] ScanCodes =
        {
            0x0FF, 0x01B, 0x031, 0x032, 0x033, 0x034, 0x035, 0x036, 0x037, 0x038, 0x039, 0x030, 0x0BD, 0x0BB, 0x008, 0x009,
            0x051, 0x057, 0x045, 0x052, 0x054, 0x059, 0x055, 0x049, 0x04F, 0x050, 0x0DB, 0x0DD, 0x00D, 0x0A2, 0x041, 0x053,
            0x044, 0x046, 0x047, 0x048, 0x04A, 0x04B, 0x04C, 0x0BA, 0x0DE, 0x0C0, 0x0A0, 0x0DC, 0x05A, 0x058, 0x043, 0x056,
            0x042, 0x04E, 0x04D, 0x0BC, 0x0BE, 0x0BF, 0x1A1, 0x26A, 0x0A4, 0x020, 0x014, 0x070, 0x071, 0x072, 0x073, 0x074,
            0x075, 0x076, 0x077, 0x078, 0x079, 0x390, 0x291, 0xC24, 0xC26, 0xC21, 0x06D, 0xC25, 0xC0C, 0xC27, 0x06B, 0xC23,
            0xC28, 0xC22, 0xC2D, 0xC2E, 0x02C, 0x0FF, 0x0E2, 0x07A, 0x07B, 0x00C, 0x0EE, 0x0F1, 0x0EA, 0x0F9, 0x0F5, 0x0F3,
            0x0FF, 0x0FF, 0x0FB, 0x02F, 0x07C, 0x07D, 0x07E, 0x07F, 0x080, 0x081, 0x082, 0x083, 0x084, 0x085, 0x086, 0x0ED,
            0x0FF, 0x0E9, 0x0FF, 0x0C1, 0x0FF, 0x0FF, 0x087, 0x0FF, 0x0FF, 0x0FF, 0x0FF, 0x0EB, 0x009, 0x0FF, 0x0C2,
        };

        // Pairs of a scan code, prefixed with E0 or E1 by the keyboard, and a virtual key.
        private static readonly ushort[,] ScanCodesE0 =
        {
            { 0x10, 0x1B1 }, { 0x19, 0x1B0 }, { 0x1D, 0x1A3 }, { 0x20, 0x1AD }, { 0x21, 0x1B7 }, { 0x22, 0x1B3 },
            { 0x24, 0x1B2 }, { 0x2E, 0x1AE }, { 0x30, 0x1AF }, { 0x32, 0x1AC }, { 0x35, 0x16F }, { 0x37, 0x12C },
            { 0x38, 0x1A5 }, { 0x47, 0x124 }, { 0x48, 0x126 }, { 0x49, 0x121 }, { 0x4B, 0x125 }, { 0x4D, 0x127 },
            { 0x4F, 0x123 }, { 0x50, 0x128 }, { 0x51, 0x122 }, { 0x52, 0x12D }, { 0x53, 0x12E }, { 0x5B, 0x15B },
            { 0x5C, 0x15C }, { 0x5D, 0x15D }, { 0x5F, 0x15F }, { 0x65, 0x1AA }, { 0x66, 0x1AB }, { 0x67, 0x1A8 },
            { 0x68, 0x1A9 }, { 0x69, 0x1A7 }, { 0x6A, 0x1A6 }, { 0x6B, 0x1B6 }, { 0x6C, 0x1B4 }, { 0x6D, 0x1B5 },
            { 0x1C, 0x10D }, { 0x46, 0x103 },
        };
        private static readonly ushort[,] ScanCodesE1 = { { 0x1D, 0x013 } };

        // Keys missing from .klc files: a virtual key, then its plain, Shift and Ctrl characters.
        private static readonly ushort[][] ControlKeys =
        {
            new ushort[] { 0x08, 0x08, 0x08, 0x7F },
            new ushort[] { 0x1B, 0x1B, 0x1B, 0x1B },
            new ushort[] { 0x0D, 0x0D, 0x0D, 0x0A },
            new ushort[] { 0x03, 0x03, 0x03, 0x03 },
            new ushort[] { 0x09, 0x09, 0x09, NoCharacter },
            new ushort[] { 0x6B, '+', '+', NoCharacter },
            new ushort[] { 0x6F, '/', '/', NoCharacter },
            new ushort[] { 0x6A, '*', '*', NoCharacter },
            new ushort[] { 0x6D, '-', '-', NoCharacter },
        };

        private readonly SectionWriter section;
        private readonly KeyboardLayout layout;

        private LayoutTableWriter(SectionWriter section, KeyboardLayout layout)
        {
            this.section = section;
            this.layout = layout;
        }

        /// <summary>Writes the tables and returns the position of the main one (KBDTABLES).</summary>
        public static int Write(SectionWriter section, KeyboardLayout layout)
        {
            return new LayoutTableWriter(section, layout).WriteTables();
        }

        private int WriteTables()
        {
            int modifiers = WriteModifiers();
            int characters = WriteCharacters();
            int deadKeys = WriteDeadKeys();
            int keyNames = WriteKeyNames(layout.KeyNames);
            int extendedKeyNames = WriteKeyNames(layout.ExtendedKeyNames);
            int deadKeyNames = WriteDeadKeyNames();
            int scanCodes = WriteScanCodes();
            int scanCodesE0 = WritePrefixedScanCodes(ScanCodesE0);
            int scanCodesE1 = WritePrefixedScanCodes(ScanCodesE1);

            section.Align(8);
            int tables = section.Position;
            section.WritePointer(modifiers);
            section.WritePointer(characters);
            section.WritePointer(deadKeys);
            section.WritePointer(keyNames);
            section.WritePointer(extendedKeyNames);
            section.WritePointer(deadKeyNames);
            section.WritePointer(scanCodes);
            section.WriteBytes((byte)ScanCodes.Length);
            section.WritePointer(scanCodesE0);
            section.WritePointer(scanCodesE1);
            section.WriteUInt32(AltGrFlag | TableVersion << 16);
            section.WriteUInt32(0); // No ligatures.
            section.WriteNullPointer();
            section.WriteUInt64(0); // Default keyboard type and subtype.
            return tables;
        }

        private int WriteModifiers()
        {
            int keys = section.Position;
            section.WriteBytes(0x10, 1, 0x11, 2, 0x12, 4, 0, 0); // Shift, Ctrl and Alt.

            section.Align(8);
            int modifiers = section.Position;
            section.WritePointer(keys);
            int highest = KeyboardLayout.ShiftStates.Max();
            section.WriteUInt16(highest);
            for (int state = 0; state <= highest; state++)
            {
                int column = KeyboardLayout.ShiftStates.IndexOf(state);
                section.WriteBytes(column < 0 ? InvalidShiftState : (byte)column);
            }
            return modifiers;
        }

        private int WriteCharacters()
        {
            int columns = KeyboardLayout.ShiftStates.Count;
            section.Align(2);
            int keys = section.Position;
            foreach (KeyDefinition key in layout.Keys)
            {
                WriteCharacterRow(key.VirtualKey, key.CapsLock, key.Outputs.Select(
                    output => output.IsNone ? NoCharacter : output.IsDead ? DeadCharacter : output.Character));
                if (key.Outputs.Any(output => output.IsDead))
                {
                    WriteCharacterRow(DeadKeyRow, 0, key.Outputs.Select(
                        output => output.IsDead ? output.Character : NoCharacter));
                }
            }
            foreach (ushort[] key in ControlKeys)
            {
                IEnumerable<int> characters = key.Skip(1).Select(character => (int)character);
                WriteCharacterRow((byte)key[0], 0, characters.Concat(Enumerable.Repeat(NoCharacter, columns - characters.Count())));
            }
            WriteCharacterRow(0, 0, Enumerable.Repeat(0, columns));

            // Windows searches the tables in order. The numeric keypad comes last so that
            // typing a digit from its character uses the main row.
            int keypad = section.Position;
            for (int digit = 0; digit <= 9; digit++)
            {
                WriteCharacterRow((byte)(0x60 + digit), 0, new int[] { '0' + digit });
            }
            WriteCharacterRow(0, 0, new int[] { 0 });

            section.Align(8);
            int tables = section.Position;
            WriteCharacterTable(keys, columns);
            WriteCharacterTable(keypad, 1);
            section.WriteNullPointer();
            section.WriteUInt64(0);
            return tables;
        }

        private void WriteCharacterRow(byte virtualKey, byte capsLock, IEnumerable<int> characters)
        {
            section.WriteBytes(virtualKey, capsLock);
            foreach (int character in characters)
            {
                section.WriteUInt16(character);
            }
        }

        private void WriteCharacterTable(int rows, int columns)
        {
            section.WritePointer(rows);
            section.WriteBytes((byte)columns, (byte)(2 + 2 * columns));
            section.Align(8);
        }

        private int WriteDeadKeys()
        {
            section.Align(4);
            int position = section.Position;
            foreach (DeadKey deadKey in layout.DeadKeys)
            {
                foreach (KeyValuePair<char, char> composition in deadKey.Compositions)
                {
                    section.WriteUInt16(composition.Key);
                    section.WriteUInt16(deadKey.Accent);
                    section.WriteUInt16(composition.Value);
                    section.WriteUInt16(0);
                }
            }
            section.WriteUInt64(0);
            return position;
        }

        private int WriteKeyNames(ICollection<KeyName> names)
        {
            int[] texts = names.Select(name => WriteText(name.Text)).ToArray();
            section.Align(8);
            int position = section.Position;
            int index = 0;
            foreach (KeyName name in names)
            {
                section.WriteBytes(name.ScanCode);
                section.WritePointer(texts[index++]);
            }
            section.WriteUInt64(0);
            section.WriteNullPointer();
            return position;
        }

        private int WriteDeadKeyNames()
        {
            int[] texts = layout.DeadKeys.Select(deadKey => WriteText(deadKey.Accent + deadKey.Name)).ToArray();
            section.Align(8);
            int position = section.Position;
            foreach (int text in texts)
            {
                section.WritePointer(text);
            }
            section.WriteNullPointer();
            return position;
        }

        private int WriteText(string text)
        {
            section.Align(2);
            int position = section.Position;
            section.WriteTerminatedText(text);
            return position;
        }

        private int WriteScanCodes()
        {
            ushort[] codes = (ushort[])ScanCodes.Clone();
            foreach (KeyDefinition key in layout.Keys)
            {
                // Keypad keys keep their navigation key: Windows derives the digit or the
                // decimal separator from the flag.
                if ((codes[key.ScanCode] & NumericKeypadFlag) == 0)
                {
                    codes[key.ScanCode] = (ushort)(codes[key.ScanCode] & 0xFF00 | key.VirtualKey);
                }
            }
            section.Align(2);
            int position = section.Position;
            Array.ForEach(codes, code => section.WriteUInt16(code));
            return position;
        }

        private int WritePrefixedScanCodes(ushort[,] codes)
        {
            section.Align(2);
            int position = section.Position;
            for (int index = 0; index < codes.GetLength(0); index++)
            {
                section.WriteUInt16(codes[index, 0]);
                section.WriteUInt16(codes[index, 1]);
            }
            section.WriteUInt32(0);
            return position;
        }
    }
}
