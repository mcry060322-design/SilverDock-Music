$ErrorActionPreference = 'Stop'
$build = Join-Path $PSScriptRoot 'build'
$out = Join-Path $PSScriptRoot 'dist\SilverDock-Music'
New-Item -ItemType Directory -Path $out -Force | Out-Null
function Restore-Reference($name, $package, $version) {
    $target = Join-Path $build $name
    if (!(Test-Path "$target\*.nuspec")) {
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        $archive = Join-Path $build "$name.zip"
        Invoke-WebRequest -UseBasicParsing "https://api.nuget.org/v3-flatcontainer/$package/$version/$package.$version.nupkg" -OutFile $archive
        Expand-Archive -LiteralPath $archive -DestinationPath $target -Force
    }
}
Restore-Reference contracts microsoft.windows.sdk.contracts 10.0.19041.1
Restore-Reference naudio naudio 1.10.0
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('System','System.Core','System.Xml','System.Xaml','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Runtime.WindowsRuntime','System.Security','System.Net.Http','Microsoft.CSharp') | ForEach-Object { "/r:$fx\$_.dll" }
$refs += @('PresentationFramework','PresentationCore','WindowsBase','UIAutomationTypes','UIAutomationProvider') | ForEach-Object { "/r:$fx\WPF\$_.dll" }
foreach ($name in 'System.Runtime','System.Threading.Tasks') {
    $dll = Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\$name" -Recurse -Filter "$name.dll" | Select-Object -First 1
    $refs += "/r:$($dll.FullName)"
}
$refs += Get-ChildItem "$build\contracts\ref\netstandard2.0" -Filter '*.winmd' | ForEach-Object { "/r:$($_.FullName)" }
Copy-Item "$build\naudio\lib\net35\NAudio.dll" "$out\NAudio.dll" -Force
$refs += "/r:$out\NAudio.dll"
$files = Get-ChildItem "$PSScriptRoot\源码" -Filter '*.cs' | Select-Object -ExpandProperty FullName
& "$fx\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ "/out:$out\SilverDock-Music.exe" $refs $files
if ($LASTEXITCODE) { throw '音乐组件编译失败。' }
