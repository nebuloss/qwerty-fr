using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QwertyFr.Installer
{
    /// <summary>Builds the Windows Installer package from the layout DLLs.</summary>
    public sealed class PackageBuilder
    {
        private const int LocalMachine = 2;
        private const string CabinetName = "layout.cab";
        private const string CabinetStream = "#" + CabinetName; // Embedded in the package.
        private const string Feature = "Layout";
        private const string LanguageListTool = "LanguageList";
        private const string RegistrationComponent = "LayoutRegistration";

        // Set from the registry rather than from the package or the installer process: an
        // x64 package also installs on Windows on ARM, which needs a native layout.
        private const string Processor = "MACHINEARCHITECTURE";

        private const string LegacyPackage = "LEGACYPACKAGE";

        private static readonly MsiTable Property = new MsiTable("Property", 1, "Property:s72", "Value:l0");
        private static readonly MsiTable Directory = new MsiTable(
            "Directory", 1, "Directory:s72", "Directory_Parent:S72", "DefaultDir:l255");
        private static readonly MsiTable Component = new MsiTable(
            "Component", 1, "Component:s72", "ComponentId:S38", "Directory_:s72", "Attributes:i2", "Condition:S255", "KeyPath:S72");
        private static readonly MsiTable Features = new MsiTable(
            "Feature", 1, "Feature:s38", "Feature_Parent:S38", "Title:L64", "Description:L255", "Display:I2", "Level:i2",
            "Directory_:S72", "Attributes:i2");
        private static readonly MsiTable FeatureComponents = new MsiTable("FeatureComponents", 2, "Feature_:s38", "Component_:s72");
        private static readonly MsiTable Files = new MsiTable(
            "File", 1, "File:s72", "Component_:s72", "FileName:l255", "FileSize:i4", "Version:S72", "Language:S20",
            "Attributes:I2", "Sequence:i2");
        private static readonly MsiTable Media = new MsiTable(
            "Media", 1, "DiskId:i2", "LastSequence:i2", "DiskPrompt:L64", "Cabinet:S255", "VolumeLabel:S32", "Source:S72");
        private static readonly MsiTable Registry = new MsiTable(
            "Registry", 1, "Registry:s72", "Root:i2", "Key:l255", "Name:L255", "Value:L0", "Component_:s72");
        private static readonly MsiTable CustomAction = new MsiTable(
            "CustomAction", 1, "Action:s72", "Type:i2", "Source:S72", "Target:S255");
        private static readonly MsiTable Binary = new MsiTable("Binary", 1, "Name:s72", "Data:v0");
        private static readonly MsiTable Upgrade = new MsiTable(
            "Upgrade", 5, "UpgradeCode:s38", "VersionMin:S20", "VersionMax:S20", "Language:S255", "Attributes:i4", "Remove:S255",
            "ActionProperty:s72");
        private static readonly MsiTable LaunchCondition = new MsiTable(
            "LaunchCondition", 1, "Condition:s255", "Description:l255");
        private static readonly MsiTable AppSearch = new MsiTable("AppSearch", 2, "Property:s72", "Signature_:s72");
        private static readonly MsiTable RegLocator = new MsiTable(
            "RegLocator", 1, "Signature_:s72", "Root:i2", "Key:s255", "Name:S255", "Type:I2");
        private static readonly MsiTable Signature = new MsiTable(
            "Signature", 1, "Signature:s72", "FileName:s255", "MinVersion:S20", "MaxVersion:S20", "MinSize:I4", "MaxSize:I4",
            "MinDate:I4", "MaxDate:I4", "Languages:S255");

        private static readonly MsiTable InstallExecuteSequence = CreateSequenceTable("InstallExecuteSequence");
        private static readonly MsiTable InstallUISequence = CreateSequenceTable("InstallUISequence");
        private static readonly MsiTable AdminExecuteSequence = CreateSequenceTable("AdminExecuteSequence");
        private static readonly MsiTable AdminUISequence = CreateSequenceTable("AdminUISequence");

        private static readonly MsiTable[] Tables =
        {
            Property, Directory, Component, Features, FeatureComponents, Files, Media, Registry, CustomAction, Binary, Upgrade,
            LaunchCondition, AppSearch, RegLocator, Signature, InstallExecuteSequence, InstallUISequence, AdminExecuteSequence,
            AdminUISequence,
        };

        private sealed class LayoutFile
        {
            public readonly string Component;
            public readonly string ComponentId;
            public readonly string Directory;
            public readonly int Attributes;
            public readonly string Condition;
            public readonly Architecture Architecture;

            public LayoutFile(Architecture architecture, string component, string componentId, string directory, string condition)
            {
                const int Component64Bit = 256;
                Architecture = architecture;
                Component = component;
                ComponentId = componentId;
                Directory = directory;
                Attributes = architecture.Is64Bit ? Component64Bit : 0;
                Condition = condition;
            }

            public string Id
            {
                get { return Component + "Dll"; }
            }
        }

        private static readonly LayoutFile[] LayoutFiles =
        {
            new LayoutFile(Architecture.X64, "LayoutX64", Product.X64ComponentId, "System64Folder", Processor + " = \"AMD64\""),
            new LayoutFile(Architecture.Arm64, "LayoutArm64", Product.Arm64ComponentId, "System64Folder", Processor + " = \"ARM64\""),
            new LayoutFile(Architecture.Wow64, "LayoutWow64", Product.Wow64ComponentId, "SystemFolder", null),
        };

        private readonly KeyboardLayout layout;
        private readonly string version;
        private readonly Func<Architecture, string> dllPath;
        private readonly string languageListPath;
        private MsiDatabase database;

        public PackageBuilder(
            KeyboardLayout layout, Version version, Func<Architecture, string> dllPath, string languageListPath)
        {
            this.layout = layout;
            this.version = version.ToString();
            this.dllPath = dllPath;
            this.languageListPath = languageListPath;
        }

        public void Build(string path)
        {
            string cabinet = Path.ChangeExtension(path, ".cab");
            Cabinet.Create(cabinet, LayoutFiles.Select(
                file => new KeyValuePair<string, string>(file.Id, dllPath(file.Architecture))));
            using (database = MsiDatabase.Create(path))
            {
                foreach (MsiTable table in Tables)
                {
                    database.Execute(table.CreateStatement);
                }
                AddSummary();
                AddProperties();
                AddFiles(cabinet);
                AddRegistration();
                AddUpgrades();
                AddRequirements();
                AddLanguageListActions();
                AddSequences();
                database.Commit();
            }
            File.Delete(cabinet);
        }

        private void AddSummary()
        {
            const int CompressedFiles = 2, ReadOnlyRecommended = 2;
            database.SetSummary(new Dictionary<int, object>
            {
                { 1, 1252 },
                { 2, "Installation Database" },
                { 3, layout.Description },
                { 4, Product.Manufacturer },
                { 7, "x64;1033" },
                { 9, NewGuid() },
                { 14, 500 }, // Windows Installer 5
                { 15, CompressedFiles },
                { 19, ReadOnlyRecommended },
            });
        }

        private void AddProperties()
        {
            AddProperty("ProductCode", NewGuid());
            AddProperty("ProductName", layout.Description);
            AddProperty("ProductVersion", version);
            AddProperty("ProductLanguage", "1033");
            AddProperty("Manufacturer", Product.Manufacturer);
            AddProperty("UpgradeCode", Product.UpgradeCode);
            AddProperty("ALLUSERS", "1");
            AddProperty("ARPNOMODIFY", "1");
            AddProperty("ARPURLINFOABOUT", Product.ProjectUrl);
            AddProperty("ARPHELPLINK", Product.ProjectUrl + "/issues");
        }

        private void AddFiles(string cabinet)
        {
            database.Insert(Directory, "TARGETDIR", null, "SourceDir");
            database.Insert(Directory, "System64Folder", "TARGETDIR", "System64");
            database.Insert(Directory, "SystemFolder", "TARGETDIR", "System");
            database.Insert(Features, Feature, null, Product.ProductTitle, null, null, 1, null, 0);

            int sequence = 0;
            foreach (LayoutFile file in LayoutFiles)
            {
                int size = (int)new FileInfo(dllPath(file.Architecture)).Length;
                AddComponent(file.Component, file.ComponentId, file.Directory, file.Attributes, file.Condition, file.Id);
                database.Insert(
                    Files, file.Id, file.Component, Product.DllName, size, version + ".0", "1033", null, ++sequence);
            }
            database.Insert(Media, 1, sequence, null, CabinetStream, null, null);
            database.Execute("INSERT INTO `_Streams` (`Name`, `Data`) VALUES (?, ?)", CabinetName, new MsiStream(cabinet));
        }

        private void AddRegistration()
        {
            const int RegistryKeyPath = 4, Component64Bit = 256;
            const string KeyPath = "LayoutFileValue";
            AddComponent(
                RegistrationComponent, Product.RegistrationComponentId, "System64Folder", RegistryKeyPath | Component64Bit, null, KeyPath);
            AddLayoutValue(KeyPath, "Layout File", Product.DllName);
            AddLayoutValue("LayoutIdValue", "Layout Id", Product.LayoutNumber);
            AddLayoutValue("LayoutTextValue", "Layout Text", layout.Description);
            AddLayoutValue("LayoutDisplayNameValue", "Layout Display Name", ResourceReference(LayoutDllBuilder.DescriptionStringId));
            AddLayoutValue("LanguageNameValue", "Custom Language Name", layout.Language);
            AddLayoutValue("LanguageDisplayNameValue", "Custom Language Display Name", ResourceReference(LayoutDllBuilder.LanguageStringId));
        }

        private static string ResourceReference(int id)
        {
            const string ExpandableString = "#%";
            return ExpandableString + "@%SystemRoot%\\system32\\" + Product.DllName + ",-" + id;
        }

        private void AddLayoutValue(string id, string name, string value)
        {
            const string Key = "SYSTEM\\CurrentControlSet\\Control\\Keyboard Layouts\\" + Product.LayoutId;
            database.Insert(Registry, id, LocalMachine, Key, name, value, RegistrationComponent);
        }

        private void AddUpgrades()
        {
            const int MigrateFeatures = 1, OnlyDetect = 2, MinimumInclusive = 256, MaximumInclusive = 512;
            // Two builds of the same version are different products, which must replace each other too.
            database.Insert(Upgrade, Product.UpgradeCode, "0.0.0", version, null,
                MinimumInclusive | MaximumInclusive | MigrateFeatures, null, "OLDERVERSIONFOUND");
            database.Insert(Upgrade, Product.UpgradeCode, version, null, null, OnlyDetect, null, "NEWERVERSIONFOUND");
            // Other properties are lost when the installation gets elevated.
            AddProperty("SecureCustomProperties", string.Join(";", "OLDERVERSIONFOUND", "NEWERVERSIONFOUND", Processor, LegacyPackage));
        }

        private void AddRequirements()
        {
            AddRegistrySearch(Processor, "Processor",
                "SYSTEM\\CurrentControlSet\\Control\\Session Manager\\Environment", "PROCESSOR_ARCHITECTURE");
            database.Insert(LaunchCondition, "Installed OR " + Processor + " = \"AMD64\" OR " + Processor + " = \"ARM64\"",
                "This keyboard layout requires a 64-bit version of Windows on an x64 or ARM64 processor.");
            database.Insert(LaunchCondition, "NOT NEWERVERSIONFOUND",
                "A newer version of this keyboard layout is already installed.");

            // The legacy packages are installed per user, although with administrator rights, and
            // Windows Installer does not let a package for all users replace those.
            for (int index = 0; index < Product.LegacyProductCodes.Count; index++)
            {
                AddRegistrySearch(LegacyPackage, "LegacyPackage" + index,
                    "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\" + Product.LegacyProductCodes[index], "DisplayName");
            }
            database.Insert(LaunchCondition, "Installed OR NOT " + LegacyPackage,
                "An older version of this keyboard layout is installed. Uninstall \"[" + LegacyPackage +
                "]\" from the installed apps of Windows, then run this installer again.");
        }

        private void AddRegistrySearch(string property, string id, string key, string value)
        {
            const int RawRegistryValue = 2, Registry64Bit = 16;
            database.Insert(AppSearch, property, id);
            database.Insert(RegLocator, id, LocalMachine, key, value, RawRegistryValue | Registry64Bit);
        }

        private void AddLanguageListActions()
        {
            // The language list belongs to the user, hence the impersonation (the default), and
            // failing to update it must not fail the installation.
            const int EmbeddedProgram = 2, IgnoreFailure = 64, Deferred = 1024;
            const int Type = EmbeddedProgram | IgnoreFailure | Deferred;
            database.Insert(Binary, LanguageListTool, new MsiStream(languageListPath));
            database.Insert(CustomAction, "AddLayout", Type, LanguageListTool, "add " + Product.LanguageProfile);
            database.Insert(CustomAction, "RemoveLayout", Type, LanguageListTool, "remove " + Product.LanguageProfile);
        }

        private void AddSequences()
        {
            foreach (MsiTable table in new MsiTable[] { InstallExecuteSequence, InstallUISequence })
            {
                AddAction(table, "FindRelatedProducts", 25);
                AddAction(table, "AppSearch", 50);
                AddAction(table, "LaunchConditions", 100);
                AddAction(table, "ValidateProductID", 700);
            }
            foreach (MsiTable table in new MsiTable[] { InstallExecuteSequence, InstallUISequence, AdminExecuteSequence, AdminUISequence })
            {
                AddAction(table, "CostInitialize", 800);
                AddAction(table, "FileCost", 900);
                AddAction(table, "CostFinalize", 1000);
            }
            AddAction(InstallUISequence, "ExecuteAction", 1300);
            AddAction(AdminUISequence, "ExecuteAction", 1300);

            AddAction(InstallExecuteSequence, "MigrateFeatureStates", 1200);
            AddAction(InstallExecuteSequence, "InstallValidate", 1400);
            AddAction(InstallExecuteSequence, "InstallInitialize", 1500);
            // Inside the transaction, so that a failed upgrade restores the previous version.
            AddAction(InstallExecuteSequence, "RemoveExistingProducts", 1501);
            AddAction(InstallExecuteSequence, "ProcessComponents", 1600);
            AddAction(InstallExecuteSequence, "UnpublishFeatures", 1800);
            // Upgrades and repairs leave the user's choice of keyboards alone.
            AddAction(InstallExecuteSequence, "RemoveLayout", 2550, "REMOVE = \"ALL\" AND NOT UPGRADINGPRODUCTCODE");
            AddAction(InstallExecuteSequence, "RemoveRegistryValues", 2600);
            AddAction(InstallExecuteSequence, "RemoveFiles", 3500);
            AddAction(InstallExecuteSequence, "InstallFiles", 4000);
            AddAction(InstallExecuteSequence, "WriteRegistryValues", 5000);
            AddAction(InstallExecuteSequence, "AddLayout", 5001, "NOT Installed AND NOT OLDERVERSIONFOUND");
            AddAction(InstallExecuteSequence, "RegisterUser", 6000);
            AddAction(InstallExecuteSequence, "RegisterProduct", 6100);
            AddAction(InstallExecuteSequence, "PublishFeatures", 6300);
            AddAction(InstallExecuteSequence, "PublishProduct", 6400);
            AddAction(InstallExecuteSequence, "InstallFinalize", 6600);

            AddAction(AdminExecuteSequence, "InstallValidate", 1400);
            AddAction(AdminExecuteSequence, "InstallInitialize", 1500);
            AddAction(AdminExecuteSequence, "InstallAdminPackage", 3900);
            AddAction(AdminExecuteSequence, "InstallFiles", 4000);
            AddAction(AdminExecuteSequence, "InstallFinalize", 6600);
        }

        private void AddProperty(string name, string value)
        {
            database.Insert(Property, name, value);
        }

        private void AddComponent(string name, string id, string directory, int attributes, string condition, string keyPath)
        {
            database.Insert(Component, name, id, directory, attributes, condition, keyPath);
            database.Insert(FeatureComponents, Feature, name);
        }

        private void AddAction(MsiTable table, string action, int sequence, string condition = null)
        {
            database.Insert(table, action, condition, sequence);
        }

        private static MsiTable CreateSequenceTable(string name)
        {
            return new MsiTable(name, 1, "Action:s72", "Condition:S255", "Sequence:I2");
        }

        private static string NewGuid()
        {
            return Guid.NewGuid().ToString("B").ToUpperInvariant();
        }
    }
}
