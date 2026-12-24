# Windows PowerShell 5.1 can use the built-in WinRT MP4 encoder.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFolder,Windows.Storage,ContentType=WindowsRuntime]
$null = [Windows.Storage.StorageFile,Windows.Storage,ContentType=WindowsRuntime]
$null = [Windows.Media.Editing.MediaComposition,Windows.Media.Editing,ContentType=WindowsRuntime]
$null = [Windows.Media.Editing.MediaClip,Windows.Media.Editing,ContentType=WindowsRuntime]
$null = [Windows.Media.MediaProperties.MediaEncodingProfile,Windows.Media.MediaProperties,ContentType=WindowsRuntime]
$null = [Windows.UI.Colors,Windows.UI,ContentType=WindowsRuntime]
$null = [Windows.Media.Transcoding.TranscodeFailureReason,Windows.Media.Transcoding,ContentType=WindowsRuntime]
function Wait-ClipOperation($operation,[Type]$result,[string]$kind) {
    $method = [System.WindowsRuntimeSystemExtensions].GetMethods() |
        Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and
            $_.GetParameters()[0].ParameterType.Name -eq $kind } | Select-Object -First 1
    if ($kind -eq 'IAsyncOperation' + [char]96 + '1') {
        $method = $method.MakeGenericMethod($result)
    } else {
        $method = $method.MakeGenericMethod($result,[double])
    }
    $job = $method.Invoke($null, @($operation))
    $job.GetAwaiter().GetResult()
}
$simple = 'IAsyncOperation' + [char]96 + '1'
$folder = Wait-ClipOperation ([Windows.Storage.StorageFolder]::GetFolderFromPathAsync($PSScriptRoot)) ([Windows.Storage.StorageFolder]) $simple
$file = Wait-ClipOperation ($folder.CreateFileAsync('sample.mp4',[Windows.Storage.CreationCollisionOption]::ReplaceExisting)) ([Windows.Storage.StorageFile]) $simple
$video = [Windows.Media.Editing.MediaComposition]::new()
$append = [System.Collections.Generic.ICollection[Windows.Media.Editing.MediaClip]].GetMethod('Add')
foreach ($color in @([Windows.UI.Colors]::DarkSlateGray,[Windows.UI.Colors]::Teal)) {
    $clip = [Windows.Media.Editing.MediaClip]::CreateFromColor($color, [TimeSpan]::FromMilliseconds(600))
    $append.Invoke($video.Clips, @($clip))
}
$format = [Windows.Media.MediaProperties.MediaEncodingProfile]::CreateMp4([Windows.Media.MediaProperties.VideoEncodingQuality]::Qvga)
$operation = $video.RenderToFileAsync($file, [Windows.Media.Editing.MediaTrimmingPreference]::Precise, $format)
$status = Wait-ClipOperation $operation ([Windows.Media.Transcoding.TranscodeFailureReason]) ('IAsyncOperationWithProgress' + [char]96 + '2')
if ($status.ToString() -ne 'None') { throw "Video generation failed: $status" }
Get-Item -LiteralPath $file.Path | Select-Object FullName,Length
