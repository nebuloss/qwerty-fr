# QWERTY-fr for Windows

[![build](https://github.com/nebuloss/qwerty-fr/actions/workflows/build.yml/badge.svg)](https://github.com/nebuloss/qwerty-fr/actions/workflows/build.yml)

A modern Windows installer for [QWERTY-fr](https://github.com/qwerty-fr/qwerty-fr), the US QWERTY keyboard layout with French accents and many other symbols on <kbd>AltGr</kbd>.

![Keyboard layout](docs/keymap.png)

The layout is the work of the QWERTY-fr project. This separate project packages it for current versions of Windows:

- One installer for x64 PCs and Windows 11 on ARM.
- Repairing it from Windows settings restores missing files and registry entries.
- New versions replace the previous one.

## Install

Download `qwerty-fr.msi` from the [latest release](https://github.com/nebuloss/qwerty-fr/releases/latest) and run it. It needs administrator rights and 64-bit Windows 10 or 11.

If a version from the original project is installed, the installer asks you to uninstall it first.

The keyboard is added under French as `French qwerty keyboard`. Press <kbd>Win</kbd> <kbd>Space</kbd> to select it. Other users of the PC can add it from the language settings of Windows.

The installer is not signed, so Windows SmartScreen may warn about an unknown publisher.

To remove it, uninstall `French qwerty keyboard` from Windows' list of installed apps.

## If accents stop working

Press <kbd>Win</kbd> <kbd>Space</kbd> and check which keyboard is selected. On a US keyboard everything but the accents works the same, so an accidental switch is easy to miss. If `French qwerty keyboard` is selected and accents still do not work, please [open an issue](https://github.com/nebuloss/qwerty-fr/issues).

## Build

Everything needed is included in Windows 10 and 11:

```bat
scripts\build.bat 1.2.3
scripts\test.bat
```

The package is `build\qwerty-fr.msi`.

## License

[MIT](LICENSE). The layout and its picture are copyright of the authors of QWERTY-fr.
