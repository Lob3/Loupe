param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $fw = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $fw 'csc.exe'
    $references = @(
        "/r:$fw\WPF\WindowsBase.dll", "/r:$fw\WPF\PresentationCore.dll",
        "/r:$fw\WPF\PresentationFramework.dll", "/r:$fw\System.Xaml.dll",
        '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
        '/nologo', '/codepage:65001', '/platform:x64', '/optimize+',
        '/resource:src\Main.xaml,Main.xaml', '/win32manifest:src\Loupe.manifest'
    )
    & $compiler @references /target:winexe /win32icon:src\Loupe.ico /out:Loupe.exe src\*.cs
    if ($LASTEXITCODE -ne 0) { throw 'Loupe compilation failed' }
    Write-Host 'Built Loupe.exe for Windows x64'
    if ($Test) {
        New-Item -ItemType Directory -Path build -Force | Out-Null
        & $compiler @references /target:exe /main:OverlayCheck /out:build\OverlayCheck.exe src\*.cs tests\OverlayCheck.cs
        if ($LASTEXITCODE -ne 0) { throw 'Could not build the overlay tests' }
        & .\build\OverlayCheck.exe
        if ($LASTEXITCODE -ne 0) { throw 'Overlay checks failed' }
        & $compiler @references /target:exe /main:AppCheck /out:build\AppCheck.exe src\*.cs tests\*.cs
        if ($LASTEXITCODE -ne 0) { throw 'Could not build the app tests' }
        if (Get-Command ffmpeg.exe -ErrorAction SilentlyContinue) {
            $graph = 'drawbox=x=950:y=530:w=20:h=20:color=0xb5ec70:t=fill,drawbox=x=930:y=513:w=60:h=50:color=0xb5ec70:t=4'
            $graph += ',drawbox=x=0:y=0:w=1920:h=1080:color=white:t=32,drawbox=x=576:y=324:w=768:h=432:color=cyan:t=12'
            & ffmpeg.exe -hide_banner -loglevel error -y -f lavfi -i 'color=c=0x191f2c:size=1920x1080:rate=30:duration=5' -vf $graph -vcodec libx264 -preset ultrafast -pix_fmt yuv420p -movflags +faststart -an build\chart-test.mp4
            if ($LASTEXITCODE -ne 0) { throw 'Could not create the playback fixture' }
            & .\build\AppCheck.exe build\chart-test.mp4
        } else {
            Write-Host 'Skipping the optional MP4 check because ffmpeg is unavailable.'
            & .\build\AppCheck.exe
        }
        if ($LASTEXITCODE -ne 0) { throw 'App checks failed' }
    }
} finally {
    Pop-Location
}
