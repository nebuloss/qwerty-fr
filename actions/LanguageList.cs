using System;
using System.Runtime.InteropServices;

/// <summary>
/// Run by the installer to add the layout to the keyboards of the user, or remove it:
/// LanguageList.exe add|remove language:layout
/// </summary>
public static class LanguageList
{
    private const uint Uninstall = 1;

    [DllImport("input.dll", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool InstallLayoutOrTip(string profile, uint flags);

    public static int Main(string[] arguments)
    {
        if (arguments.Length != 2 || (arguments[0] != "add" && arguments[0] != "remove"))
        {
            return 2;
        }
        return InstallLayoutOrTip(arguments[1], arguments[0] == "add" ? 0 : Uninstall) ? 0 : 1;
    }
}
