Set-Location -LiteralPath "$PSScriptRoot\.."
. .\refs.ps1
$refs += @("/reference:$framework\WPF\WindowsBase.dll","/reference:$framework\WPF\PresentationCore.dll","/reference:$framework\WPF\PresentationFramework.dll",'/reference:System.Xml.Linq.dll')
& $csc @refs /target:library /out:checks\Probe.dll WinTasks.cs Audio.cs Library.cs Art.cs
