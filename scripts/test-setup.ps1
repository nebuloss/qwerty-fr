<#
.SYNOPSIS
Install, repair and uninstall the MSI, checking what the layout types each time.

.DESCRIPTION
This changes the keyboard layouts of the machine, so it only runs in CI. With
-LegacyMsi, it first checks that this package must be uninstalled beforehand.
#>
param(
  [Parameter(Mandatory)] [string] $Msi,
  [string] $LegacyMsi
)

$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This replaces keyboard layouts of the machine. It only runs in CI.' }

$layoutId = 'a371040c'
$dllName = 'kbdqwfr.dll'
$registryKey = "HKLM:\SYSTEM\CurrentControlSet\Control\Keyboard Layouts\$layoutId"
$legacyRegistryKey = 'HKLM:\SYSTEM\CurrentControlSet\Control\Keyboard Layouts\a000040c'
$dlls = "$env:windir\System32\$dllName", "$env:windir\SysWOW64\$dllName"

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Keyboard {
  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  public static extern IntPtr LoadKeyboardLayout(string id, uint flags);
  [DllImport("user32.dll")]
  public static extern bool UnloadKeyboardLayout(IntPtr layout);
  [DllImport("user32.dll")]
  public static extern uint MapVirtualKeyEx(uint code, uint type, IntPtr layout);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  public static extern int ToUnicodeEx(uint key, uint scanCode, byte[] state, StringBuilder text, int size, uint flags, IntPtr layout);
}
'@

$script:failures = 0

# Annotations are readable on the page of the run, without opening the log.
function Write-Failure([string] $message) {
  $script:failures++
  Write-Host ('::error::' + $message.Replace('%', '%25').Replace("`r", '').Replace("`n", '%0A'))
}

trap {
  Write-Failure "$_ $($_.ScriptStackTrace)"
  exit 1
}

function Invoke-Msi([string[]] $arguments, [int[]] $expected = @(0, 3010)) {
  $log = [IO.Path]::GetTempFileName()
  $process = Start-Process msiexec -ArgumentList ($arguments + '/qn', '/norestart', '/l*v', "`"$log`"") -Wait -PassThru
  if ($process.ExitCode -notin $expected) {
    $lines = Get-Content $log
    $lines | Write-Host
    $causes = $lines | Select-String 'return value 3', 'Error \d+', 'Note: 1:', 'CustomAction' | Select-Object -Last 15
    throw "$($causes -join "`n")`nmsiexec $arguments ended with exit code $($process.ExitCode), expected $expected"
  }
  if ($process.ExitCode -eq 3010) { Write-Host 'note: Windows asks for a restart' }
}

function Assert-Equal($actual, $expected, $message) {
  if ($actual -cne $expected) {
    Write-Failure "${message}: expected '$expected', got '$actual'"
  } else {
    Write-Host "ok: $message"
  }
}

function Get-TypedText([IntPtr] $layout, [uint32[]] $scanCodes, [switch] $AltGr, [switch] $Shift) {
  $state = New-Object byte[] 256
  if ($AltGr) { $state[0x11] = 0x80; $state[0x12] = 0x80 }
  if ($Shift) { $state[0x10] = 0x80 }
  $result = ''
  foreach ($scanCode in $scanCodes) {
    $text = New-Object Text.StringBuilder 8
    $key = [Keyboard]::MapVirtualKeyEx($scanCode, 3, $layout)
    # Flag 4 leaves the keyboard state of the system alone.
    $length = [Keyboard]::ToUnicodeEx($key, $scanCode, $state, $text, 8, 4, $layout)
    if ($length -gt 0) { $result += $text.ToString(0, $length) }
  }
  $result
}

function Assert-LayoutWorks {
  foreach ($dll in $dlls) { Assert-Equal (Test-Path $dll) $true "$dll is installed" }
  Assert-Equal (Get-ItemProperty $registryKey).'Layout File' $dllName 'the layout is registered'
  $layout = [Keyboard]::LoadKeyboardLayout($layoutId, 0x80)
  Assert-Equal ('{0:x4}' -f (($layout.ToInt64() -shr 16) -band 0xffff)) 'f371' 'Windows loads this very layout'
  $scanCodes = 0x11, 0x12, 0x1e, 0x2e, 0x18
  Assert-Equal (Get-TypedText $layout $scanCodes) 'weaco' 'plain keys'
  Assert-Equal (Get-TypedText $layout $scanCodes -AltGr) "$([char]0xe9)$([char]0xe8)$([char]0xe0)$([char]0xe7)$([char]0xf2)" 'AltGr keys'
  Assert-Equal (Get-TypedText $layout $scanCodes -AltGr -Shift) "$([char]0xc9)$([char]0xc8)$([char]0xc0)$([char]0xc7)$([char]0xd2)" 'AltGr+Shift keys'
  [void] [Keyboard]::UnloadKeyboardLayout($layout)
}

function Assert-InLanguageList([bool] $expected) {
  $tips = (Get-WinUserLanguageList).InputMethodTips
  Assert-Equal ([bool] ($tips -match $layoutId)) $expected "presence in the language list ($tips)"
}

$Msi = (Resolve-Path $Msi).Path
if ($LegacyMsi) {
  $LegacyMsi = (Resolve-Path $LegacyMsi).Path
  Write-Host '=== install the legacy package'
  Invoke-Msi '/i', "`"$LegacyMsi`""
  Assert-Equal (Test-Path $legacyRegistryKey) $true 'the legacy layout is registered'

  Write-Host '=== refuse to install beside it'
  Invoke-Msi '/i', "`"$Msi`"" -expected 1603
  Assert-Equal (Test-Path $registryKey) $false 'presence in the registry'

  Write-Host '=== uninstall the legacy package'
  Invoke-Msi '/x', "`"$LegacyMsi`""
  Assert-Equal (Test-Path $legacyRegistryKey) $false 'presence of the legacy layout in the registry'
}

Write-Host '=== install'
Invoke-Msi '/i', "`"$Msi`""
Assert-LayoutWorks
Assert-InLanguageList $true

Write-Host '=== repair'
Remove-Item $registryKey -Recurse
# What the repair of Windows settings does. /fa would only restore files.
Invoke-Msi '/fomus', "`"$Msi`""
Assert-LayoutWorks

Write-Host '=== uninstall'
Invoke-Msi '/x', "`"$Msi`""
Assert-Equal (Test-Path $registryKey) $false 'presence in the registry'
Assert-InLanguageList $false

if ($script:failures) { exit 1 }
