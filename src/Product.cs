using System;
using System.Collections.ObjectModel;

namespace QwertyFr.Installer
{
    /// <summary>
    /// Identity of the installed product. Everything here is permanent: changing a
    /// value would make upgrades leave the previous version behind.
    /// </summary>
    public static class Product
    {
        public const string Manufacturer = "qwerty-fr";
        public const string ProductTitle = "QWERTY-fr";
        public const string PackageName = "qwerty-fr.msi";
        public const string ProjectUrl = "https://github.com/nebuloss/qwerty-fr";
        public const string DllName = "kbdqwfr.dll";

        // Custom layouts have an identifier starting with "a". Microsoft Keyboard
        // Layout Creator allocates a000, a001... and layout numbers from 00c0, so
        // these stay away from both.
        public const string LayoutId = "a371040c";
        public const string LayoutNumber = "0371";
        public const string LanguageProfile = "040c:" + LayoutId;

        public const string UpgradeCode = "{5805C6F1-3BFE-4609-872B-EAF3FC353ADA}";

        /// <summary>
        /// Product codes of the x64 packages of the original project, made with Microsoft
        /// Keyboard Layout Creator, each release having a variant that swaps Caps Lock and Esc.
        /// </summary>
        public static readonly ReadOnlyCollection<string> LegacyProductCodes = new ReadOnlyCollection<string>(new string[]
        {
            "{8893AC91-4AC0-4EFB-BA90-F196F51297BA}", "{98D95FD9-55E4-48A7-8E87-897091C82690}", // 0.7.3
            "{A6CE2BCE-93C3-4805-AA4A-9B6FE4848C4A}", "{4F15ED29-80AC-43B2-8857-7E985611170E}", // 0.7.1
            "{8565A951-0519-4814-9390-07F52E4CD918}", "{D6312AF5-45C5-4ED1-9CD5-BC6206C4CFA8}", // 0.7
            "{1D820589-8D2C-4BA8-9E3E-F671E7A73B12}", "{B7899B9C-5191-400C-BFC6-E56C641D21A5}", // 0.6
        });

        public const string X64ComponentId = "{B6B0F6AF-346C-46B6-A703-0DA05C445140}";
        public const string Arm64ComponentId = "{B5945A77-7CFF-42CC-AF56-30C5D89DDE61}";
        public const string Wow64ComponentId = "{B509CEEF-66BE-46BF-B3BC-71786D46146E}";
        public const string RegistrationComponentId = "{AB13FED3-A892-4152-A0DB-E74DF966951E}";

        /// <summary>Reads a version of three numbers, all that Windows Installer compares.</summary>
        public static Version ParseVersion(string text)
        {
            Version version;
            if (!Version.TryParse(text, out version) || version.Build < 0 || version.Revision >= 0)
            {
                throw new FormatException("The version must be of the form 1.2.3, not " + text);
            }
            return version;
        }
    }
}
