using System;
using System.IO;

namespace QwertyFr.Installer
{
    public static class Program
    {
        public static int Main(string[] arguments)
        {
            if (arguments.Length != 4)
            {
                Console.Error.WriteLine("Usage: builder <layout.klc> <version> <LanguageList.exe> <output directory>");
                return 2;
            }
            try
            {
                Build(arguments[0], Product.ParseVersion(arguments[1]), arguments[2], arguments[3]);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("error: " + error.Message);
                return 1;
            }
        }

        private static void Build(string klcPath, Version version, string languageListPath, string output)
        {
            KeyboardLayout layout = KlcParser.ParseFile(klcPath);
            LayoutDllBuilder dllBuilder = new LayoutDllBuilder(layout, version);
            Func<Architecture, string> dllPath =
                architecture => Path.Combine(output, architecture.Name, Product.DllName);
            foreach (Architecture architecture in Architecture.All)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(dllPath(architecture)));
                File.WriteAllBytes(dllPath(architecture), dllBuilder.Build(architecture));
            }

            string package = Path.Combine(output, Product.PackageName);
            new PackageBuilder(layout, version, dllPath, languageListPath).Build(package);
            Console.WriteLine("Built " + package + " " + version);
        }
    }
}
