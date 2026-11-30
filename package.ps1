$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$out = Join-Path $PSScriptRoot 'dist\SilverDock-Music'
$service = Join-Path $out '服务\网易云'
$runtime = Join-Path $out '服务\运行时'
$updateDir = Join-Path $out '更新'
New-Item -ItemType Directory -Force $service,$runtime,$updateDir | Out-Null
$serviceFiles = @('bridge.cjs','client-reader.js','client-seek.js','package.json','package-lock.json')
foreach ($file in $serviceFiles) {
    Copy-Item -LiteralPath (Join-Path "$PSScriptRoot\服务\网易云" $file) -Destination $service -Force
}
$node = Join-Path $runtime 'node.exe'
$expected = '14319838b3f355e0398c13569a90270bce4fc68f25189f58c59b03dadae0e6d5'
if (!(Test-Path $node) -or (Get-FileHash $node).Hash -ne $expected) {
    Invoke-WebRequest -UseBasicParsing 'https://nodejs.org/dist/v26.13.0/win-x64/node.exe' -OutFile $node
}
if ((Get-FileHash $node).Hash -ne $expected) { throw 'Node.js 校验失败。' }
& npm.cmd ci --prefix $service --omit=dev --ignore-scripts --no-audit --no-fund
if ($LASTEXITCODE) { throw '安装音乐服务依赖失败。' }
Copy-Item "$PSScriptRoot\LICENSE","$PSScriptRoot\README.md" -Destination $out -Force
# Windows PowerShell 5.1 needs a BOM when the helper contains Chinese path names.
$helper = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '更新\install-update.ps1'))
[IO.File]::WriteAllText((Join-Path $updateDir 'install-update.ps1'),$helper,[Text.UTF8Encoding]::new($true))

# Enumerate only files installed by this release. Never enumerate the whole
# dist folder: it may also contain local settings, login details or caches.
$files = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
foreach ($file in 'SilverDock-Music.exe','NAudio.dll','README.md','LICENSE','服务/运行时/node.exe','更新/install-update.ps1','更新/package-files.txt') {
    [void]$files.Add($file)
}
foreach ($file in $serviceFiles) { [void]$files.Add("服务/网易云/$file") }
foreach ($license in Get-ChildItem -LiteralPath "$PSScriptRoot\licenses" -Recurse -File) {
    $relative = $license.FullName.Substring($PSScriptRoot.Length+1).Replace('\','/')
    $destination = Join-Path $out $relative
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
    Copy-Item -LiteralPath $license.FullName -Destination $destination -Force
    [void]$files.Add($relative)
}
foreach ($dependency in Get-ChildItem -LiteralPath "$service\node_modules" -Recurse -File -Force) {
    [void]$files.Add($dependency.FullName.Substring($out.Length+1).Replace('\','/'))
}
$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $updateDir 'package-files.txt'),([string]::Join("`n",$files)+"`n"),$utf8)

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = Join-Path $PSScriptRoot 'dist\SilverDock-Music-win-x64.zip'
$temporary = "$zip.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    $stream = [IO.File]::Open($temporary,[IO.FileMode]::CreateNew)
    try {
        $archive = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true,$utf8)
        try {
            foreach ($file in $files) {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,(Join-Path $out $file),$file,[IO.Compression.CompressionLevel]::Optimal)
            }
        } finally { $archive.Dispose() }
    } finally { $stream.Dispose() }
    if ([IO.File]::Exists($zip)) {
        [IO.File]::Replace($temporary,$zip,[System.Management.Automation.Language.NullString]::Value)
    } else {
        [IO.File]::Move($temporary,$zip)
    }
} finally {
    if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
}
$hash = Get-FileHash -Algorithm SHA256 -LiteralPath $zip
$version = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $out 'SilverDock-Music.exe')).Version.ToString(3)
$asset = Get-Item -LiteralPath $zip
$tag = "v$version"
$release = [ordered]@{
    tag_name = $tag
    draft = $false
    prerelease = $false
    assets = @([ordered]@{
        name = $asset.Name
        state = 'uploaded'
        size = $asset.Length
        digest = 'sha256:'+$hash.Hash.ToLowerInvariant()
        browser_download_url = "https://github.com/mcry060322-design/SilverDock-Music/releases/download/$tag/$($asset.Name)"
    })
}
$releaseJson = ConvertTo-Json -InputObject $release -Depth 4
[IO.File]::WriteAllText((Join-Path $PSScriptRoot 'dist\update.json'),$releaseJson+[Environment]::NewLine,$utf8)
$hash
