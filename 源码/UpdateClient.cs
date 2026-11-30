using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace SilverDock {
    internal sealed class MusicRelease {
        public Version Version;
        public Uri Download;
        public string Digest;
        public long Size;
    }

    internal static class UpdateClient {
        const string Repository="mcry060322-design/SilverDock-Music";
        const string Package="SilverDock-Music-win-x64.zip";
        const long MaxPackageSize=256L*1024*1024;
        static readonly HttpClient http=CreateClient();
        internal static readonly Version Installed=Version.Parse(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

        static HttpClient CreateClient(){
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var client=new HttpClient(new HttpClientHandler {AllowAutoRedirect=false,UseCookies=false});
            client.Timeout=Timeout.InfiniteTimeSpan;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("SilverDock-Music-Updater/1");
            return client;
        }
        internal static async Task<MusicRelease> Check(CancellationToken token){
            var url=new Uri("https://api.github.com/repos/"+Repository+"/releases/latest");
            try{
                using(var response=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                    response.EnsureSuccessStatusCode();
                    return await ReadRelease(response,token).ConfigureAwait(false);
                }
            }catch(HttpRequestException){
                // GitHub may rate-limit anonymous API calls from a shared network.
                token.ThrowIfCancellationRequested();
            }
            var manifest=new Uri("https://github.com/"+Repository+"/releases/latest/download/update.json");
            using(var response=await OpenDownload(manifest,token).ConfigureAwait(false))
                return await ReadRelease(response,token).ConfigureAwait(false);
        }
        static async Task<MusicRelease> ReadRelease(HttpResponseMessage response,CancellationToken token){
            using(token.Register(response.Dispose)){
                await response.Content.LoadIntoBufferAsync(1024*1024).ConfigureAwait(false);
                return ParseRelease(await response.Content.ReadAsStringAsync().ConfigureAwait(false),Installed);
            }
        }
        internal static MusicRelease ParseRelease(string json,Version installed){
            var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(json);
            if(!Object.Equals(data["draft"],false) || !Object.Equals(data["prerelease"],false))return null;
            string tag=data["tag_name"] as string;
            if(tag==null || !Regex.IsMatch(tag,@"^v?[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$"))
                throw new InvalidDataException("发布版本号无效。");
            Version version=Version.Parse(tag.TrimStart('v'));
            if(version<=installed)return null;
            string expectedUrl="https://github.com/"+Repository+"/releases/download/"+tag+"/"+Package;
            foreach(var item in (System.Collections.IEnumerable)data["assets"]){
                var asset=(Dictionary<string,object>)item;
                if(!Object.Equals(asset["name"],Package) || !Object.Equals(asset["state"],"uploaded"))continue;
                object rawDigest;
                string digest=asset.TryGetValue("digest",out rawDigest)?rawDigest as string:null;
                long bytes=Convert.ToInt64(asset["size"],CultureInfo.InvariantCulture);
                if(!String.Equals(asset["browser_download_url"] as string,expectedUrl,StringComparison.Ordinal)
                    || bytes<=0 || bytes>MaxPackageSize || digest==null || !Regex.IsMatch(digest,@"^sha256:[0-9a-fA-F]{64}$"))
                    throw new InvalidDataException("新版安装包的下载地址、大小或校验信息无效。");
                return new MusicRelease{ Version=version,Download=new Uri(expectedUrl),Size=bytes,Digest=digest.Substring(7) };
            }
            throw new InvalidDataException("新版的 Windows 安装包尚未就绪，请稍后重试。");
        }
        static async Task<HttpResponseMessage> OpenDownload(Uri uri,CancellationToken token){
            for(int redirect=0;redirect<5;redirect++){
                var response=await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
                int status=(int)response.StatusCode;
                if(status==200)return response;
                var destination=response.Headers.Location;
                response.Dispose();
                if(status<300 || status>=400 || destination==null)throw new IOException("下载服务器返回 HTTP "+status+"。");
                uri=new Uri(uri,destination);
                string host=uri.IdnHost;
                if(uri.Scheme!=Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length!=0
                    || !(host=="github.com" || host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("下载服务器返回了无法验证的地址。");
            }
            throw new IOException("下载重定向次数过多。");
        }
        internal static async Task Download(MusicRelease release,string file,IProgress<int> progress,CancellationToken token){
            using(var response=await OpenDownload(release.Download,token).ConfigureAwait(false))
            using(token.Register(response.Dispose))
            using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
            using(var sha=SHA256.Create()){
                if(response.Content.Headers.ContentLength.HasValue && response.Content.Headers.ContentLength!=release.Size)
                    throw new InvalidDataException("下载大小与发布记录不一致。");
                var buffer=new byte[81920];long total=0;int last=-1,count;
                while((count=await input.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))!=0){
                    total+=count;
                    if(total>release.Size)throw new InvalidDataException("安装包超过发布记录的大小。");
                    sha.TransformBlock(buffer,0,count,buffer,0);
                    await output.WriteAsync(buffer,0,count,token).ConfigureAwait(false);
                    int percent=(int)(100*total/release.Size);
                    if(percent!=last){progress.Report(percent);last=percent;}
                }
                sha.TransformFinalBlock(new byte[0],0,0);
                string actual=BitConverter.ToString(sha.Hash).Replace("-","");
                if(total!=release.Size || !actual.Equals(release.Digest,StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("下载不完整或校验失败，请重试。");
            }
        }
        internal static string NewWorkDirectory(){
            string root=Path.Combine(Path.GetDirectoryName(MusicPaths.Data),"Updates");
            string work=Path.Combine(root,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            return work;
        }
        internal static void DiscardDownload(string work){
            if(String.IsNullOrEmpty(work))return;
            try{
                foreach(string name in new[]{"release.zip","install-update.ps1","ready","error.txt"})File.Delete(Path.Combine(work,name));
                Directory.Delete(work,false);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        internal static async Task StartInstaller(MusicRelease release,string work){
            string install=Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string script=Path.Combine(work,"install-update.ps1");
            File.Copy(Path.Combine(install,"更新","install-update.ps1"),script);
            string engine=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
            int pid;
            using(var current=Process.GetCurrentProcess())pid=current.Id;
            string arguments=String.Format(CultureInfo.InvariantCulture,
                "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{0}\" -InstallDir \"{1}\" -PackagePath \"{2}\" -ParentId {3} -ExpectedVersion {4} -ExpectedSha256 {5}",
                script,install,Path.Combine(work,"release.zip"),pid,release.Version,release.Digest);
            using(var child=Process.Start(new ProcessStartInfo(engine,arguments){WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true})){
                var elapsed=Stopwatch.StartNew();
                while(!child.HasExited){
                    if(File.Exists(Path.Combine(work,"ready")))return;
                    if(elapsed.Elapsed>TimeSpan.FromSeconds(120)){
                        try{child.Kill();child.WaitForExit(3000);}catch(InvalidOperationException){}
                        throw new IOException("更新程序启动超时。");
                    }
                    await Task.Delay(150);
                }
                string reason=Path.Combine(work,"error.txt");
                throw new IOException(File.Exists(reason)?File.ReadAllText(reason):"更新程序未能准备好安装。请确认程序所在文件夹可写，再试一次。");
            }
        }
    }
}
