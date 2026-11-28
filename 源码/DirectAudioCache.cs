using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace SilverDock {
    static class DirectAudioCache {
        static string CachePath(Uri url,string id){
            if(String.IsNullOrEmpty(id)||!id.All(Char.IsDigit))throw new Exception("歌曲编号无效");
            string extension=Path.GetExtension(url.AbsolutePath);if(extension!=".m4a"&&extension!=".flac")extension=".mp3";
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Data","MusicCache",id+extension);
        }
        public static string Find(Uri url,string id){
            var file=new FileInfo(CachePath(url,id));
            try{return file.Exists&&file.Length>1024?file.FullName:null;}catch(IOException){return null;}
        }
        public static Task<string> Fetch(Uri url,string id,CancellationToken cancel=default(CancellationToken)){return Task.Run(delegate{
            cancel.ThrowIfCancellationRequested();
            var existing=Find(url,id);if(existing!=null)return existing;
            string path=CachePath(url,id),directory=Path.GetDirectoryName(path);Directory.CreateDirectory(directory);
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".part";
            try{
                ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
                var request=(HttpWebRequest)WebRequest.Create(url);request.Proxy=null;request.Timeout=25000;request.ReadWriteTimeout=15000;
                using(cancel.Register(request.Abort))
                using(var response=(HttpWebResponse)request.GetResponse()){
                    if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("服务器未返回完整音频文件");
                    if(response.ContentType!=null&&(response.ContentType.Contains("text/")||response.ContentType.Contains("json")))throw new Exception("音乐服务器未返回音频，请重试或切换下一首");
                    using(var input=response.GetResponseStream())using(var output=File.Create(temporary)){
                        var buffer=new byte[65536];long total=0;int count;
                        while((count=input.Read(buffer,0,buffer.Length))>0){cancel.ThrowIfCancellationRequested();total+=count;if(total>64*1024*1024)throw new Exception("歌曲文件超过缓存限制");output.Write(buffer,0,count);}
                        if(total<=1024||(response.ContentLength>=0&&total!=response.ContentLength))throw new Exception("歌曲下载不完整，请重试");
                    }
                }
                cancel.ThrowIfCancellationRequested();
                try{File.Move(temporary,path);}catch(IOException){if(!File.Exists(path)||new FileInfo(path).Length<=1024)throw;File.Delete(temporary);}
                foreach(var old in new DirectoryInfo(directory).GetFiles().Where(x=>x.Extension!=".part").OrderByDescending(x=>x.LastWriteTimeUtc).Skip(3))try{old.Delete();}catch{}
                return path;
            }catch{try{if(File.Exists(temporary))File.Delete(temporary);}catch{}throw;}
        });}
    }
}
