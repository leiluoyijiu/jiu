using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;
using ShapePath = System.Windows.Shapes.Path;

[assembly: AssemblyTitle("时幕")]
[assembly: AssemblyProduct("时幕")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Liubai
{
    internal enum Theme { White, Night, Local }

    internal static class App
    {
        private static readonly Lazy<BitmapFrame> windowIcon = new Lazy<BitmapFrame>(LoadWindowIcon);

        public static BitmapFrame WindowIcon { get { return windowIcon.Value; } }

        private static BitmapFrame LoadWindowIcon()
        {
            using (Stream stream = typeof(App).Assembly.GetManifestResourceStream("timer.ico"))
            {
                var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                BitmapFrame best = decoder.Frames[0];
                foreach (BitmapFrame frame in decoder.Frames)
                    if (frame.PixelWidth > best.PixelWidth) best = frame;
                best.Freeze();
                return best;
            }
        }

        [STAThread]
        public static void Main()
        {
            try
            {
                var app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.Run(new SetupWindow());
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.GetBaseException().Message, "时幕", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        public static Grid Load(string name)
        {
            using (Stream stream = typeof(App).Assembly.GetManifestResourceStream(name + ".xaml"))
                return (Grid)XamlReader.Load(stream);
        }

        public static T Part<T>(this FrameworkElement root, string name) where T : FrameworkElement
        {
            return (T)root.FindName(name);
        }

        public static void Mark(this Button button, bool selected)
        {
            button.Tag = selected ? "selected" : null;
        }
    }

    internal sealed class SetupWindow : Window
    {
        private readonly Grid page = App.Load("Setup");
        private readonly TextBox minutes, seconds, goal;
        private readonly TextBlock error;
        private readonly Panel durations, goals;
        private readonly int[] choices = {5, 15, 25, 45, 60};
        private readonly string[] activities = {"阅读", "学习", "工作", "写作", "休息"};
        private readonly string[] icons = {
            "M9,4 Q6,2 1.5,3 V14 Q6,13 9,15 Q12,13 16.5,14 V3 Q12,2 9,4 V15",
            "M1,7 L9,3 17,7 9,11 Z M4,9 V13 Q9,16.5 14,13 V9 M17,7 V12",
            "M3,5 H15 Q16.5,5 16.5,6.5 V14 Q16.5,15.5 15,15.5 H3 Q1.5,15.5 1.5,14 V6.5 Q1.5,5 3,5 Z M6,5 V2.5 H12 V5 M2,9 Q9,12 16,9 M9,10 V12",
            "M2,16 L3,12 13,2 Q14,1.2 15.5,2.7 Q17,4 16,5 L6,15 Z M11,4 L14,7 M10,16 H16",
            "M2,6 H13 V10 Q13,15 8,15 H7 Q2,15 2,10 Z M13,7 H15 C18,7 17,12 13,12 M5,1.5 V3 M9,1.5 V3"
        };
        private Theme theme;
        private string file;
        private readonly string wallpaperPreferencePath;
        private readonly string sessionPreferencePath;

        public SetupWindow() : this(PreferenceFile.PathFor("wallpaper.txt"), PreferenceFile.PathFor("session.txt")) { }

        internal SetupWindow(string wallpaperPreferencePath, string sessionPreferencePath)
        {
            this.wallpaperPreferencePath = wallpaperPreferencePath;
            this.sessionPreferencePath = sessionPreferencePath;
            Title = "时幕";
            Icon = App.WindowIcon;
            page.Part<Image>("TitleIcon").Source = Icon;
            ResizeMode = ResizeMode.CanMinimize;
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowChrome.SetWindowChrome(this, new WindowChrome {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0), UseAeroCaptionButtons = false
            });
            double scale = Math.Min(1, Math.Min((SystemParameters.WorkArea.Width - 16) / page.Width,
                                                 (SystemParameters.WorkArea.Height - 16) / page.Height));
            Width = page.Width * scale;
            Height = page.Height * scale;
            Content = new Viewbox {Child = page};
            page.Part<Grid>("TitleBar").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            page.Part<Button>("Minimize").Click += delegate { WindowState = WindowState.Minimized; };
            page.Part<Button>("Close").Click += delegate { Close(); };
            page.Part<Button>("LongGoals").Click += delegate {
                new LongGoalsWindow { Owner = this }.ShowDialog();
            };

            minutes = page.Part<TextBox>("Minutes");
            seconds = page.Part<TextBox>("Seconds");
            goal = page.Part<TextBox>("Goal");
            error = page.Part<TextBlock>("Error");
            durations = page.Part<Panel>("Durations");
            goals = page.Part<Panel>("Goals");
            BindTime(minutes, 999);
            BindTime(seconds, 59);
            foreach (int value in choices)
            {
                var button = new Button { Content = value + " 分钟", Margin = new Thickness(4,0,4,0) };
                int preset = value;
                button.Click += delegate {
                    minutes.Text = preset.ToString("00");
                    seconds.Text = "00";
                    RefreshDuration();
                };
                durations.Children.Add(button);
            }
            RefreshDuration();
            for (int i = 0; i < activities.Length; ++i)
            {
                var row = new StackPanel {Orientation = Orientation.Horizontal};
                row.Children.Add(new ShapePath {Data = Geometry.Parse(icons[i]), Style = (Style)page.Resources["LineIcon"]});
                row.Children.Add(new TextBlock {Text = activities[i]});
                var button = new Button {Content = row, Margin = new Thickness(4,0,4,0), FontSize = 13};
                string activity = activities[i];
                button.Click += delegate { goal.Text = goal.Text == activity ? "" : activity; };
                goals.Children.Add(button);
            }
            goal.TextChanged += delegate {
                page.Part<TextBlock>("Hint").Visibility = goal.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                for (int i = 0; i < activities.Length; ++i)
                    ((Button)goals.Children[i]).Mark(activities[i] == goal.Text);
            };
            page.Part<Button>("White").Click += delegate { SetTheme(Theme.White); };
            page.Part<Button>("Night").Click += delegate { SetTheme(Theme.Night); };
            page.Part<Button>("Local").Click += ChooseFile;
            page.Part<Button>("Start").Click += BeginFocus;
            int savedDuration;
            string savedGoal;
            if (SessionPreference.TryRead(sessionPreferencePath, out savedDuration, out savedGoal))
            {
                minutes.Text = (savedDuration / 60).ToString("00", CultureInfo.InvariantCulture);
                seconds.Text = (savedDuration % 60).ToString("00", CultureInfo.InvariantCulture);
                goal.Text = savedGoal;
            }
            Theme savedTheme = WallpaperPreference.Read(wallpaperPreferencePath, out file);
            if (savedTheme == Theme.Local && !File.Exists(file))
            {
                ApplyTheme(Theme.White);
                error.Text = "找不到上次的壁纸，已使用纯白背景";
            }
            else
                ApplyTheme(savedTheme);
        }

        private static int Number(TextBox input)
        {
            int number;
            if (input.Text.Length == 0) return 0;
            return int.TryParse(input.Text, NumberStyles.None, CultureInfo.InvariantCulture, out number)
                ? number : -1;
        }

        private void BindTime(TextBox input, int limit)
        {
            InputMethod.SetIsInputMethodEnabled(input, false);
            input.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (!input.IsKeyboardFocusWithin)
                {
                    e.Handled = true;
                    input.Focus();
                }
            };
            input.GotKeyboardFocus += delegate { input.SelectAll(); };
            input.LostKeyboardFocus += delegate {
                int value = Number(input);
                if (value >= 0) input.Text = value.ToString("00");
            };
            input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Up && e.Key != Key.Down) return;
                int value = Math.Max(0, Math.Min(limit, Number(input) + (e.Key == Key.Up ? 1 : -1)));
                input.Text = value.ToString("00");
                input.SelectAll();
                e.Handled = true;
            };
            input.PreviewTextInput += delegate(object sender, TextCompositionEventArgs e) {
                foreach (char c in e.Text)
                    if (c < '0' || c > '9') e.Handled = true;
            };
            DataObject.AddPastingHandler(input, delegate(object sender, DataObjectPastingEventArgs e) {
                string text = e.DataObject.GetData(DataFormats.UnicodeText) as string;
                int value;
                if (text == null || text.Length + input.Text.Length - input.SelectionLength > input.MaxLength ||
                    !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value))
                    e.CancelCommand();
            });
            input.TextChanged += delegate { RefreshDuration(); };
        }

        private void RefreshDuration()
        {
            error.Text = "";
            for (int i = 0; i < durations.Children.Count; ++i)
                ((Button)durations.Children[i]).Mark(Number(minutes) == choices[i] && Number(seconds) == 0);
        }

        private void SetTheme(Theme value)
        {
            ApplyTheme(value);
            error.Text = WallpaperPreference.Write(wallpaperPreferencePath, theme, file)
                ? "" : "本次可以使用该背景，但无法保存到下次启动";
        }

        private void ApplyTheme(Theme value)
        {
            theme = value;
            page.Part<Button>("White").Mark(theme == Theme.White);
            page.Part<Button>("Night").Mark(theme == Theme.Night);
            page.Part<Button>("Local").Mark(theme == Theme.Local);
            page.Part<TextBlock>("LocalLabel").Text = theme == Theme.Local ? Path.GetFileName(file) : "本地壁纸";
            page.Part<Button>("Local").ToolTip = theme == Theme.Local
                ? "当前壁纸：" + Path.GetFileName(file) + "。点击更换"
                : "选择本地图片或视频，视频会静音循环播放";
        }

        private void ChooseFile(object sender, RoutedEventArgs e)
        {
            var picker = new OpenFileDialog {
                Title = "选择计时壁纸",
                Filter = "图片和视频|*.jpg;*.jpeg;*.png;*.bmp;*.mp4;*.wmv;*.m4v|图片|*.jpg;*.jpeg;*.png;*.bmp|视频|*.mp4;*.wmv;*.m4v"
            };
            if (picker.ShowDialog(this) != true) return;
            file = picker.FileName;
            SetTheme(Theme.Local);
        }

        private void BeginFocus(object sender, RoutedEventArgs e)
        {
            int min = Number(minutes), sec = Number(seconds);
            if (min < 0 || min > 999 || sec < 0 || sec > 59 || min + sec == 0)
            {
                error.Text = (min + sec == 0) ? "请设置至少 1 秒的时长" : "分钟可填 0–999，秒数可填 0–59";
                var invalid = sec > 59 || sec < 0 || min + sec == 0 ? seconds : minutes;
                invalid.Focus();
                invalid.SelectAll();
                return;
            }
            error.Text = "";
            int duration = min * 60 + sec;
            string target = goal.Text.Trim();
            var screen = Screen.FromHandle(new WindowInteropHelper(this).Handle);
            var timer = new FocusWindow(duration, target, theme, file, screen);
            timer.Closed += delegate {
                Show();
                Activate();
            };
            timer.Show();
            if (!SessionPreference.Write(sessionPreferencePath, duration, target))
                error.Text = "本次计时已开始，但无法保存时长和目标";
            Hide();
        }
    }
}
