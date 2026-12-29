param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("System", "System.Core", "System.Drawing", "System.Windows.Forms", "System.Management", "System.Web.Extensions", "System.Xaml", "WPF\WindowsBase", "WPF\PresentationCore", "WPF\PresentationFramework") | ForEach-Object { "/reference:$fx\$_.dll" }
    $refs += @("/reference:$fx\System.Runtime.dll", "/reference:$env:WINDIR\System32\WinMetadata\Windows.Media.winmd", "/reference:$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd")
    New-Item -ItemType Directory -Force -Path bin | Out-Null
    $src = @((Get-ChildItem src -Filter *.cs).FullName)
    $flags = @('/nologo','/win32icon:src\Trackpad.ico','/resource:src\Trackpad.ico,Trackpad.ico','/platform:x64','/optimize+','/codepage:65001','/warnaserror+')
    if ($Test) {
        & "$fx\csc.exe" @flags @refs /target:exe /main:Tests /resource:src\Settings.xaml,Settings.xaml /out:bin\Tests.exe @src tests\Tests.cs
        if ($LASTEXITCODE) {throw "Test build failed"}
        & .\bin\Tests.exe
        if ($LASTEXITCODE) {throw "Tests failed"}
    } else {
        & "$fx\csc.exe" @flags @refs /target:winexe /out:bin\Trackpad.exe @src /resource:src\Settings.xaml,Settings.xaml
        if ($LASTEXITCODE) {throw "Build failed"}
        # Ask Explorer to refresh this executable without clearing the system icon cache.
        if (-not ('TrackpadBuild.Shell' -as [type])) {
            Add-Type -Namespace TrackpadBuild -Name Shell -MemberDefinition @'
                [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling=true)]
                public static extern void SHChangeNotify(int change, uint flags, string path, System.IntPtr unused);
'@
        }
        [TrackpadBuild.Shell]::SHChangeNotify(0x2000, 0x0005, "$PSScriptRoot\bin\Trackpad.exe", [IntPtr]::Zero)
    }
} finally { Pop-Location }




