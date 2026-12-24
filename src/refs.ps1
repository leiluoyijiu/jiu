$framework=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc=Join-Path $framework 'csc.exe'
$refs=@('/nologo','/utf8output','/codepage:65001','/optimize+','/platform:x64')
foreach($lib in 'System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.InteropServices','System.ObjectModel','System.Threading.Tasks','System.Collections','System.IO','System.Threading','System.Numerics.Vectors') {
    if(Test-Path -LiteralPath "$framework\$lib.dll"){ $refs+="/reference:$framework\$lib.dll" }
}
foreach($lib in 'Foundation','Media','Storage','Graphics','System','Devices','UI','ApplicationModel') {
    $refs+="/reference:$env:WINDIR\System32\WinMetadata\Windows.$lib.winmd"
}

$refs += @("/reference:$framework\WPF\WindowsBase.dll","/reference:$framework\WPF\PresentationCore.dll","/reference:$framework\WPF\PresentationFramework.dll","/reference:System.Xml.Linq.dll","/reference:System.Xaml.dll","/reference:System.Windows.Forms.dll")
