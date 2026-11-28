using System;
using System.IO;
using System.Threading.Tasks;

namespace SilverDock {
    static class NetworkChecks {
        public static async Task<int> Run(string directory){
            Directory.CreateDirectory(directory);string log=Path.Combine(directory,"direct-network.txt");
            File.WriteAllText(log,"");
            try{
                var result=await MusicBridge.Call("networkcheck");if(Convert.ToInt32(result["lyricLength"])<=0)throw new Exception("歌词为空");
                File.AppendAllText(log,"网易云歌词、歌曲地址：直连成功\n");
                string local=await DirectAudioCache.Fetch(new Uri(WidgetHttp.Text(result,"url")),WidgetHttp.Text(result,"id"));
                File.AppendAllText(log,"音乐文件：直连下载成功（"+Math.Round(new FileInfo(local).Length/1024.0)+" KB）\n");return 0;
            }catch(Exception ex){File.AppendAllText(log,"未通过："+ex.Message+"\n");return 1;}
        }
    }
}
