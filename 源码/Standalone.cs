using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml.Serialization;
using Forms = System.Windows.Forms;

namespace SilverDock {
    static class MusicPaths {
        internal static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SilverDock-Music", "Data");
    }
    static class Native {
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    }

    public class MusicConfig {
        public DesktopWidgetConfig Widgets { get; set; }
        public MusicConfig() { Widgets = new DesktopWidgetConfig(); }
    }

    public partial class DockWindow : Window {

        readonly string configPath;
        readonly MusicConfig config;
        readonly Forms.NotifyIcon tray;
        readonly DispatcherTimer timer;
        DesktopWidget musicWidget;
        Window widgetSettings;
        public bool WidgetClosing { get; private set; }
        public double WidgetDpi { get { return SystemParameters.PrimaryScreenWidth > 0 ? Forms.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth : 1; } }

        public DockWindow() {
            configPath = Path.Combine(MusicPaths.Data, "settings.xml");
            Directory.CreateDirectory(Path.Combine(MusicPaths.Data, "Lyrics"));
            bool firstLaunch = !File.Exists(configPath);
            config = LoadSettings();
            config.Widgets.Normalize();
            config.Widgets.Music.Visible = true;
            BuildMusicWidget(SystemParameters.WorkArea.Left + 22, SystemParameters.WorkArea.Top + 25);
            musicWidget.Show();
            InitMedia();
            PrepareFirstDirectSong();
            tray = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "SilverDock Music", Visible = true };
            tray.ContextMenuStrip = new Forms.ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("音乐设置", null, delegate { ShowWidgetSettings(); });
            tray.ContextMenuStrip.Items.Add("恢复默认位置", null, delegate { musicWidget.Reset(); });
            tray.ContextMenuStrip.Items.Add("检查更新", null, delegate { OpenUpdateCheck(); });
            tray.ContextMenuStrip.Items.Add("退出", null, delegate { ExitPlayer(); });
            tray.DoubleClick += delegate { ShowWidgetSettings(); };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            int tick = 0;
            timer.Tick += delegate {
                if (++tick >= 4) {
                    tick = 0;
                    UpdateMusicSpacing();
                    musicWidget.RefreshSize();
                    musicWidget.MaintainDisplay();
                }
                if (config.Widgets.MusicSource == "client" || tick == 0) UpdateMusic();
            };
            timer.Start();
            if (firstLaunch) Dispatcher.BeginInvoke(new Action(ShowWidgetSettings));
            StartUpdateChecks();
        }

        SolidColorBrush Brush(string color) { return (SolidColorBrush)new BrushConverter().ConvertFromString(color); }
        MusicConfig LoadSettings() {
            if (File.Exists(configPath)) {
                try { using (var f = File.OpenRead(configPath)) return (MusicConfig)new XmlSerializer(typeof(MusicConfig)).Deserialize(f); }
                catch (InvalidOperationException) { }
            }
            return new MusicConfig();
        }
        void Save() {
            var temp = configPath + ".tmp";
            using (var f = File.Create(temp)) new XmlSerializer(typeof(MusicConfig)).Serialize(f, config);
            if (File.Exists(configPath)) File.Replace(temp, configPath, null); else File.Move(temp, configPath);
        }
        public void ShowWidgetSettings() {
            if (widgetSettings != null) { widgetSettings.Activate(); return; }
            var root = new StackPanel { Margin = new Thickness(18) };
            var window = new Window { Title = "SilverDock Music · 音乐设置", Width = 520, Height = 640, WindowStartupLocation = WindowStartupLocation.CenterScreen };
            widgetSettings = window;
            AddMusicThemeSettings(root);
            AddDirectMusicSettings(root);
            AddWidgetSlider(root, "组件大小", config.Widgets.Music.Scale, .65, 1.6, delegate(double v) { config.Widgets.Music.Scale=v; musicWidget.Apply(); musicWidget.KeepVisible(); Save(); });
            AddWidgetSlider(root, "歌词偏移（秒）", config.Widgets.LyricOffset, -5, 5, delegate(double v) { config.Widgets.LyricOffset=v; Save(); });
            var import = new Button { Content = "为当前歌曲导入 LRC 歌词", Margin = new Thickness(0,8,0,0) };
            import.Click += delegate { ImportLyrics(); };
            root.Children.Add(import);
            var update = new Button { Content = "检查更新 · v" + UpdateClient.Installed, Margin = new Thickness(0,8,0,0) };
            update.Click += delegate { OpenUpdateCheck(); };
            root.Children.Add(update);
            window.Content = new ScrollViewer { Content=root, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            window.Closed += delegate { widgetSettings=null; if (!WidgetClosing) { musicWidget.SetEditing(false); Save(); } };
            musicWidget.SetEditing(true);
            window.Show();
        }
        void ExitPlayer() {
            WidgetClosing = true;
            StopUpdateChecks();
            timer.Stop();
            StopDirectPlayer();
            StopLocalPlayer();
            if (widgetSettings != null) widgetSettings.Close();
            if (musicLoginWindow != null) musicLoginWindow.Close();
            musicWidget.Close();
            tray.Dispose();
            Application.Current.Shutdown();
        }
    }
    static class Program {
        [STAThread] public static void Main() {
            bool first;
            using (var mutex = new Mutex(true, "Local\\SilverDockMusicStandalone", out first)) {
                if (!first) { MessageBox.Show("SilverDock Music 已在运行，请从系统托盘打开音乐设置。"); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                try { new DockWindow(); app.Run(); }
                catch (Exception e) { MessageBox.Show(e.Message, "SilverDock Music 启动失败"); }
            }
        }
    }
}
