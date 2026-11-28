# SilverDock Music

SilverDock 的 Windows 桌面音乐组件源码。组件用 C# 和 WPF 绘制播放器，显示当前歌曲、播放进度、同步歌词和音频可视化，支持本地音乐与网易云音乐。

## 从哪里读起

| 功能 | 源文件 |
| --- | --- |
| 播放器布局、播放控制、LRC 歌词解析 | [MusicWidget.cs](源码/MusicWidget.cs) |
| 歌词面板与播放时钟 | [MusicLyricPanel.cs](源码/MusicLyricPanel.cs)、[LyricPlaybackClock.cs](源码/LyricPlaybackClock.cs) |
| 本地曲库与网易云直连播放 | [LocalMusic.cs](源码/LocalMusic.cs)、[DirectMusic.cs](源码/DirectMusic.cs) |
| 网易云服务与客户端交互 | [服务/网易云](服务/网易云/) |
| 频谱与音量控制 | [AudioSpectrum.cs](源码/AudioSpectrum.cs)、[MusicVolume.cs](源码/MusicVolume.cs) |

## 集成说明

本仓库发布的是从 SilverDock 拆出的音乐模块。多个源文件共同实现宿主的部分类 DockWindow，依赖宿主提供的窗口、设置存储、桌面挂载逻辑及资源。仓库尚不能独立编译为可直接运行的播放器。

网易云服务使用 Node.js。在「服务/网易云」目录运行 npm ci，可按锁文件安装依赖。桌面端还使用 Windows 媒体接口以及 NAudio；集成时需提供相应引用。

## 许可证

原创源码采用 [MIT 许可证](LICENSE)。第三方依赖各自遵循其原有许可证。
