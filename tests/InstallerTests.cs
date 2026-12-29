using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace QwertyFr.Installer.Tests
{
    /// <summary>
    /// Console test runner: tests.exe layout.klc build-directory [reference.dll]. The
    /// reference is a DLL that Microsoft Keyboard Layout Creator made from the same file.
    /// </summary>
    public static class InstallerTests
    {
        private static string klcPath;
        private static string output;
        private static string reference;
        private static int failures;

        public static int Main(string[] arguments)
        {
            klcPath = arguments[0];
            output = arguments[1];
            reference = arguments.Length > 2 ? arguments[2] : null;
            Console.WriteLine(Environment.Is64BitProcess ? "== 64-bit" : "== 32-bit");

            // This is the only test whose result depends on the process.
            Run("Windows loads the DLL", WindowsLoadsTheDll);
            if (Environment.Is64BitProcess)
            {
                Run("versions have three numbers", VersionsHaveThreeNumbers);
                Run("identical combinations are accepted", IdenticalCombinationsAreAccepted);
                Run("conflicting combinations are refused", ConflictingCombinationsAreRefused);
                Run("incomplete layouts are refused", IncompleteLayoutsAreRefused);
                Run("DLLs have the expected format", DllsHaveTheExpectedFormat);
                Run("DLLs contain the layout", DllsContainTheLayout);
                Run("DLLs are the same for all processors", DllsAreTheSameForAllProcessors);
                Run("layout extends US QWERTY", LayoutExtendsUsQwerty);
                Run("builds are reproducible", BuildsAreReproducible);
                Run("DLLs have a version", DllsHaveAVersion);
                Run("package replaces other versions", PackageReplacesOtherVersions);
                Run("package leaves the language list alone when repairing", PackageRespectsTheLanguageList);
                Run("Windows Installer accepts the package", WindowsInstallerAcceptsThePackage);
                if (reference != null)
                {
                    Run("DLL matches the reference", DllMatchesTheReference);
                }
            }
            Console.WriteLine(failures == 0 ? "all tests passed" : failures + " tests failed");
            return failures == 0 ? 0 : 1;
        }

        private static void VersionsHaveThreeNumbers()
        {
            AreEqual("1.2.3", Product.ParseVersion("1.2.3").ToString());
            foreach (string text in new string[] { "", "1.2", "1.2.3.4", "v1.2.3" })
            {
                Throws<FormatException>(delegate { Product.ParseVersion(text); });
            }
        }

        private static string SmallLayout(string combinations)
        {
            return "KBD\ttest\t\"Test\"\nSHIFTSTATE\n0\n1\n2\n6\n7\nLAYOUT\n" +
                "10\tQ\t1\tq\tQ\t-1\t00b4@\t-1\n" + combinations + "LANGUAGENAMES\n0409\tFrench (France)\nENDKBD\n";
        }

        private static void IdenticalCombinationsAreAccepted()
        {
            KeyboardLayout layout = KlcParser.Parse(SmallLayout("DEADKEY 00b4\n0065\t00e9 // e\n0065\t00e9\n"));
            AreEqual(1, layout.DeadKeys.Single().Compositions.Count);
            AreEqual("French (France)", layout.Language);
            AreEqual("0071 0051 - 00b4@ -", string.Join(" ", layout.Keys.Single().Outputs));
        }

        private static void ConflictingCombinationsAreRefused()
        {
            Throws<FormatException>(delegate { KlcParser.Parse(SmallLayout("DEADKEY 00b4\n0065\t00e9\n0065\t00e8\n")); });
        }

        private static void IncompleteLayoutsAreRefused()
        {
            Throws<FormatException>(delegate { KlcParser.Parse(""); });
            Throws<FormatException>(delegate { KlcParser.Parse(SmallLayout("")); }); // Dead key without combinations.
            Throws<FormatException>(delegate { KlcParser.Parse(SmallLayout("LIGATURE\n")); });
            Throws<FormatException>(delegate { KlcParser.Parse(SmallLayout("DEADKEY 00b4\n0065\n")); });
        }

        private static void DllsHaveTheExpectedFormat()
        {
            foreach (Architecture architecture in Architecture.All)
            {
                LayoutDllReader dll = ReadDll(architecture);
                AreEqual(architecture.Machine, dll.Machine);
                AreEqual((ushort)1, dll.Subsystem);
                AreEqual(0x140, dll.Characteristics & 0x140); // ASLR and NX.

                uint storedChecksum, actualChecksum;
                AreEqual(0u, NativeMethods.MapFileAndCheckSum(DllPath(architecture), out storedChecksum, out actualChecksum));
                AreEqual(actualChecksum, storedChecksum);
            }
        }

        private static void DllsContainTheLayout()
        {
            const int DecimalKey = 0x6E, DeleteKey = 0x2E;
            KeyboardLayout layout = KlcParser.ParseFile(klcPath);
            LayoutDllReader dll = ReadDll(Architecture.X64);
            foreach (KeyDefinition key in layout.Keys)
            {
                AreEqual(key.VirtualKey == DecimalKey ? DeleteKey : key.VirtualKey, dll.ScanCodes[key.ScanCode] & 0xFF);
                AreEqual((int)key.CapsLock, dll.CapsLock[key.VirtualKey]);
                AreEqual(string.Join(" ", key.Outputs), string.Join(" ", dll.Characters[key.VirtualKey]));
            }
            foreach (DeadKey deadKey in layout.DeadKeys)
            {
                foreach (KeyValuePair<char, char> composition in deadKey.Compositions)
                {
                    AreEqual(composition.Value, dll.Compositions[LayoutDllReader.CompositionKey(deadKey.Accent, composition.Key)]);
                }
            }
            AreEqual(layout.DeadKeys.Sum(deadKey => deadKey.Compositions.Count), dll.Compositions.Count);
        }

        private static void DllsAreTheSameForAllProcessors()
        {
            AreSameTables(ReadDll(Architecture.X64), ReadDll(Architecture.Arm64));
            AreSameTables(ReadDll(Architecture.X64), ReadDll(Architecture.Wow64));
        }

        private static void DllMatchesTheReference()
        {
            AreSameTables(new LayoutDllReader(reference), ReadDll(Architecture.X64));
        }

        private static void LayoutExtendsUsQwerty()
        {
            const string Plain = "`1234567890-=[]\\;',./abcdefghijklmnopqrstuvwxyz";
            const string Shifted = "~!@#$%^&*()_+{}|:\"<>?ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            const int IsoKey = 0xE2, FirstKeypadKey = 0x60, LastKeypadKey = 0x6F;
            Dictionary<char, char> actual = ReadDll(Architecture.X64).Characters
                .Where(key => key.Key != IsoKey && (key.Key < FirstKeypadKey || key.Key > LastKeypadKey))
                .Where(key => key.Value[0].Character > ' ')
                .ToDictionary(key => key.Value[0].Character, key => key.Value[1].Character);
            AreEqual(Plain.Length, actual.Count);
            for (int index = 0; index < Plain.Length; index++)
            {
                AreEqual(Shifted[index], actual[Plain[index]]);
            }
        }

        private static void BuildsAreReproducible()
        {
            FileVersionInfo version = FileVersionInfo.GetVersionInfo(DllPath(Architecture.X64));
            LayoutDllBuilder builder = new LayoutDllBuilder(KlcParser.ParseFile(klcPath), new Version(version.FileVersion));
            foreach (Architecture architecture in Architecture.All)
            {
                IsTrue(builder.Build(architecture).SequenceEqual(File.ReadAllBytes(DllPath(architecture))), architecture.Name);
            }
        }

        private static void DllsHaveAVersion()
        {
            string description = KlcParser.ParseFile(klcPath).Description;
            foreach (Architecture architecture in Architecture.All)
            {
                FileVersionInfo version = FileVersionInfo.GetVersionInfo(DllPath(architecture));
                AreEqual(description, version.FileDescription);
                AreEqual(version.FileVersion, version.FileMajorPart + "." + version.FileMinorPart + "." + version.FileBuildPart);
            }
        }

        private static void WindowsLoadsTheDll()
        {
            const int DescriptionId = 1000, LanguageId = 1100;
            string path = DllPath(Environment.Is64BitProcess ? Architecture.X64 : Architecture.Wow64);
            KeyboardLayout layout = KlcParser.ParseFile(klcPath);
            IntPtr module = NativeMethods.LoadLibrary(path);
            IsTrue(module != IntPtr.Zero, "error " + Marshal.GetLastWin32Error());
            try
            {
                IntPtr address = NativeMethods.GetProcAddress(module, new IntPtr(1));
                IsTrue(address != IntPtr.Zero, "no function with ordinal 1");
                GetTables getTables = (GetTables)Marshal.GetDelegateForFunctionPointer(address, typeof(GetTables));
                IntPtr tables = new IntPtr((long)getTables());

                // Windows has moved the DLL, so these are right only if it could adjust them.
                IntPtr modifiers = new IntPtr(Marshal.ReadInt64(tables));
                IntPtr modifierKeys = new IntPtr(Marshal.ReadInt64(modifiers));
                AreEqual((byte)0x10, Marshal.ReadByte(modifierKeys));

                AreEqual(layout.Description, LoadText(module, DescriptionId));
                AreEqual(layout.Language, LoadText(module, LanguageId));
            }
            finally
            {
                NativeMethods.FreeLibrary(module);
            }
        }

        private static string LoadText(IntPtr module, uint id)
        {
            StringBuilder text = new StringBuilder(256);
            NativeMethods.LoadString(module, id, text, text.Capacity);
            return text.ToString();
        }

        private static void PackageReplacesOtherVersions()
        {
            const string SameVersionAndOlder = "769";
            using (MsiDatabase package = MsiDatabase.OpenRead(PackagePath))
            {
                Dictionary<string, string[]> rules = package.Query(
                    "SELECT `ActionProperty`, `UpgradeCode`, `Attributes`, `VersionMax` FROM `Upgrade`").ToDictionary(row => row[0]);
                string version = package.Query("SELECT `Value` FROM `Property` WHERE `Property` = 'ProductVersion'").Single()[0];
                AreEqual(Product.UpgradeCode, rules["OLDERVERSIONFOUND"][1]);
                AreEqual(SameVersionAndOlder, rules["OLDERVERSIONFOUND"][2]);
                AreEqual(version, rules["OLDERVERSIONFOUND"][3]);
            }
        }

        private static void PackageRespectsTheLanguageList()
        {
            using (MsiDatabase package = MsiDatabase.OpenRead(PackagePath))
            {
                Dictionary<string, string> conditions = package.Query(
                    "SELECT `Action`, `Condition` FROM `InstallExecuteSequence`").ToDictionary(row => row[0], row => row[1]);
                AreEqual("NOT Installed AND NOT OLDERVERSIONFOUND", conditions["AddLayout"]);
                AreEqual("REMOVE = \"ALL\" AND NOT UPGRADINGPRODUCTCODE", conditions["RemoveLayout"]);
            }
        }

        /// <summary>
        /// Lets Windows Installer plan the installation. Nothing gets installed, because the
        /// actions changing the system are not run.
        /// </summary>
        private static void WindowsInstallerAcceptsThePackage()
        {
            const uint NoInterface = 2, IgnoreMachineState = 1;
            const int InstallLocally = 3, InstallFailure = 1603;
            uint session;
            NativeMethods.MsiSetInternalUI(NoInterface, IntPtr.Zero);
            AreEqual(0, NativeMethods.MsiOpenPackageEx(PackagePath, IgnoreMachineState, out session));
            try
            {
                AreEqual(0, NativeMethods.MsiDoAction(session, "AppSearch"));
                bool hasLegacyPackage = Product.LegacyProductCodes.Any(IsInstalled);
                AreEqual(hasLegacyPackage ? InstallFailure : 0, NativeMethods.MsiDoAction(session, "LaunchConditions"));
                foreach (string action in new string[] { "CostInitialize", "FileCost", "CostFinalize" })
                {
                    IsTrue(NativeMethods.MsiDoAction(session, action) == 0, action);
                }
                bool isArm64 = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE", EnvironmentVariableTarget.Machine) == "ARM64";
                Dictionary<string, bool> expected = new Dictionary<string, bool>
                {
                    { "LayoutX64", !isArm64 },
                    { "LayoutArm64", isArm64 },
                    { "LayoutWow64", true },
                    { "LayoutRegistration", true },
                };
                foreach (KeyValuePair<string, bool> component in expected)
                {
                    int installed, action;
                    AreEqual(0, NativeMethods.MsiGetComponentState(session, component.Key, out installed, out action));
                    IsTrue((action == InstallLocally) == component.Value, component.Key + " has state " + action);
                }
            }
            finally
            {
                NativeMethods.MsiCloseHandle(session);
            }
        }

        private static bool IsInstalled(string productCode)
        {
            const string Uninstall = "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\";
            using (RegistryKey key = Registry.LocalMachine.OpenSubKey(Uninstall + productCode))
            {
                return key != null;
            }
        }

        private static string PackagePath
        {
            get { return Path.GetFullPath(Path.Combine(output, Product.PackageName)); }
        }

        private static string DllPath(Architecture architecture)
        {
            return Path.GetFullPath(Path.Combine(output, architecture.Name, Product.DllName));
        }

        private static LayoutDllReader ReadDll(Architecture architecture)
        {
            return new LayoutDllReader(DllPath(architecture));
        }

        private static void AreSameTables(LayoutDllReader expected, LayoutDllReader actual)
        {
            AreEqual(string.Join(",", expected.Tables.Keys), string.Join(",", actual.Tables.Keys));
            foreach (string name in expected.Tables.Keys)
            {
                IsTrue(expected.Tables[name] == actual.Tables[name], name + " differ");
            }
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                Console.WriteLine("ok    " + name);
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL  " + name + ": " + error);
            }
        }

        private static void AreEqual<T>(T expected, T actual)
        {
            IsTrue(EqualityComparer<T>.Default.Equals(expected, actual), "expected <" + expected + ">, got <" + actual + ">");
        }

        private static void IsTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }
            throw new InvalidOperationException("expected " + typeof(T).Name);
        }

        private delegate ulong GetTables();

        private static class NativeMethods
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            public static extern IntPtr LoadLibrary(string path);
            [DllImport("kernel32.dll")]
            public static extern bool FreeLibrary(IntPtr module);
            [DllImport("kernel32.dll")]
            public static extern IntPtr GetProcAddress(IntPtr module, IntPtr ordinal);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            public static extern int LoadString(IntPtr module, uint id, StringBuilder text, int size);
            [DllImport("imagehlp.dll", CharSet = CharSet.Unicode)]
            public static extern uint MapFileAndCheckSum(string path, out uint stored, out uint actual);
            [DllImport("msi.dll")]
            public static extern uint MsiSetInternalUI(uint level, IntPtr window);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiOpenPackageEx(string path, uint options, out uint session);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiDoAction(uint session, string action);
            [DllImport("msi.dll", CharSet = CharSet.Unicode)]
            public static extern int MsiGetComponentState(uint session, string component, out int installed, out int action);
            [DllImport("msi.dll")]
            public static extern int MsiCloseHandle(uint handle);
        }
    }
}
