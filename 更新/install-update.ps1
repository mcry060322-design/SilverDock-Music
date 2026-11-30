param(
    [Parameter(Mandatory=$true)][string]$InstallDir,
    [Parameter(Mandatory=$true)][string]$PackagePath,
    [Parameter(Mandatory=$true)][int]$ParentId,
    [Parameter(Mandatory=$true)][string]$ExpectedVersion,
    [Parameter(Mandatory=$true)][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$ExpectedSha256
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression
$engine=@'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

public sealed class MusicPackageInstall {
    const string App = "SilverDock-Music.exe", Inventory = "更新/package-files.txt";
    static readonly string[] Required = {App, "NAudio.dll", "服务/运行时/node.exe",
        "服务/网易云/bridge.cjs", "更新/install-update.ps1", Inventory};
    static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;
    static readonly Regex DeviceName = new Regex(@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)",RegexOptions.IgnoreCase);
    readonly string install, work, incoming, previous;
    readonly HashSet<string> files = new HashSet<string>(Names);
    readonly List<string> obsolete = new List<string>(), saved = new List<string>(), placed = new List<string>(), made = new List<string>();
    bool keepBackup;

    public MusicPackageInstall(string folder) {
        install = Path.GetFullPath(folder);
        for (var dir = new DirectoryInfo(install); dir != null; dir = dir.Parent) CheckLink(dir.FullName);
        if (!File.Exists(Target(App))) throw new IOException("没有找到独立音乐版程序。");
        work = Path.Combine(install,".silverdock-update-"+Guid.NewGuid().ToString("N"));
        incoming = Path.Combine(work,"new"); previous = Path.Combine(work,"old");
        Directory.CreateDirectory(incoming);
    }
    static void CheckLink(string path) {
        try {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("更新路径包含重解析点：" + path);
        } catch (FileNotFoundException) {} catch (DirectoryNotFoundException) {}
    }
    string Target(string name) {
        string path=install;
        foreach(string part in name.Split('/')) {
            path=Path.Combine(path,part);
            CheckLink(path);
        }
        return path;
    }
    static bool InDir(string name,string dir) {return name.StartsWith(dir+"/",StringComparison.Ordinal);}
    static void ValidateName(string name,bool directory) {
        if (String.IsNullOrEmpty(name) || name.IndexOf('\\')>=0) throw new InvalidDataException("无效的压缩包路径。");
        foreach(string part in name.Split('/')) {
            if (String.IsNullOrEmpty(part) || part.Length>255 || part.EndsWith(".") || part.EndsWith(" ")
                || part.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || DeviceName.IsMatch(part) || part.Contains("\uFFFD"))
                throw new InvalidDataException("压缩包包含无效文件名：" + name);
        }
        bool allowed=name==App || name=="README.md" || name=="LICENSE" || name=="NAudio.dll"
            || InDir(name,"licenses") || name=="更新/install-update.ps1" || name==Inventory
            || name=="服务/运行时/node.exe" || InDir(name,"服务/网易云");
        if (directory) allowed=InDir(name,"licenses") || name=="licenses" || name=="更新" || name=="服务"
            || name=="服务/运行时" || name=="服务/网易云" || InDir(name,"服务/网易云");
        if(!allowed) throw new InvalidDataException("不支持的更新文件：" + name);
    }
    static Version Version4(string value) {
        Version v;
        if (!Version.TryParse(value,out v)) throw new InvalidDataException("版本号无效：" + value);
        return new Version(v.Major,v.Minor,Math.Max(v.Build,0),Math.Max(v.Revision,0));
    }
    static Version FileVersion(string file) {
        var f=FileVersionInfo.GetVersionInfo(file);
        return new Version(f.FileMajorPart,f.FileMinorPart,f.FileBuildPart,f.FilePrivatePart);
    }
    static HashSet<string> ReadInventory(string file) {
        if(new FileInfo(file).Length>4*1024*1024) throw new InvalidDataException("更新文件清单过大。");
        var result=new HashSet<string>(Names);
        foreach(string name in File.ReadLines(file,new UTF8Encoding(false,true))) {
            ValidateName(name,false);
            if(!result.Add(name) || result.Count>20000) throw new InvalidDataException("更新文件清单无效。");
        }
        return result;
    }
    public void Prepare(string zip,string expected,string digest) {
        var expectedVersion=Version4(expected);
        if(expectedVersion<=FileVersion(Target(App))) throw new InvalidDataException("目标版本须高于当前版本。");
        using(var input=new FileStream(zip,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            using(var sha=SHA256.Create()) {
                string actual=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
                if(!Names.Equals(actual,digest)) throw new InvalidDataException("下载包 SHA-256 校验失败。");
            }
            input.Position=0;
            var buffer=new byte[81920];
            using(var archive=new ZipArchive(input,ZipArchiveMode.Read,true,Encoding.UTF8)) {
                if(archive.Entries.Count>20000) throw new InvalidDataException("更新包包含过多条目。");
                long remaining=512L*1024*1024;
                var entries=new HashSet<string>(Names);
                foreach(var entry in archive.Entries) {
                    bool directory=entry.FullName.EndsWith("/");
                    string name=directory?entry.FullName.Substring(0,entry.FullName.Length-1):entry.FullName;
                    ValidateName(name,directory);
                    int kind=(entry.ExternalAttributes>>16)&0xF000;
                    if(!entries.Add(name) || (entry.ExternalAttributes&0x400)!=0 || (kind!=0 && kind!=(directory?0x4000:0x8000)))
                        throw new InvalidDataException("压缩包包含重复或非普通文件：" + name);
                    if(directory) continue;
                    if(entry.Length>remaining || entry.Length>256L*1024*1024) throw new InvalidDataException("更新包解压大小超过限制。");
                    remaining-=entry.Length;
                    string stage=Path.Combine(incoming,name);
                    Directory.CreateDirectory(Path.GetDirectoryName(stage));
                    using(var stream=entry.Open()) using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                        long left=entry.Length;
                        int count;
                        while ((count=stream.Read(buffer,0,buffer.Length))>0) {
                            if(count>left) throw new InvalidDataException("更新文件大小不符：" + name);
                            output.Write(buffer,0,count); left-=count;
                        }
                        if(left!=0) throw new InvalidDataException("更新文件不完整：" + name);
                    }
                    files.Add(name);
                }
            }
        }
        if(Required.Any(p=>!files.Contains(p)) || !files.SetEquals(ReadInventory(Path.Combine(incoming,Inventory))))
            throw new InvalidDataException("更新包缺少必需文件或与文件清单不符。");
        if(FileVersion(Path.Combine(incoming,App))!=expectedVersion)
            throw new InvalidDataException("程序版本与发布版本不符。");
        string oldInventory=Target(Inventory);
        if(File.Exists(oldInventory))
            obsolete.AddRange(ReadInventory(oldInventory).Where(p=>!files.Contains(p)));
        foreach(string name in files.Concat(obsolete)) {
            if(Directory.Exists(Target(name))) throw new IOException("文件位置已被同名目录占用：" + name);
        }
    }
    void EnsureParent(string path) {
        if(Directory.Exists(path)) return;
        EnsureParent(Path.GetDirectoryName(path));
        Directory.CreateDirectory(path); made.Add(path);
    }
    public void Apply() {
        foreach(string name in obsolete.Concat(files.Where(p=>!Names.Equals(p,App))).Concat(new[]{App})) {
            string target=Target(name);
            if(File.Exists(target)) {
                string backup=Path.Combine(previous,name);
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                if(files.Contains(name)) {
                    File.Replace(Path.Combine(incoming,name),target,backup,true);
                    saved.Add(name); placed.Add(name);
                }else{
                    File.Move(target,backup); saved.Add(name);
                }
            }
            else if(files.Contains(name)) {
                EnsureParent(Path.GetDirectoryName(target));
                File.Move(Path.Combine(incoming,name),target); placed.Add(name);
            }
        }
    }
    public void Rollback() {
        keepBackup=true;
        foreach(string name in Enumerable.Reverse(placed)) File.Delete(Target(name));
        foreach(string name in Enumerable.Reverse(saved)) File.Move(Path.Combine(previous,name),Target(name));
        foreach(string dir in Enumerable.Reverse(made))
            if(!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        keepBackup=false;
    }
    public string RecoveryPath {get{return previous;}}
    public void Clean() {
        if(!keepBackup && Directory.Exists(work)) Directory.Delete(work,true);
    }
}
'@

$transaction=$null
$ready=$false
$parentExited=$false
$installLock=$null
$failed=$false
$transactionStarted=$false
$entryPoint=Join-Path $InstallDir 'SilverDock-Music.exe'
$downloadDir=Split-Path -LiteralPath $PackagePath
$dataDir=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SilverDock-Music\Data'
$encoding=New-Object Text.UTF8Encoding($false)
try {
    Add-Type -TypeDefinition $engine -ReferencedAssemblies 'System.dll','System.Core.dll','System.IO.Compression.dll'
    $transaction=[MusicPackageInstall]::new($InstallDir)
    $transaction.Prepare($PackagePath,$ExpectedVersion,$ExpectedSha256)
    # Parent keeps running until validation has completed and it sees this marker.
    $parent=Get-Process -Id $ParentId -ErrorAction SilentlyContinue
    if(!$parent -or $parent.Path -ne [IO.Path]::GetFullPath($entryPoint)){throw '更新请求的程序已经退出或改变。'}
    [IO.File]::WriteAllText((Join-Path $downloadDir 'ready'),'',$encoding)
    $ready=$true
    if(!$parent.WaitForExit(30000)){throw '未能退出播放器，请从托盘退出后再试。'}
    $parentExited=$true
    $newMutex=$false
    $installLock=[Threading.Mutex]::new($true,'Local\SilverDockMusicStandalone',[ref]$newMutex)
    if(!$newMutex){$parentExited=$false;throw '另一播放器实例已打开，请稍后再试。'}
    $transactionStarted=$true
    $transaction.Apply()
    $installLock.Dispose()
    $installLock=$null
    Start-Process -FilePath $entryPoint -WorkingDirectory $InstallDir
    $transactionStarted=$false
    $oldError=Join-Path $dataDir 'update-error.txt'
    if([IO.File]::Exists($oldError)){try{[IO.File]::Delete($oldError)}catch{}}
} catch {
    $failed=$true
    $detail=$_.Exception.GetBaseException().Message
    $canRestart=$parentExited
    if($transactionStarted){
        try{$transaction.Rollback()}catch{
            $canRestart=$false
            $detail+=" 还原未完成，请保留备份目录："+$transaction.RecoveryPath
        }
    }
    try{
        if($ready){
            [IO.Directory]::CreateDirectory($dataDir) | Out-Null
            [IO.File]::WriteAllText((Join-Path $dataDir 'update-error.txt'),$detail,$encoding)
        }
        [IO.File]::WriteAllText((Join-Path $downloadDir 'error.txt'),$detail,$encoding)
    }catch{}
    if($installLock){$installLock.Dispose();$installLock=$null}
    if($canRestart){try{Start-Process -FilePath $entryPoint -WorkingDirectory $InstallDir}catch{}}
    [Console]::Error.WriteLine($detail)
} finally {
    if($installLock){$installLock.Dispose()}
    if($transaction){try{$transaction.Clean()}catch{}}
    if($ready -and $parentExited){
        # Remove only this workflow's named files in its private GUID directory.
        $updates=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'SilverDock-Music\Updates'
        $workDir=[IO.DirectoryInfo]::new($downloadDir)
        if($workDir.Parent.FullName -eq $updates -and $workDir.Name -match '^[a-f0-9-]{32,36}$' -and
            ($workDir.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0){
            foreach($file in 'ready','release.zip','install-update.ps1','error.txt'){
                try{[IO.File]::Delete((Join-Path $workDir.FullName $file))}catch{}
            }
            try{[IO.Directory]::Delete($workDir.FullName)}catch{}
        }
    }
}
if($failed){exit 1}
