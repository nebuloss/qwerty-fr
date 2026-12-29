using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace QwertyFr.Installer
{
    /// <summary>What a key types in one shift state: nothing, a character or a dead key.</summary>
    public struct KeyOutput
    {
        public static readonly KeyOutput None = new KeyOutput();

        public readonly char Character;
        public readonly bool IsDead;

        public KeyOutput(char character, bool isDead)
        {
            Character = character;
            IsDead = isDead;
        }

        public bool IsNone
        {
            get { return Character == '\0'; }
        }

        public override string ToString()
        {
            return IsNone ? "-" : ((int)Character).ToString("x4") + (IsDead ? "@" : "");
        }
    }

    public sealed class KeyDefinition
    {
        public readonly byte ScanCode;
        public readonly byte VirtualKey;

        /// <summary>1 if Caps Lock affects the plain key, plus 4 if it affects AltGr.</summary>
        public readonly byte CapsLock;

        /// <summary>One output per entry of <see cref="KeyboardLayout.ShiftStates"/>.</summary>
        public readonly ReadOnlyCollection<KeyOutput> Outputs;

        public KeyDefinition(byte scanCode, byte virtualKey, byte capsLock, IList<KeyOutput> outputs)
        {
            ScanCode = scanCode;
            VirtualKey = virtualKey;
            CapsLock = capsLock;
            Outputs = new ReadOnlyCollection<KeyOutput>(outputs);
        }
    }

    public sealed class DeadKey
    {
        public readonly char Accent;
        public readonly string Name;

        /// <summary>Pairs of a base character and the resulting character.</summary>
        public readonly ReadOnlyCollection<KeyValuePair<char, char>> Compositions;

        public DeadKey(char accent, string name, IList<KeyValuePair<char, char>> compositions)
        {
            Accent = accent;
            Name = name;
            Compositions = new ReadOnlyCollection<KeyValuePair<char, char>>(compositions);
        }
    }

    public sealed class KeyName
    {
        public readonly byte ScanCode;
        public readonly string Text;

        public KeyName(byte scanCode, string text)
        {
            ScanCode = scanCode;
            Text = text;
        }
    }

    public sealed class KeyboardLayout
    {
        /// <summary>The supported shift states, as sums of 1 (Shift), 2 (Ctrl) and 4 (Alt).</summary>
        public static readonly ReadOnlyCollection<int> ShiftStates =
            new ReadOnlyCollection<int>(new int[] { 0, 1, 2, 6, 7 });

        public readonly string Description;
        public readonly string Language;
        public readonly ReadOnlyCollection<KeyDefinition> Keys;
        public readonly ReadOnlyCollection<DeadKey> DeadKeys;
        public readonly ReadOnlyCollection<KeyName> KeyNames;
        public readonly ReadOnlyCollection<KeyName> ExtendedKeyNames;

        public KeyboardLayout(
            string description, string language, IList<KeyDefinition> keys, IList<DeadKey> deadKeys,
            IList<KeyName> keyNames, IList<KeyName> extendedKeyNames)
        {
            Description = description;
            Language = language;
            Keys = new ReadOnlyCollection<KeyDefinition>(keys);
            DeadKeys = new ReadOnlyCollection<DeadKey>(deadKeys);
            KeyNames = new ReadOnlyCollection<KeyName>(keyNames);
            ExtendedKeyNames = new ReadOnlyCollection<KeyName>(extendedKeyNames);
        }
    }
}
