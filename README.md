# SilverDock Music

适用于 Windows 10（1809 及以上）和 Windows 11 的 64 位桌面音乐组件，提供播放器、同步歌词、主题和音频律动。

## 下载和启动

1. 到 [最新版本](https://github.com/mcry060322-design/SilverDock-Music/releases/latest) 的 **Assets** 区域，下载 **SilverDock-Music-win-x64.zip**。
2. 将压缩包完整解压到一个文件夹，双击 **SilverDock-Music.exe**。包内已附网易云服务所需的 Node.js 和依赖。系统需启用 .NET Framework 4.8 或更高版本。
3. 首次启动会打开音乐设置。想先试本地播放，可以将播放来源切换到「本地音乐文件夹」，选择存有 MP3 或 WAV 的文件夹，关闭设置后点击播放。同目录的同名 LRC 文件会用作同步歌词。

## 使用

- **客户端播放**：选择网易云客户端作为来源，打开已安装的网易云音乐并播放歌曲。进度与歌词可用性取决于客户端提供的信息。
- **每日推荐和喜欢的音乐**：在音乐设置中扫码连接自己的网易云账号，再选择相应来源。实际播放取决于账号曲库、地区和网络。
- **调整外观或位置**：右击音乐组件上方的网易云图标可以选择主题或移动组件。系统托盘菜单提供音乐设置、恢复位置和退出。
- **设置和缓存**：保存在当前 Windows 用户的 %LOCALAPPDATA%\SilverDock-Music\Data 中。更新时先从托盘退出，再解压新版。登录凭据由 Windows 当前用户加密保存。

## 从源码构建

在 Windows x64、.NET Framework 4.8 环境下打开 PowerShell，执行：

    .\build.ps1

编译结果位于 dist/SilverDock-Music。制作完整下载包还需要 npm 和网络，执行：

    .\package.ps1

编译脚本会获取固定版本的 Windows SDK 元数据和 NAudio；打包脚本会校验 Windows x64 Node.js 运行时并按 npm 锁文件安装生产依赖。

## 源码入口

[独立窗口与托盘](源码/Standalone.cs) · [播放控件](源码/MusicWidget.cs) · [本地播放](源码/LocalMusic.cs) · [同步歌词](源码/MusicLyricPanel.cs) · [网易云服务](服务/网易云/)

原创代码采用 [MIT 许可证](LICENSE)。NAudio 1.10.0、Node.js 及 npm 依赖遵循各自许可证，二进制发行包保留相关声明。
