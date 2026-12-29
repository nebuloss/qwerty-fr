using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace QwertyFr.Installer
{
    /// <summary>Creates cabinet archives with the makecab tool of Windows.</summary>
    public static class Cabinet
    {
        /// <param name="files">Pairs of a name in the cabinet and the path of a file.</param>
        public static void Create(string path, IEnumerable<KeyValuePair<string, string>> files)
        {
            StringBuilder directives = new StringBuilder();
            directives.AppendLine(".Set CabinetNameTemplate=\"" + Path.GetFileName(path) + "\"");
            directives.AppendLine(".Set DiskDirectoryTemplate=\"" + Path.GetDirectoryName(Path.GetFullPath(path)) + "\"");
            directives.AppendLine(".Set MaxDiskSize=0");
            directives.AppendLine(".Set InfFileName=nul");
            directives.AppendLine(".Set RptFileName=nul");
            foreach (KeyValuePair<string, string> file in files)
            {
                directives.AppendLine("\"" + Path.GetFullPath(file.Value) + "\" \"" + file.Key + "\"");
            }

            string directivesPath = Path.ChangeExtension(path, ".ddf");
            File.WriteAllText(directivesPath, directives.ToString(), Encoding.Default);
            ProcessStartInfo start = new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "makecab.exe"), "/F \"" + directivesPath + "\"");
            start.UseShellExecute = false;
            start.RedirectStandardOutput = true;
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException("makecab failed: " + output);
                }
            }
            File.Delete(directivesPath);
        }
    }
}
