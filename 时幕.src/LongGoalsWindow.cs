using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml;
using Calendar = System.Windows.Controls.Calendar;

namespace Liubai
{
    internal sealed class LongGoalsWindow : Window
    {
        private readonly Grid page = App.Load("LongGoals");
        private readonly LongGoalStore store;
        private readonly Calendar calendar;
        private readonly ListBox list;
        private readonly TextBox title;
        private readonly DatePicker startDate, endDate;
        private readonly TextBlock feedback;
        private readonly HashSet<DatePicker> invalidDates = new HashSet<DatePicker>();
        private List<LongGoal> goals = new List<LongGoal>();
        private LongGoal editing;
        private DateTime? filter;
        private bool refreshing;

        public LongGoalsWindow() : this(PreferenceFile.PathFor("goals.xml")) { }

        internal LongGoalsWindow(string path)
        {
            store = new LongGoalStore(path);
            Title = "时幕";
            Icon = App.WindowIcon;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            double scale = Math.Min(1, Math.Min((SystemParameters.WorkArea.Width - 24) / page.Width,
                                                (SystemParameters.WorkArea.Height - 64) / page.Height));
            Content = new Viewbox { Child = page, Width = page.Width * scale, Height = page.Height * scale };
            SizeToContent = SizeToContent.WidthAndHeight;
            calendar = page.Part<Calendar>("Calendar");
            list = page.Part<ListBox>("GoalsList");
            title = page.Part<TextBox>("GoalTitle");
            title.MaxLength = LongGoal.TitleLimit;
            startDate = page.Part<DatePicker>("StartDate");
            endDate = page.Part<DatePicker>("EndDate");
            feedback = page.Part<TextBlock>("Feedback");
            ConfigureCalendar();
            BindDatePicker(startDate);
            BindDatePicker(endDate);

            list.SelectionChanged += delegate {
                if (!refreshing && list.SelectedItem is LongGoal)
                    SetEditor((LongGoal)list.SelectedItem);
            };
            page.Part<Button>("NewGoal").Click += delegate {
                list.SelectedItem = null;
                SetEditor(null);
                title.Focus();
            };
            page.Part<Button>("SaveGoal").Click += delegate { SaveGoal(); };
            page.Part<Button>("DeleteGoal").Click += delegate {
                if (editing != null && MessageBox.Show(this, "删除这个长时目标？", "时幕",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                    SaveChange(editing.Id, null);
            };
            SetEditor(null);
            try { goals = store.Read(); }
            catch (IOException) { ShowFeedback("无法读取长时目标文件。", true); }
            catch (UnauthorizedAccessException) { ShowFeedback("无法访问长时目标文件。", true); }
            catch (XmlException) { ShowFeedback("长时目标文件无法解析。", true); }
            RefreshGoals();
        }

        private void ConfigureCalendar()
        {
            var dayHasGoal = new MultiBinding { Converter = new DayHasGoal() };
            dayHasGoal.Bindings.Add(new Binding("DataContext") { RelativeSource = RelativeSource.Self });
            dayHasGoal.Bindings.Add(new Binding("Tag") { Source = calendar });
            var highlighted = new DataTrigger { Binding = dayHasGoal, Value = true };
            highlighted.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            highlighted.Setters.Add(new Setter(Control.ForegroundProperty,
                new SolidColorBrush(Color.FromRgb(23, 107, 84))));
            highlighted.Setters.Add(new Setter(Control.BackgroundProperty,
                new SolidColorBrush(Color.FromRgb(220, 242, 231))));
            highlighted.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, "这一天有长时目标"));
            var dayStyle = new Style(typeof(CalendarDayButton), (Style)page.Resources["CalendarDate"]);
            dayStyle.Triggers.Add(highlighted);
            calendar.CalendarDayButtonStyle = dayStyle;

            calendar.SelectedDatesChanged += delegate {
                filter = calendar.SelectedDate;
                if (filter.HasValue && editing == null && String.IsNullOrWhiteSpace(title.Text))
                {
                    startDate.SelectedDate = filter;
                    endDate.SelectedDate = filter;
                }
                RefreshList();
            };
            page.Part<Button>("Today").Click += delegate {
                calendar.DisplayDate = DateTime.Today;
                calendar.SelectedDate = DateTime.Today;
            };
            page.Part<Button>("ShowAll").Click += delegate { calendar.SelectedDate = null; };
            BindCalendarZoom();
        }

        private void BindCalendarZoom()
        {
            var compact = page.Part<Viewbox>("CompactCalendar");
            var expanded = page.Part<Viewbox>("ExpandedCalendar");
            var overlay = page.Part<Grid>("CalendarOverlay");
            var body = page.Part<Grid>("GoalsBody");
            var expand = page.Part<Button>("ExpandCalendar");

            expand.Click += delegate {
                compact.Child = null;
                expanded.Child = calendar;
                overlay.Visibility = Visibility.Visible;
                body.IsEnabled = false;
                overlay.Focus();
            };

            Action restore = delegate {
                expanded.Child = null;
                compact.Child = calendar;
                overlay.Visibility = Visibility.Collapsed;
                body.IsEnabled = true;
                expand.Focus();
            };
            overlay.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ChangedButton != MouseButton.Left) return;
                var source = e.OriginalSource as DependencyObject;
                if (source == calendar || (source != null && calendar.IsAncestorOf(source))) return;
                e.Handled = true;
                restore();
            };
            overlay.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                restore();
            };
        }

        private void BindDatePicker(DatePicker picker)
        {
            picker.GotKeyboardFocus += delegate { invalidDates.Remove(picker); };
            picker.SelectedDateChanged += delegate { invalidDates.Remove(picker); };
            picker.DateValidationError += delegate(object sender, DatePickerDateValidationErrorEventArgs e) {
                e.ThrowException = false;
                invalidDates.Add(picker);
                ShowFeedback("日期格式无效，请重新输入或从日历选择。", true);
            };
        }

        private void RefreshGoals()
        {
            calendar.Tag = goals;
            RefreshList();
        }

        private void RefreshList()
        {
            var visible = filter.HasValue
                ? goals.Where(item => item.Includes(filter.Value)).ToList()
                : goals;
            refreshing = true;
            try
            {
                list.ItemsSource = visible;
                list.SelectedItem = editing == null ? null : visible.FirstOrDefault(item => item.Id == editing.Id);
            }
            finally { refreshing = false; }
            page.Part<TextBlock>("ListHeading").Text = filter.HasValue
                ? filter.Value.ToString("M月d日") + "的目标"
                : "全部目标";
            page.Part<TextBlock>("CalendarSummary").Text = filter.HasValue
                ? filter.Value.ToString("yyyy年M月d日") + " · " + visible.Count + " 个目标"
                : "共 " + goals.Count + " 个目标";
            var empty = page.Part<TextBlock>("Empty");
            empty.Text = filter.HasValue ? "这一天没有长时目标" : "暂无长时目标";
            empty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            page.Part<Button>("ShowAll").IsEnabled = filter.HasValue;
        }

        private void SetEditor(LongGoal item)
        {
            editing = item;
            title.Text = item == null ? "" : item.Title;
            DateTime day = filter ?? DateTime.Today;
            startDate.SelectedDate = item == null ? day : item.Start;
            endDate.SelectedDate = item == null ? day : item.End;
            invalidDates.Clear();
            page.Part<TextBlock>("EditorHeading").Text = item == null ? "新建目标" : "编辑目标";
            page.Part<Button>("DeleteGoal").IsEnabled = item != null;
            ShowFeedback("", false);
        }

        private void SaveGoal()
        {
            string name = title.Text.Trim();
            if (name.Length == 0)
            {
                ShowFeedback("请填写目标名称。", true);
                title.Focus();
                return;
            }
            if (invalidDates.Count != 0 || !startDate.SelectedDate.HasValue || !endDate.SelectedDate.HasValue)
            {
                ShowFeedback("请填写有效的开始日期和结束日期。", true);
                return;
            }
            DateTime start = startDate.SelectedDate.Value.Date;
            DateTime end = endDate.SelectedDate.Value.Date;
            if (end < start)
            {
                ShowFeedback("结束日期不能早于开始日期。", true);
                endDate.Focus();
                return;
            }
            Guid id = editing == null ? Guid.NewGuid() : editing.Id;
            SaveChange(id, new LongGoal(id, name, start, end));
        }

        private void SaveChange(Guid id, LongGoal replacement)
        {
            try { goals = store.Update(id, replacement); }
            catch (IOException) { ShowFeedback("未能保存长时目标，请重试。", true); return; }
            catch (UnauthorizedAccessException) { ShowFeedback("没有保存长时目标的权限。", true); return; }
            catch (XmlException) { ShowFeedback("长时目标文件无法解析，暂时不能保存。", true); return; }
            catch (ArgumentException) { ShowFeedback("目标名称含有无法保存的字符。", true); return; }
            if (replacement != null)
            {
                calendar.DisplayDate = replacement.Start;
                if (filter.HasValue && !replacement.Includes(filter.Value))
                    calendar.SelectedDate = null;
            }
            SetEditor(replacement);
            RefreshGoals();
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            ShowFeedback(replacement == null ? "已删除目标。" : "已保存目标。", false);
        }

        private void ShowFeedback(string message, bool error)
        {
            feedback.Text = message;
            feedback.Foreground = new SolidColorBrush(error
                ? Color.FromRgb(155, 63, 53) : Color.FromRgb(23, 107, 84));
        }

        private sealed class DayHasGoal : IMultiValueConverter
        {
            public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            {
                var allGoals = values[1] as List<LongGoal>;
                return values[0] is DateTime && allGoals != null && allGoals.Any(item => item.Includes((DateTime)values[0]));
            }

            public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            {
                throw new NotSupportedException();
            }
        }
    }
}
