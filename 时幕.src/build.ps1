param([switch]$Check, [switch]$WindowCheck)
$ErrorActionPreference = "Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath $framework)) {
        $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
    }
    $compiler = Join-Path $framework 'csc.exe'
    $name = -join ([char[]](0x65f6,0x5e55))
    $argsCommon = @('/nologo', '/platform:anycpu', '/optimize+', '/codepage:65001',
        '/reference:System.Xaml.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll',
        '/reference:System.Xml.Linq.dll',
        "/reference:$framework\WPF\WindowsBase.dll", "/reference:$framework\WPF\PresentationCore.dll",
        "/reference:$framework\WPF\PresentationFramework.dll",
        '/win32manifest:app.manifest', '/win32icon:timer.ico',
        '/resource:Setup.xaml,Setup.xaml', '/resource:Focus.xaml,Focus.xaml', '/resource:timer.ico,timer.ico',
        '/resource:LongGoals.xaml,LongGoals.xaml',
        'App.cs', 'Countdown.cs', 'FocusWindow.cs', 'Preferences.cs', 'LongGoals.cs', 'LongGoalsWindow.cs')
    if ($Check -or $WindowCheck) {
        & $compiler /target:exe /main:Liubai.Checks /out:checks\Check.exe @argsCommon 'checks\Checks.cs'
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
        if ($WindowCheck) { & '.\checks\Check.exe' '--windows' }
        else { & '.\checks\Check.exe' }
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    }
    & $compiler /target:winexe "/out:..\$name.exe" @argsCommon
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    Get-Item -LiteralPath "..\$name.exe" | Select-Object FullName, Length
}
finally { Pop-Location }
