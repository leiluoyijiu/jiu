param([switch]$Check)
$ErrorActionPreference="Stop"
Push-Location -LiteralPath $PSScriptRoot
try {
    . .\refs.ps1
    $name=-join ([char[]](0x6A58,0x97F3))
    $opts=$refs+@('/win32manifest:app.manifest','/win32icon:assets\JuYin.ico',
        '/resource:Main.xaml,Main.xaml',
        '/resource:assets\JuYin.ico,JuYin.ico','WinTasks.cs','Audio.cs','Library.cs','Art.cs','Player.cs')
    if($Check) {
        & $csc /target:exe /main:JuYin.Checks /out:checks\Checks.exe @opts checks\Checks.cs
        if($LASTEXITCODE -ne 0){throw "Test build failed"}
        & .\checks\Checks.exe
        if($LASTEXITCODE -ne 0){throw "Tests failed"}
    }
    & $csc /target:winexe "/out:..\$name.exe" @opts
    if($LASTEXITCODE -ne 0){throw "Build failed"}
    Get-Item -LiteralPath "..\$name.exe" | Select-Object FullName,Length
} finally { Pop-Location }

