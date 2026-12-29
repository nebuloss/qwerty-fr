using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace QwertyFr.Installer
{
    /// <summary>
    /// Reads the subset of the Microsoft Keyboard Layout Creator format that the layout
    /// uses. Anything else is an error rather than a silently incomplete keyboard.
    /// </summary>
    public sealed class KlcParser
    {
        private static readonly Regex Token = new Regex("\"[^\"]*\"|[^\\s\"]+");
        private static readonly Dictionary<string, byte> VirtualKeys = new Dictionary<string, byte>
        {
            { "SPACE", 0x20 }, { "DECIMAL", 0x6E }, { "OEM_1", 0xBA }, { "OEM_PLUS", 0xBB },
            { "OEM_COMMA", 0xBC }, { "OEM_MINUS", 0xBD }, { "OEM_PERIOD", 0xBE }, { "OEM_2", 0xBF },
            { "OEM_3", 0xC0 }, { "OEM_4", 0xDB }, { "OEM_5", 0xDC }, { "OEM_6", 0xDD },
            { "OEM_7", 0xDE }, { "OEM_8", 0xDF }, { "OEM_102", 0xE2 },
        };

        private delegate void LineHandler(string[] fields);

        private readonly Dictionary<string, LineHandler> sections;
        private readonly List<int> shiftStates = new List<int>();
        private readonly List<KeyDefinition> keys = new List<KeyDefinition>();
        private readonly List<KeyName> keyNames = new List<KeyName>();
        private readonly List<KeyName> extendedKeyNames = new List<KeyName>();
        private readonly Dictionary<char, string> deadKeyNames = new Dictionary<char, string>();
        private readonly List<KeyValuePair<char, List<KeyValuePair<char, char>>>> deadKeys =
            new List<KeyValuePair<char, List<KeyValuePair<char, char>>>>();
        private string description;
        private string language;

        private KlcParser()
        {
            sections = new Dictionary<string, LineHandler>
            {
                { "KBD", null },
                { "COPYRIGHT", null },
                { "COMPANY", null },
                { "LOCALENAME", null },
                { "LOCALEID", null },
                { "VERSION", null },
                { "ENDKBD", null },
                { "SHIFTSTATE", ReadShiftState },
                { "LAYOUT", ReadKey },
                { "DEADKEY", ReadComposition },
                { "KEYNAME", delegate(string[] fields) { keyNames.Add(ReadKeyName(fields)); } },
                { "KEYNAME_EXT", delegate(string[] fields) { extendedKeyNames.Add(ReadKeyName(fields)); } },
                { "KEYNAME_DEAD", delegate(string[] fields) { deadKeyNames.Add(ReadCharacter(fields[0]), fields[1]); } },
                { "DESCRIPTIONS", delegate { } },
                { "LANGUAGENAMES", delegate(string[] fields) { language = string.Join(" ", fields.Skip(1)); } },
            };
        }

        public static KeyboardLayout ParseFile(string path)
        {
            return Parse(File.ReadAllText(path, Encoding.Unicode));
        }

        public static KeyboardLayout Parse(string text)
        {
            KlcParser parser = new KlcParser();
            parser.ReadLines(text.Split('\n'));
            return parser.CreateLayout();
        }

        private void ReadLines(string[] lines)
        {
            LineHandler handler = null;
            for (int index = 0; index < lines.Length; index++)
            {
                string line = Regex.Replace(lines[index], "//.*", "").Trim();
                if (line.Length == 0 || line[0] == ';')
                {
                    continue;
                }
                string[] fields = Token.Matches(line).Cast<Match>().Select(match => match.Value.Trim('"')).ToArray();
                try
                {
                    LineHandler section;
                    if (sections.TryGetValue(fields[0], out section))
                    {
                        handler = section;
                        OpenSection(fields);
                    }
                    else if (handler != null)
                    {
                        handler(fields);
                    }
                    else
                    {
                        throw new FormatException("unknown keyword " + fields[0]);
                    }
                }
                catch (Exception error)
                {
                    if (error is FormatException || error is IndexOutOfRangeException || error is ArgumentException || error is OverflowException)
                    {
                        throw new FormatException("Line " + (index + 1) + " (" + line + "): " + error.Message, error);
                    }
                    throw;
                }
            }
        }

        private void OpenSection(string[] fields)
        {
            if (fields[0] == "KBD")
            {
                description = fields[2];
            }
            else if (fields[0] == "DEADKEY")
            {
                char accent = ReadCharacter(fields[1]);
                if (deadKeys.Any(deadKey => deadKey.Key == accent))
                {
                    throw new FormatException("this dead key is already defined");
                }
                deadKeys.Add(new KeyValuePair<char, List<KeyValuePair<char, char>>>(accent, new List<KeyValuePair<char, char>>()));
            }
            else if (fields[0] == "LAYOUT" && !shiftStates.SequenceEqual(KeyboardLayout.ShiftStates))
            {
                throw new FormatException("unsupported shift states");
            }
        }

        private void ReadShiftState(string[] fields)
        {
            shiftStates.Add(int.Parse(fields[0], CultureInfo.InvariantCulture));
        }

        private void ReadKey(string[] fields)
        {
            const int FirstOutput = 3;
            if (fields.Length != FirstOutput + shiftStates.Count)
            {
                throw new FormatException("expected " + (FirstOutput + shiftStates.Count) + " columns");
            }
            byte virtualKey;
            if (!VirtualKeys.TryGetValue(fields[1], out virtualKey))
            {
                if (fields[1].Length != 1)
                {
                    throw new FormatException("unknown virtual key " + fields[1]);
                }
                virtualKey = (byte)fields[1][0];
            }
            byte scanCode = ReadHexByte(fields[0]);
            if (keys.Any(key => key.ScanCode == scanCode || key.VirtualKey == virtualKey))
            {
                throw new FormatException("this key is already defined");
            }
            byte capsLock = byte.Parse(fields[2], CultureInfo.InvariantCulture);
            keys.Add(new KeyDefinition(scanCode, virtualKey, capsLock, fields.Skip(FirstOutput).Select(ReadOutput).ToArray()));
        }

        private void ReadComposition(string[] fields)
        {
            List<KeyValuePair<char, char>> compositions = deadKeys[deadKeys.Count - 1].Value;
            KeyValuePair<char, char> composition =
                new KeyValuePair<char, char>(ReadCharacter(fields[0]), ReadCharacter(fields[1]));
            if (compositions.Contains(composition))
            {
                return;
            }
            if (compositions.Any(other => other.Key == composition.Key))
            {
                throw new FormatException("this combination already has another result");
            }
            compositions.Add(composition);
        }

        private static KeyName ReadKeyName(string[] fields)
        {
            return new KeyName(ReadHexByte(fields[0]), fields[1]);
        }

        private static KeyOutput ReadOutput(string field)
        {
            if (field == "-1")
            {
                return KeyOutput.None;
            }
            bool isDead = field.Length > 1 && field.EndsWith("@");
            return new KeyOutput(ReadCharacter(isDead ? field.Substring(0, field.Length - 1) : field), isDead);
        }

        private static char ReadCharacter(string field)
        {
            return field.Length == 1
                ? field[0]
                : (char)ushort.Parse(field, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        }

        private static byte ReadHexByte(string field)
        {
            return byte.Parse(field, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        }

        private KeyboardLayout CreateLayout()
        {
            if (description == null || language == null || keys.Count == 0)
            {
                throw new FormatException("The keyboard has no description, language or keys");
            }
            HashSet<char> used = new HashSet<char>(
                keys.SelectMany(key => key.Outputs).Where(output => output.IsDead).Select(output => output.Character));
            used.SymmetricExceptWith(deadKeys.Select(deadKey => deadKey.Key));
            if (used.Count > 0)
            {
                throw new FormatException("Dead keys without combinations, or on no key: " +
                    string.Join(", ", used.Select(accent => ((int)accent).ToString("x4"))));
            }
            return new KeyboardLayout(
                description, language, keys, deadKeys.Select(CreateDeadKey).ToArray(), keyNames, extendedKeyNames);
        }

        private DeadKey CreateDeadKey(KeyValuePair<char, List<KeyValuePair<char, char>>> source)
        {
            string name;
            if (!deadKeyNames.TryGetValue(source.Key, out name))
            {
                name = "U+" + ((int)source.Key).ToString("X4");
            }
            return new DeadKey(source.Key, name, source.Value);
        }
    }
}
