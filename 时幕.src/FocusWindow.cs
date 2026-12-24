using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;
using ShapePath = System.Windows.Shapes.Path;

namespace Liubai
{
    internal sealed class FocusWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);

        [DllImport("kernel32.dll")]
        private static extern uint SetThreadExecutionState(uint flags);

        private readonly Grid page = App.Load("Focus");
        private readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Countdown countdown;
        private readonly int duration;
        private readonly bool showHours;
        private readonly TextBlock digits, status, notice;
        private readonly ProgressBar progress;
        private readonly Run leadingDigits = new Run();
        private readonly Run secondsDigits = new Run();
        private readonly SolidColorBrush secondsBrush;
        private readonly Viewbox controls;
        private readonly MediaElement movie;
        private readonly Button toggle;
        private TimeSpan wallpaperNoticeUntil;
        private int last = -1;
        private bool playingVideo, keepingAwake;

        public FocusWindow(int duration, string goal, Theme theme, string file, Screen screen)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Title = "时幕";
            Icon = App.WindowIcon;
            Content = page;
            Background = theme == Theme.White ? Brushes.White : Brushes.Black;
            this.duration = duration;
            countdown = new Countdown(duration, TimeSpan.Zero);
            showHours = duration >= 3600;
            digits = page.Part<TextBlock>("Digits");
            progress = page.Part<ProgressBar>("RemainingProgress");
            secondsBrush = new SolidColorBrush(theme == Theme.White
                ? Color.FromRgb(25, 113, 93) : Color.FromRgb(165, 234, 211));
            secondsDigits.Foreground = secondsBrush;
            digits.Inlines.Add(leadingDigits);
            digits.Inlines.Add(secondsDigits);
            status = page.Part<TextBlock>("Status");
            notice = page.Part<TextBlock>("Notice");
            controls = page.Part<Viewbox>("Controls");
            movie = page.Part<MediaElement>("Movie");
            page.Part<TextBlock>("Target").Text = goal;
            if (showHours) digits.FontSize = 116;
            if (theme != Theme.White)
            {
                page.Background = new SolidColorBrush(Color.FromRgb(19, 30, 31));
                TextElement.SetForeground(page, Brushes.White);
                status.Foreground = new SolidColorBrush(Color.FromRgb(166, 230, 203));
                progress.Background = new SolidColorBrush(Color.FromArgb(63, 225, 249, 240));
                progress.Foreground = new LinearGradientBrush(Color.FromRgb(116, 225, 198),
                                                              Color.FromRgb(234, 221, 170), 0);
            }
            PaintTime();
            if (theme == Theme.Local) LoadWallpaper(file);

            toggle = page.Part<Button>("Toggle");
            toggle.Click += delegate { Toggle(); };
            page.Part<Button>("Back").Click += delegate { Close(); };
            page.Part<Button>("Minimize").Click += delegate { WindowState = WindowState.Minimized; };
            PreviewKeyDown += HandleKey;
            page.PreviewMouseDown += HandleMouseDown;
            SourceInitialized += delegate {
                var bounds = screen.Bounds;
                SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, bounds.X, bounds.Y,
                             bounds.Width, bounds.Height, 0x0004);
            };
            Loaded += delegate {
                clock.Start();
                tick.Start();
                SyncDisplay();
                Activate();
            };
            StateChanged += delegate { SyncDisplay(); };
            tick.Tick += delegate {
                PaintTime();
                if (notice.Text.Length > 0 && clock.Elapsed >= wallpaperNoticeUntil) notice.Text = "";
            };
            Closed += delegate {
                tick.Stop();
                if (keepingAwake) SetThreadExecutionState(0x80000000);
                if (playingVideo) movie.Close();
            };
        }

        private void LoadWallpaper(string file)
        {
            page.Part<Grid>("Wallpaper").Visibility = Visibility.Visible;
            try
            {
                if (!File.Exists(file)) { WallpaperError(); return; }
                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension == ".mp4" || extension == ".wmv" || extension == ".m4v")
                {
                    movie.MediaFailed += delegate { WallpaperError(); };
                    movie.MediaEnded += delegate {
                        movie.Position = TimeSpan.Zero;
                        if (playingVideo && !countdown.Paused && !countdown.Finished &&
                            WindowState != WindowState.Minimized) movie.Play();
                    };
                    movie.Source = new Uri(file, UriKind.Absolute);
                    playingVideo = true;
                }
                else
                {
                    var image = new BitmapImage();
                    using (var input = File.OpenRead(file))
                    {
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = input;
                        image.EndInit();
                    }
                    image.Freeze();
                    page.Part<Image>("Photo").Source = image;
                }
            }
            catch (Exception) { WallpaperError(); }
        }

        private void WallpaperError()
        {
            playingVideo = false;
            page.Part<Grid>("Wallpaper").Visibility = Visibility.Collapsed;
            movie.Close();
            notice.Text = "壁纸无法打开，已改用夜色背景。计时继续。";
            wallpaperNoticeUntil = clock.Elapsed + TimeSpan.FromSeconds(6);
        }

        private void SyncDisplay()
        {
            bool active = !countdown.Paused && !countdown.Finished && WindowState != WindowState.Minimized;
            if (active != keepingAwake)
            {
                // 仅在计时画面可见且正在计时时，防止屏幕自动熄灭。
                SetThreadExecutionState(active ? 0x80000002u : 0x80000000u);
                keepingAwake = active;
            }
            if (playingVideo)
            {
                if (active) movie.Play();
                else movie.Pause();
            }
        }

        private void HandleMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            var source = e.OriginalSource as DependencyObject;
            if (source == controls || (source != null && controls.IsAncestorOf(source))) return;
            controls.Visibility = controls.Visibility == Visibility.Visible ? Visibility.Hidden : Visibility.Visible;
        }

        private void HandleKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == Key.Space)
            {
                e.Handled = true;
                if (!e.IsRepeat) Toggle();
            }
        }

        private void Toggle()
        {
            if (countdown.Finished)
                countdown.Restart(clock.Elapsed);
            else
                countdown.TogglePause(clock.Elapsed);
            PaintTime();
            UpdateControls();
        }

        private void UpdateControls()
        {
            status.Text = countdown.Finished ? "专注完成" : countdown.Paused ? "已暂停" : "";
            page.Part<TextBlock>("ToggleLabel").Text = countdown.Finished ? "再来一次" : countdown.Paused ? "继续" : "暂停";
            toggle.ToolTip = countdown.Finished ? "空格键重新计时" : "空格键暂停或继续";
            page.Part<ShapePath>("ToggleIcon").Data = Geometry.Parse(countdown.Paused || countdown.Finished
                ? "M2,1 Q2,0 3.5,1 L14,7 Q16,8 14,9 L3.5,15 Q2,16 2,15 Z"
                : "M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z");
            SyncDisplay();
        }

        private void PaintTime()
        {
            double seconds = countdown.RemainingAt(clock.Elapsed).TotalSeconds;
            progress.Value = seconds / duration;
            int value = (int)Math.Ceiling(seconds);
            if (last == value) return;
            bool animate = last >= 0 && IsVisible && WindowState != WindowState.Minimized &&
                           SystemParameters.ClientAreaAnimation;
            last = value;
            string formatted = Countdown.Format(value, showHours);
            leadingDigits.Text = formatted.Substring(0, formatted.Length - 2);
            secondsDigits.Text = formatted.Substring(formatted.Length - 2);
            if (animate)
                secondsBrush.BeginAnimation(Brush.OpacityProperty,
                    new DoubleAnimation(0.72, 1, TimeSpan.FromMilliseconds(170)) { FillBehavior = FillBehavior.Stop });
            Title = formatted + " · 时幕";
            if (!countdown.Finished) return;
            UpdateControls();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        }
    }
}
