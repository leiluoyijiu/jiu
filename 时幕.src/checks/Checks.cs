using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;

namespace Liubai
{
    internal static class Checks
    {
        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                var application = new Application {ShutdownMode = ShutdownMode.OnExplicitShutdown};
                if (args.Length == 1 && args[0] == "--windows")
                    TestWindows(application);
                else
                {
                    TestCountdown();
                    TestViews();
                    TestWallpaperPreference();
                    TestLongGoals();
                    if (File.Exists("checks/sample.mp4")) TestVideo();
                }
                Console.WriteLine("PASS");
                return 0;
            }
            catch (Exception error)
            {
                Console.WriteLine(error.ToString());
                return 1;
            }
        }

        private static void TestVideo()
        {
            var test = new FocusWindow(60, "视频", Theme.Local, Path.GetFullPath("checks/sample.mp4"), null);
            var grid = (Grid)test.Content;
            var movie = grid.Part<MediaElement>("Movie");
            // 在没有可见窗口的测试里允许 WPF 启动解码。
            movie.UnloadedBehavior = MediaState.Manual;
            int loops = 0;
            string error = null;
            var loop = new DispatcherFrame();
            var timeout = new DispatcherTimer {Interval = TimeSpan.FromSeconds(8)};
            timeout.Tick += delegate { loop.Continue = false; };
            movie.MediaFailed += delegate(object sender, ExceptionRoutedEventArgs e) {
                error = e.ErrorException.Message;
                loop.Continue = false;
            };
            movie.MediaOpened += delegate {
                Console.WriteLine("Video {0}x{1}", movie.NaturalVideoWidth, movie.NaturalVideoHeight);
            };
            movie.MediaEnded += delegate {
                if (++loops == 2) loop.Continue = false;
            };
            Verify(movie.IsMuted && movie.Volume == 0, "muted");
            movie.Play();
            timeout.Start();
            Dispatcher.PushFrame(loop);
            timeout.Stop();
            movie.Close();
            Verify(error == null && loops == 2, "play/loop video: " + error + " ended=" + loops);
            Console.WriteLine("Two silent playback cycles passed");
        }

        private static void Verify(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void TestCountdown()
        {
            var timer = new Countdown(60, TimeSpan.Zero);
            Verify(timer.SecondsLeft(TimeSpan.Zero) == 60, "start");
            Verify(timer.SecondsLeft(TimeSpan.FromMilliseconds(999)) == 60, "round up");
            Verify(timer.SecondsLeft(TimeSpan.FromMilliseconds(2700)) == 58, "skip frames");
            Verify(timer.RemainingAt(TimeSpan.FromMilliseconds(2700)) == TimeSpan.FromMilliseconds(57300),
                   "progress uses fractional seconds");
            timer.TogglePause(TimeSpan.FromMilliseconds(2700));
            Verify(timer.SecondsLeft(TimeSpan.FromMinutes(1)) == 58, "pause");
            timer.TogglePause(TimeSpan.FromSeconds(100));
            Verify(timer.SecondsLeft(TimeSpan.FromMilliseconds(157299)) == 1, "resume fraction");
            Verify(timer.SecondsLeft(TimeSpan.FromMilliseconds(157300)) == 0 && timer.Finished, "finish");
            Verify(timer.SecondsLeft(TimeSpan.FromHours(4)) == 0, "stay stopped");
            timer.Restart(TimeSpan.FromHours(4));
            Verify(!timer.Finished && timer.SecondsLeft(TimeSpan.FromHours(4)) == 60, "restart");
            Verify(Countdown.Format(3599, false) == "59:59", "minutes display");
            Verify(Countdown.Format(3600, true) == "01:00:00", "one hour");
            Verify(Countdown.Format(59999, true) == "16:39:59", "maximum");
            Console.WriteLine("Countdown clock passed");
        }

        private static void Click(Button button)
        {
            button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }

        private static void MouseDown(UIElement element, MouseButton button)
        {
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, button) {
                RoutedEvent = Mouse.PreviewMouseDownEvent
            });
        }

        private static void TestControlClicks(Grid page)
        {
            var controls = page.Part<Viewbox>("Controls");
            Verify(controls.Visibility == Visibility.Visible, "controls initially visible");
            MouseDown(page.Part<Button>("Toggle"), MouseButton.Left);
            Verify(controls.Visibility == Visibility.Visible, "control clicks do not hide");
            MouseDown(page, MouseButton.Left);
            Verify(controls.Visibility == Visibility.Hidden, "background click hides controls");
            MouseDown(page, MouseButton.Right);
            Verify(controls.Visibility == Visibility.Hidden, "right click does not show controls");
            MouseDown(page, MouseButton.Left);
            Verify(controls.Visibility == Visibility.Visible, "background click shows controls");
        }

        private static RenderTargetBitmap Render(FrameworkElement view, int width, int height)
        {
            view.Measure(new Size(width, height));
            view.Arrange(new Rect(0, 0, width, height));
            view.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            return bitmap;
        }

        private static void Save(FrameworkElement view, int width, int height, string name)
        {
            var bitmap = Render(view, width, height);
            var image = new PngBitmapEncoder();
            image.Frames.Add(BitmapFrame.Create(bitmap));
            using (var output = File.Create(Path.Combine("checks", name + ".png"))) image.Save(output);
        }

        private static Grid SettingsPage(SetupWindow window)
        {
            return (Grid)((Viewbox)window.Content).Child;
        }

        private static void TestViews()
        {
            string testPath = Path.GetFullPath(Path.Combine("checks", Guid.NewGuid().ToString("N")));
            var setup = new SetupWindow(testPath + ".wallpaper", testPath + ".session");
            Grid s = SettingsPage(setup);
            Save(s, 520, 584, "setup");
            Click((Button)s.Part<Panel>("Durations").Children[3]);
            Verify(s.Part<TextBox>("Minutes").Text == "45", "duration shortcut");
            Click((Button)s.Part<Panel>("Goals").Children[1]);
            Verify(s.Part<TextBox>("Goal").Text == "学习", "goal shortcut");
            s.Part<TextBox>("Minutes").Text = "999";
            s.Part<TextBox>("Seconds").Text = "99";
            Click(s.Part<Button>("Start"));
            Verify(s.Part<TextBlock>("Error").Text.Length > 0, "reject invalid seconds");
            Save(s, 520, 584, "custom");
            s.Part<TextBox>("Minutes").Text = "0";
            s.Part<TextBox>("Seconds").Text = "0";
            Click(s.Part<Button>("Start"));
            Verify(s.Part<TextBlock>("Error").Text.Length > 0, "reject zero");
            var focus = new FocusWindow(1500, "读完《小王子》第三章", Theme.White, null, null);
            var f = (Grid)focus.Content;
            Save(f, 1280, 720, "focus");
            TestControlClicks(f);
            f.Part<Viewbox>("Controls").Visibility = Visibility.Hidden;
            Save(f, 1280, 720, "focus");
            var night = new FocusWindow(3600, "为明天的展示做好准备", Theme.Night, null, null);
            Grid n = (Grid)night.Content;
            Click(n.Part<Button>("Toggle"));
            Save(n, 1024, 640, "night");
            Verify(n.Part<TextBlock>("Status").Text == "已暂停", "pause label");
            var photo = new FocusWindow(600, "图片", Theme.Local, Path.GetFullPath("checks/setup.png"), null);
            Grid p = (Grid)photo.Content;
            Verify(p.Part<Image>("Photo").Source != null, "load picture");
            CheckWallpaperBrightness(p);
            var missing = new FocusWindow(20, "", Theme.Local, "missing.mp4", null);
            Verify(((Grid)missing.Content).Part<TextBlock>("Notice").Text.Length > 0, "wallpaper fallback");
            Console.WriteLine("View loading, input and wallpaper checks passed");
        }

        private static void CheckWallpaperBrightness(Grid page)
        {
            // 用全白壁纸确认倒计时附近和远处都保留原图亮度。
            page.Part<Image>("Photo").Source = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32,
                null, new byte[] {255, 255, 255, 0}, 4);
            var bitmap = Render(page, 1280, 720);
            byte[] pixel = new byte[4];
            foreach (int x in new[] { 960, 320 })
            {
                bitmap.CopyPixels(new Int32Rect(x, 173, 1, 1), pixel, 4, 0);
                Verify(pixel[0] == 255 && pixel[1] == 255 && pixel[2] == 255, "wallpaper displays at original brightness");
            }
        }

        private static void TestWindows(Application app)
        {
            string testPath = Path.GetFullPath(Path.Combine("checks", Guid.NewGuid().ToString("N")));
            string wallpaperPath = testPath + ".wallpaper";
            string sessionPath = testPath + ".session";
            var setup = new SetupWindow(wallpaperPath, sessionPath);
            Grid settings = SettingsPage(setup);
            int stage = 0;
            var steps = new DispatcherTimer {Interval = TimeSpan.FromMilliseconds(550)};
            FocusWindow focus = null;
            Grid page = null;
            double pausedProgress = 0;
            steps.Tick += delegate {
                switch (stage++)
                {
                    case 0:
                        Verify(setup.IsVisible, "settings open");
                        bool openedGoals = false;
                        setup.Dispatcher.BeginInvoke(new Action(delegate {
                            foreach (Window window in app.Windows)
                            {
                                if (window is LongGoalsWindow && window.IsVisible)
                                {
                                    openedGoals = window.Owner == setup;
                                    var goalsPage = (Grid)((Viewbox)window.Content).Child;
                                    goalsPage.UpdateLayout();
                                    var compactCalendar = goalsPage.Part<Calendar>("Calendar");
                                    var center = compactCalendar.TranslatePoint(
                                        new Point(compactCalendar.ActualWidth / 2, compactCalendar.ActualHeight / 2), goalsPage);
                                    var hit = goalsPage.InputHitTest(center) as DependencyObject;
                                    Verify(hit != null && (hit == compactCalendar || compactCalendar.IsAncestorOf(hit)),
                                           "the compact calendar receives clicks without the zoom button");
                                    window.Close();
                                    return;
                                }
                            }
                            throw new InvalidOperationException("long-term goals window did not open");
                        }), DispatcherPriority.Background);
                        Click(settings.Part<Button>("LongGoals"));
                        Verify(openedGoals && setup.IsVisible, "open long-term goals from settings and return");
                        settings.Part<TextBox>("Minutes").Text = "0";
                        settings.Part<TextBox>("Seconds").Text = "04";
                        settings.Part<TextBox>("Goal").Text = "计时测试";
                        Click(settings.Part<Button>("Start"));
                        foreach (Window w in app.Windows)
                            if (w is FocusWindow) focus = (FocusWindow)w;
                        Verify(focus != null && !setup.IsVisible, "open timer");
                        page = (Grid)focus.Content;
                        break;
                    case 1:
                        Verify(focus.IsVisible, "focus visible");
                        var pixels = PresentationSource.FromVisual(focus).CompositionTarget.TransformToDevice;
                        var bounds = Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(focus).Handle).Bounds;
                        Console.WriteLine("Screen {0} x {1}, focus {2} x {3}", bounds.Width, bounds.Height,
                                          focus.ActualWidth * pixels.M11, focus.ActualHeight * pixels.M22);
                        Verify(Math.Abs(focus.ActualWidth * pixels.M11 - bounds.Width) < 2 &&
                               Math.Abs(focus.ActualHeight * pixels.M22 - bounds.Height) < 2, "full screen");
                        Click(page.Part<Button>("Toggle"));
                        pausedProgress = page.Part<ProgressBar>("RemainingProgress").Value;
                        Verify(pausedProgress > 0 && pausedProgress < 1, "progress decreases");
                        break;
                    case 2:
                        Verify(page.Part<TextBlock>("Status").Text == "已暂停", "pause");
                        Verify(page.Part<ProgressBar>("RemainingProgress").Value == pausedProgress, "paused progress");
                        Click(page.Part<Button>("Toggle"));
                        steps.Interval = TimeSpan.FromMilliseconds(2890);
                        break;
                    case 3:
                        TestControlClicks(page);
                        steps.Interval = TimeSpan.FromMilliseconds(1350);
                        break;
                    case 4:
                        Verify(page.Part<TextBlock>("Status").Text == "专注完成", "finish");
                        Verify(page.Part<ProgressBar>("RemainingProgress").Value == 0, "progress ends at zero");
                        Click(page.Part<Button>("Toggle"));
                        Verify(page.Part<TextBlock>("Digits").Text == "00:04", "repeat");
                        Click(page.Part<Button>("Back"));
                        Verify(setup.IsVisible && settings.Part<TextBox>("Goal").Text == "计时测试", "return");
                        Grid reopened = SettingsPage(new SetupWindow(wallpaperPath, sessionPath));
                        Verify(reopened.Part<TextBox>("Minutes").Text == "00" &&
                               reopened.Part<TextBox>("Seconds").Text == "04" &&
                               reopened.Part<TextBox>("Goal").Text == "计时测试", "restore the previously started session");
                        steps.Stop();
                        app.Shutdown();
                        break;
                }
            };
            steps.Start();
            try { app.Run(setup); }
            finally { File.Delete(sessionPath); }
        }

        private static void TestWallpaperPreference()
        {
            string preferencePath = Path.GetFullPath(Path.Combine("checks", Guid.NewGuid() + ".txt"));
            string sessionPath = preferencePath + ".session";
            string wallpaperFile = Path.GetFullPath("checks/setup.png");
            try
            {
                Verify(WallpaperPreference.Write(preferencePath, Theme.Local, wallpaperFile), "save wallpaper");
                Grid settings = SettingsPage(new SetupWindow(preferencePath, sessionPath));
                Verify((string)settings.Part<Button>("Local").Tag == "selected" &&
                       settings.Part<TextBlock>("LocalLabel").Text == "setup.png", "restore wallpaper at startup");

                Click(settings.Part<Button>("Night"));
                Grid reopened = SettingsPage(new SetupWindow(preferencePath, sessionPath));
                Verify((string)reopened.Part<Button>("Night").Tag == "selected", "remember a different background");

                Verify(WallpaperPreference.Write(preferencePath, Theme.Local, wallpaperFile + ".missing"), "save unavailable path");
                Grid missing = SettingsPage(new SetupWindow(preferencePath, sessionPath));
                Verify((string)missing.Part<Button>("White").Tag == "selected" &&
                       missing.Part<TextBlock>("Error").Text.Length > 0, "missing wallpaper fallback");
                Console.WriteLine("Wallpaper preference checks passed");
            }
            finally { File.Delete(preferencePath); }
        }

        private static void TestLongGoals()
        {
            string path = Path.GetFullPath(Path.Combine("checks", Guid.NewGuid() + ".xml"));
            try
            {
                var window = new LongGoalsWindow(path);
                Grid page = (Grid)((Viewbox)window.Content).Child;
                var title = page.Part<TextBox>("GoalTitle");
                var start = page.Part<DatePicker>("StartDate");
                var end = page.Part<DatePicker>("EndDate");
                var calendar = page.Part<Calendar>("Calendar");
                var list = page.Part<ListBox>("GoalsList");
                var save = page.Part<Button>("SaveGoal");
                var store = new LongGoalStore(path);
                DateTime january = new DateTime(2027, 1, 1);
                DateTime february = new DateTime(2027, 2, 28);
                DateTime march = february.AddDays(1);

                title.Text = "学习 C 语言";
                start.SelectedDate = january;
                end.SelectedDate = january.AddDays(-1);
                Click(save);
                Verify(store.Read().Count == 0, "reject reversed date range");
                end.SelectedDate = february;
                Click(save);
                var first = store.Read().Single();
                Verify(first.Title == "学习 C 语言" && first.Start == january && first.End == february, "save cross-month goal");

                Click(page.Part<Button>("NewGoal"));
                title.Text = "完成练习项目";
                start.SelectedDate = new DateTime(2027, 2, 15);
                end.SelectedDate = march;
                Click(save);
                Verify(store.Read().Count == 2, "keep multiple goals");

                Click(page.Part<Button>("ExpandCalendar"));
                var overlay = page.Part<Grid>("CalendarOverlay");
                var expanded = page.Part<Viewbox>("ExpandedCalendar");
                Verify(overlay.Visibility == Visibility.Visible && expanded.Child == calendar, "open enlarged calendar");
                MouseDown(calendar, MouseButton.Left);
                Verify(overlay.Visibility == Visibility.Visible, "calendar clicks keep it enlarged");
                calendar.SelectedDate = february;
                Verify(list.Items.Count == 2, "both goals include February 28");
                Save(page, 800, 588, "calendar-expanded");
                MouseDown(overlay, MouseButton.Left);
                Verify(overlay.Visibility == Visibility.Collapsed &&
                       page.Part<Viewbox>("CompactCalendar").Child == calendar &&
                       calendar.SelectedDate == february, "outside click restores calendar and preserves selected date");
                calendar.SelectedDate = march;
                Verify(list.Items.Count == 1, "filter by selected day");
                calendar.SelectedDate = january;
                Verify(list.Items.Count == 1, "include first day of the range");
                Click(page.Part<Button>("ShowAll"));
                Verify(list.Items.Count == 2, "show all goals");

                list.SelectedIndex = 0;
                Verify(title.Text == "学习 C 语言", "fill form for selected goal");
                title.Text = "学习 C 语言基础";
                Click(save);
                var reopened = new LongGoalsWindow(path);
                Grid restoredPage = (Grid)((Viewbox)reopened.Content).Child;
                var restoredList = restoredPage.Part<ListBox>("GoalsList");
                Verify(restoredList.Items.Count == 2 && ((LongGoal)restoredList.Items[0]).Title == "学习 C 语言基础",
                    "restore goals and saved edits in a new window");
                restoredList.SelectedIndex = 0;
                restoredPage.Part<Calendar>("Calendar").DisplayDate = new DateTime(2027, 2, 1);
                Save(restoredPage, 800, 588, "long-goals");

                store.Update(first.Id, null);
                Verify(store.Read().Single().Title == "完成练习项目", "delete only the selected goal");
                Console.WriteLine("Long-term goal storage, editing and calendar filter checks passed");
            }
            finally { File.Delete(path); }
        }
    }
}
