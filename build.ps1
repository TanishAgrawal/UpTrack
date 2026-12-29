param([switch]$Test, [ValidateSet('Full map','Compact','Off')][string]$Measure)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("System", "System.Core", "System.Drawing", "System.Windows.Forms", "System.Management", "System.Web.Extensions", "System.Xaml", "WPF\WindowsBase", "WPF\PresentationCore", "WPF\PresentationFramework") | ForEach-Object { "/reference:$fx\$_.dll" }
    $refs += @("/reference:$fx\System.Runtime.dll", "/reference:$env:WINDIR\System32\WinMetadata\Windows.Media.winmd", "/reference:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd")
    New-Item -ItemType Directory -Force -Path bin | Out-Null
    $src = @((Get-ChildItem src -Filter *.cs).FullName)
    $flags = @('/nologo','/win32icon:src\UpTrack.ico','/resource:src\UpTrack.ico,UpTrack.ico','/platform:x64','/optimize+','/codepage:65001','/warnaserror+')
    if ($Measure) {
        & "$fx\csc.exe" @flags @refs /define:MEMORY /target:exe /main:Memory /resource:src\Settings.xaml,Settings.xaml /out:bin\Memory.exe @src tests\Memory.cs
        if ($LASTEXITCODE) {throw "Memory build failed"}
        & .\bin\Memory.exe $Measure
        if ($LASTEXITCODE) {throw "Memory check failed"}
    } elseif ($Test) {
        & "$fx\csc.exe" @flags @refs /target:exe /main:Tests /resource:src\Settings.xaml,Settings.xaml /out:bin\Tests.exe @src tests\Tests.cs
        if ($LASTEXITCODE) {throw "Test build failed"}
        & .\bin\Tests.exe
        if ($LASTEXITCODE) {throw "Tests failed"}
    } else {
        & "$fx\csc.exe" @flags @refs /target:winexe /out:bin\UpTrack.exe @src /resource:src\Settings.xaml,Settings.xaml
        if ($LASTEXITCODE) {throw "Build failed"}
        # Ask Explorer to refresh this executable without clearing the system icon cache.
        if (-not ('UpTrackBuild.Shell' -as [type])) {
            Add-Type -Namespace UpTrackBuild -Name Shell -MemberDefinition @'
                [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
                public static extern void SHChangeNotify(int change, uint flags, string path, System.IntPtr unused);
'@
        }
        [UpTrackBuild.Shell]::SHChangeNotify(0x2000, 0x0005, "$PSScriptRoot\bin\UpTrack.exe", [IntPtr]::Zero)
    }
} finally { Pop-Location }
