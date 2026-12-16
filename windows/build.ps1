$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& "$PSScriptRoot\icon.ps1"
$framework = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$metadata = "$env:windir\System32\WinMetadata"
$refs = foreach ($name in 'Foundation','Devices','Storage','System','Media') {
    "/r:$metadata\Windows.$name.winmd"
}
foreach ($name in 'System.Runtime','System.Threading.Tasks','System.Runtime.InteropServices','System.Collections','System.Threading') {
    $lib = Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\$name\*\$name.dll" | Select-Object -First 1
    $refs += "/r:$($lib.FullName)"
}
foreach ($name in 'System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Xaml') {
    $refs += "/r:$framework\$name.dll"
}
foreach ($name in 'PresentationCore','PresentationFramework','WindowsBase') {
    $refs += "/r:$framework\WPF\$name.dll"
}
& "$framework\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 @refs /resource:Panel.xaml,Panel.xaml /win32icon:Luma.ico /out:LumaStudio4.exe Bluetooth.cs Colors.cs Panel.cs Audio.cs Studio.cs Spotify.cs Pulse.cs Live.cs Desktop.cs Remote.cs Language.cs Update.cs /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /resource:Remote.html,Remote.html
if ($LASTEXITCODE) { throw 'Build failed' }

