# QWERTY-fr for Windows

A C# program that turns `layout/qwerty-fr.klc` into keyboard layout DLLs and an MSI, without Microsoft Keyboard Layout Creator (MSKLC). The layout comes from <https://github.com/qwerty-fr/qwerty-fr>, which also supports Linux and macOS; propose changes to the layout itself there.

## Layout

| Path | Role |
|---|---|
| `src/Program.cs` | Command line; connects the parts. |
| `src/Product.cs` | Identifiers. Everything in it is permanent, or upgrades would leave the old version behind. |
| `src/KlcParser.cs` | `.klc` text to `KeyboardLayout`, an immutable model. |
| `src/LayoutTableWriter.cs` | `KeyboardLayout` to the tables Windows reads (`kbd.h` in the Windows SDK). |
| `src/Architecture.cs` | What differs between x64, ARM64 and WOW64. |
| `src/LayoutDllBuilder.cs`, `src/ResourceSet.cs`, `src/SectionWriter.cs` | The DLL file format, written without a compiler. |
| `src/PackageBuilder.cs` | Content of the MSI. |
| `src/MsiDatabase.cs`, `src/Cabinet.cs` | Access to `msi.dll` and `makecab`. |
| `actions/LanguageList.cs` | Separate program run by the MSI to update the user's keyboards. |
| `tests/` | Console test runner with no framework. Add a method and a `Run` line in `Main`. |

## Commands

```bat
scripts\build.bat [version] [layout.klc]
scripts\test.bat [layout.klc] [reference.dll]
```

- From a Bash-like shell, use `cmd /c 'scripts\build.bat'`, and look for `Built ...` or `all tests passed` in the output.
- `test.bat` tests what `build.bat` made, so build first.
- Output goes to `build\`, which each build empties. The version must be `N.N.N` and defaults to `0.0.0`.
- Warnings are errors.
- `scripts/test-setup.ps1` installs, repairs and uninstalls for real, so it refuses to run unless `CI` is set. Do not bypass that: it changes the machine's keyboards.

## The `.klc` file

- UTF-16LE with BOM and CRLF, stored as binary in Git, so diffs and grep show nothing. Do not edit it with tools that assume UTF-8. To read it: `Get-Content -Encoding Unicode layout/qwerty-fr.klc`.
- A trailing `@` on a code point marks a dead key, which needs a `DEADKEY` section. The math dead key is `006d`, the letter `m`.
- `KlcParser` only supports what the layout uses (no ligatures, these five shift states) and fails on anything else.

## Layout DLL

- Plain and Shift keys must stay those of US QWERTY; a test checks it.
- Table pointers are 64-bit even in the 32-bit DLL, because 64-bit Windows reads them.
- `LayoutDllReader` (tests) must not share code with the builder.
- After changing how DLLs are built, compare with an official one: build the `.klc` of tag `v0.7.3` of the original project, and pass `amd64\qwertyfr.dll` of its Windows release as the reference.

## Installer

- `MACHINEARCHITECTURE`, read from the registry, selects the x64 or ARM64 DLL. The package itself is marked x64, which Windows on ARM accepts.
- Only the first installation adds the layout to the user's language list; repairs and upgrades leave the list alone.
- The packages of the original project are installed per user, so Windows Installer cannot replace them with this per-machine one. They are found by product code, and the installer refuses to run beside them.
- A repair must include the registry (`msiexec /fomus`, as Windows settings do). `/fa` only restores files.

## CI and releases

`.github/workflows/build.yml` builds, tests, then installs the package on x64 and ARM64. Failures of `test-setup.ps1` appear as annotations on the page of the run. A tag of the form `v1.2.3` also publishes a release with that version; any other `v*` tag fails.

Start at `v1.1.0` or later: the original packages report version `1.0.3.40`, which WinGet would consider newer than anything lower.

## Style

- **C# 5 only**: the compiler is the `csc.exe` of .NET Framework 4. No `$""`, `?.`, `nameof`, `out var` or expression-bodied members.
- Allman braces, 4 spaces, explicit types rather than `var`, ASCII only.
- Comments explain why, not what.
