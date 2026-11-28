$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$out = Join-Path $PSScriptRoot 'dist\SilverDock-Music'
$service = Join-Path $out '服务\网易云'
$runtime = Join-Path $out '服务\运行时'
New-Item -ItemType Directory -Force $service,$runtime | Out-Null
foreach ($file in 'bridge.cjs','client-reader.js','client-seek.js','package.json','package-lock.json') {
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
Copy-Item "$PSScriptRoot\licenses" -Destination $out -Recurse -Force
Copy-Item "$PSScriptRoot\LICENSE","$PSScriptRoot\README.md" -Destination $out -Force
$zip = Join-Path $PSScriptRoot 'dist\SilverDock-Music-win-x64.zip'
# Include only the distributable files. User-generated settings and caches are never packaged.
& tar.exe -ac -f $zip -C $out SilverDock-Music.exe NAudio.dll README.md LICENSE licenses 服务
if ($LASTEXITCODE) { throw '发行包创建失败。' }
Get-FileHash $zip
