using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using KhmerDateTimeTray.Core;
using KhmerDateTimeTray.Services;
using Microsoft.Win32;

namespace KhmerDateTimeTray;

public partial class MainWindow : Window
{
    private enum CalendarViewMode
    {
        Days,
        Years,
        Months
    }

    private readonly record struct CalendarCell(Button Button, TextBlock Label, Ellipse SilDot);

    private const int OpenDelayMs = 90;
    private const int OpenAnimMs = 150;
    private const int HideDebounceMs = 300;
    private const int IdleTrimDelaySeconds = 15;

    private static readonly CubicEase EaseOut = CreateFrozenEase();

    private readonly DispatcherTimer _clockTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _openDelayTimer;
    private readonly DispatcherTimer _trimTimer;
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly CalendarCell[] _dayCells = new CalendarCell[42];
    private readonly Button[] _pickerCells = new Button[12];
    private readonly UserSettings _settings;

    private NativeTrayIcon? _trayIcon;
    private DateOnly _selectedDate = DateOnly.FromDateTime(DateTime.Now);
    private DateOnly _viewMonth;
    private CalendarViewMode _calendarMode = CalendarViewMode.Days;
    private int _yearPageStart;
    private bool _isEditingTemplate;
    private bool _isPinned;
    private bool _allowClose;
    private bool _isInitializing = true;
    private bool? _lastIsDark;
    private DateTime _lastHiddenUtc = DateTime.MinValue;
    private IntPtr _hwnd;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsService.Load();
        _viewMonth = new DateOnly(_selectedDate.Year, _selectedDate.Month, 1);
        _yearPageStart = (_selectedDate.Year / 12) * 12;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateClock();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _toastTimer.Tick += (_, _) =>
        {
            ToastText.Opacity = 0;
            _toastTimer.Stop();
        };

        _openDelayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(OpenDelayMs) };
        _openDelayTimer.Tick += (_, _) =>
        {
            _openDelayTimer.Stop();
            ShowFlyoutNow();
        };

        _trimTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(IdleTrimDelaySeconds) };
        _trimTimer.Tick += (_, _) =>
        {
            _trimTimer.Stop();
            if (!IsVisible)
                NativeWindowHelper.TrimWorkingSet();
        };

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            SettingsService.Save(_settings);
        };

        Deactivated += (_, _) =>
        {
            if (!_isPinned && IsVisible)
            {
                _lastHiddenUtc = DateTime.UtcNow;
                HideFlyout();
            }
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_isEditingTemplate)
                {
                    SetTemplateEditorVisible(false);
                    e.Handled = true;
                }
                else if (_calendarMode == CalendarViewMode.Months)
                {
                    _calendarMode = CalendarViewMode.Years;
                    RenderCalendar();
                    e.Handled = true;
                }
                else if (_calendarMode == CalendarViewMode.Years)
                {
                    _calendarMode = CalendarViewMode.Days;
                    RenderCalendar();
                    e.Handled = true;
                }
                else if (!_isPinned)
                {
                    HideFlyout();
                    e.Handled = true;
                }
            }
        };

        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.Invoke(() => ApplySystemTheme(force: false));

        BuildReusableCalendarGrids();

        // Restore saved preferences
        BtnDigits.Content = _settings.UseKhmerDigits ? "០-៩" : "0-9";
        TemplateTextBox.Text = _settings.CustomTemplate;
        ChkAutostart.IsChecked = AutostartService.IsEnabled();
        _isInitializing = false;

        UpdateClock();
        UpdateFormatButtons();
        RenderDateCard();
        RenderCalendar();
    }

    private static CubicEase CreateFrozenEase()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        ease.Freeze();
        return ease;
    }

    public void InitializeTrayAndHotkeys(Action onQuit)
    {
        var helper = new WindowInteropHelper(this);
        _hwnd = helper.EnsureHandle();

        if (HwndSource.FromHwnd(_hwnd) is { } source)
            source.AddHook(WndProc);

        NativeWindowHelper.RegisterCopyHotkey(_hwnd);
        _trayIcon = new NativeTrayIcon(
            _hwnd,
            onToggle: ToggleFlyout,
            onCopyToday: CopyTodayToClipboard,
            onQuit: onQuit);

        ApplySystemTheme(force: true);
    }

    public void ToggleFlyout()
    {
        if ((DateTime.UtcNow - _lastHiddenUtc).TotalMilliseconds < HideDebounceMs)
            return;

        if (_openDelayTimer.IsEnabled)
        {
            _openDelayTimer.Stop();
            return;
        }

        if (IsVisible)
        {
            HideFlyout();
            return;
        }

        _trimTimer.Stop();
        _openDelayTimer.Start();
    }

    private void ShowFlyoutNow()
    {
        ApplySystemTheme(force: false);
        UpdateClock();
        PositionBottomRight();

        RootBorder.BeginAnimation(OpacityProperty, null);
        RootTranslate.BeginAnimation(TranslateTransform.YProperty, null);
        RootBorder.Opacity = 0;
        RootTranslate.Y = 10;

        Show();
        Activate();
        _clockTimer.Start();

        var duration = new Duration(TimeSpan.FromMilliseconds(OpenAnimMs));
        RootBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = EaseOut });
        RootTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, duration) { EasingFunction = EaseOut });
    }

    private void HideFlyout()
    {
        FlushPendingSave();
        _openDelayTimer.Stop();
        _clockTimer.Stop();
        Hide();

        if (_isEditingTemplate)
            SetTemplateEditorVisible(false);

        if (_calendarMode != CalendarViewMode.Days)
        {
            _calendarMode = CalendarViewMode.Days;
            RenderCalendar();
        }

        _trimTimer.Stop();
        _trimTimer.Start();
    }

    private void FlushPendingSave()
    {
        if (_saveDebounceTimer.IsEnabled)
        {
            _saveDebounceTimer.Stop();
            SettingsService.Save(_settings);
        }
    }

    public void CopyTodayToClipboard() => CopyDate(DateOnly.FromDateTime(DateTime.Now));

    public void ForceClose()
    {
        _allowClose = true;
        FlushPendingSave();
        _openDelayTimer.Stop();
        _clockTimer.Stop();
        _toastTimer.Stop();
        _trimTimer.Stop();
        _trayIcon?.Dispose();
        if (_hwnd != IntPtr.Zero)
            NativeWindowHelper.UnregisterCopyHotkey(_hwnd);
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideFlyout();
        }
        base.OnClosing(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_trayIcon is not null && _trayIcon.HandleWindowMessage(msg, lParam))
        {
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == NativeWindowHelper.WmHotkey && wParam.ToInt32() == NativeWindowHelper.CopyHotkeyId)
        {
            CopyTodayToClipboard();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void BuildReusableCalendarGrids()
    {
        var pillStyle = (Style)Resources["PillButton"];

        for (int i = 0; i < 42; i++)
        {
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var label = new TextBlock
            {
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var dot = new Ellipse
            {
                Width = 4,
                Height = 4,
                Margin = new Thickness(0, 2, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Hidden
            };

            stack.Children.Add(label);
            stack.Children.Add(dot);

            var btn = new Button
            {
                Content = stack,
                Margin = new Thickness(1),
                Padding = new Thickness(0, 3, 0, 3),
                Style = pillStyle,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };

            btn.Click += CalendarDay_Click;
            CalGrid.Children.Add(btn);
            _dayCells[i] = new CalendarCell(btn, label, dot);
        }

        for (int i = 0; i < 12; i++)
        {
            var btn = new Button
            {
                Margin = new Thickness(3),
                Padding = new Thickness(6, 10, 6, 10),
                FontSize = 12.5,
                Style = pillStyle,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };

            btn.Click += PickerCell_Click;
            PickerGrid.Children.Add(btn);
            _pickerCells[i] = btn;
        }
    }

    private void SetTemplateEditorVisible(bool visible)
    {
        _isEditingTemplate = visible;
        TemplateEditorPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        CalendarPanel.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;

        if (visible)
        {
            if (_settings.ActiveFormat != CopyFormat.Custom)
            {
                _settings.ActiveFormat = CopyFormat.Custom;
                SettingsService.Save(_settings);
                UpdateFormatButtons();
                RenderDateCard();
            }
            TemplateTextBox.Focus();
            TemplateTextBox.CaretIndex = TemplateTextBox.Text.Length;
        }
        else
        {
            FlushPendingSave();
        }

        UpdateTemplateBtnVisual();
    }

    private void CalendarDay_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: DateOnly date })
        {
            _selectedDate = date;
            RenderDateCard();
            RenderCalendar();
        }
    }

    private void PickerCell_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: int value }) return;

        if (_calendarMode == CalendarViewMode.Years)
        {
            _viewMonth = new DateOnly(value, _viewMonth.Month, 1);
            _calendarMode = CalendarViewMode.Months;
            RenderCalendar();
        }
        else if (_calendarMode == CalendarViewMode.Months)
        {
            _viewMonth = new DateOnly(_viewMonth.Year, value, 1);
            _calendarMode = CalendarViewMode.Days;
            RenderCalendar();
        }
    }

    private void CalTitle_Click(object sender, RoutedEventArgs e)
    {
        if (_calendarMode is CalendarViewMode.Days or CalendarViewMode.Months)
        {
            _yearPageStart = (_viewMonth.Year / 12) * 12;
            _calendarMode = CalendarViewMode.Years;
        }
        else
        {
            _calendarMode = CalendarViewMode.Days;
        }

        RenderCalendar();
    }

    private void PositionBottomRight()
    {
        Rect workArea = SystemParameters.WorkArea;
        const double margin = 12;
        double w = ActualWidth > 0 ? ActualWidth : Width;
        double h = ActualHeight > 0 ? ActualHeight : Height;

        Left = workArea.Right - w - margin;
        Top = workArea.Bottom - h - margin;
    }

    private static SolidColorBrush FrozenBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private void ApplySystemTheme(bool force)
    {
        bool isDark = !NativeWindowHelper.IsWindowsLightTheme();
        if (!force && _lastIsDark == isDark) return;
        _lastIsDark = isDark;

        var res = Application.Current.Resources;

        if (isDark)
        {
            res["TextBrush"] = FrozenBrush(0xFF, 0xF3, 0xF4, 0xF6);
            res["MutedBrush"] = FrozenBrush(0xFF, 0xA1, 0xA8, 0xB5);
            res["SurfaceBrush"] = FrozenBrush(0x18, 0xFF, 0xFF, 0xFF);
            res["SurfaceHoverBrush"] = FrozenBrush(0x28, 0xFF, 0xFF, 0xFF);
            res["InputBgBrush"] = FrozenBrush(0x38, 0x00, 0x00, 0x00);
            res["BorderBrushTheme"] = FrozenBrush(0x26, 0xFF, 0xFF, 0xFF);
            res["AccentBrush"] = FrozenBrush(0xFF, 0x60, 0xA5, 0xFA);
            res["AccentTextBrush"] = FrozenBrush(0xFF, 0x0B, 0x12, 0x20);
            res["EventBgBrush"] = FrozenBrush(0x2E, 0x60, 0xA5, 0xFA);
            res["GoldBrush"] = FrozenBrush(0xFF, 0xFB, 0xBF, 0x24);
            res["GoldBgBrush"] = FrozenBrush(0x33, 0xFB, 0xBF, 0x24);
        }
        else
        {
            res["TextBrush"] = FrozenBrush(0xFF, 0x11, 0x18, 0x27);
            res["MutedBrush"] = FrozenBrush(0xFF, 0x4B, 0x55, 0x63);
            res["SurfaceBrush"] = FrozenBrush(0x8C, 0xFF, 0xFF, 0xFF);
            res["SurfaceHoverBrush"] = FrozenBrush(0xC8, 0xFF, 0xFF, 0xFF);
            res["InputBgBrush"] = FrozenBrush(0xD9, 0xFF, 0xFF, 0xFF);
            res["BorderBrushTheme"] = FrozenBrush(0x22, 0x0F, 0x17, 0x2A);
            res["AccentBrush"] = FrozenBrush(0xFF, 0x00, 0x67, 0xC0);
            res["AccentTextBrush"] = FrozenBrush(0xFF, 0xFF, 0xFF, 0xFF);
            res["EventBgBrush"] = FrozenBrush(0x22, 0x00, 0x67, 0xC0);
            res["GoldBrush"] = FrozenBrush(0xFF, 0xB4, 0x53, 0x09);
            res["GoldBgBrush"] = FrozenBrush(0x26, 0xD9, 0x77, 0x06);
        }

        bool acrylicOk = NativeWindowHelper.ApplyWindows11Acrylic(this, isDark);
        RootBorder.Background = acrylicOk
            ? Brushes.Transparent
            : (isDark
                ? FrozenBrush(0xEE, 0x1B, 0x1B, 0x1F)
                : FrozenBrush(0xF2, 0xF5, 0xF6, 0xF8));

        UpdateFormatButtons();
        UpdatePinVisual();
        UpdateTemplateBtnVisual();
        RenderCalendar();
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = KhmerCalendarEngine.ConvertDigits(now.ToString("HH:mm:ss"), _settings.UseKhmerDigits);
        SolarSubText.Text = now.ToString("dddd, d MMMM yyyy");
    }

    private void RenderDateCard()
    {
        var info = KhmerCalendarEngine.FromDate(_selectedDate);
        KhmerOutputText.Text = info.Format(_settings.ActiveFormat, _settings.UseKhmerDigits, _settings.CustomTemplate);

        bool hasEvent = !string.IsNullOrEmpty(info.EventName);
        BadgeSil.Visibility = info.IsSilDay ? Visibility.Visible : Visibility.Collapsed;
        BadgeEvent.Visibility = hasEvent ? Visibility.Visible : Visibility.Collapsed;
        BadgeWrap.Visibility = (info.IsSilDay || hasEvent) ? Visibility.Visible : Visibility.Collapsed;

        if (hasEvent)
            BadgeEventText.Text = info.EventName;
    }

    private void RenderCalendar()
    {
        var res = Application.Current.Resources;
        var accentBrush = (Brush)res["AccentBrush"];
        var accentTextBrush = (Brush)res["AccentTextBrush"];
        var textBrush = (Brush)res["TextBrush"];
        var goldBrush = (Brush)res["GoldBrush"];
        var surfaceBrush = (Brush)res["SurfaceBrush"];
        var today = DateOnly.FromDateTime(DateTime.Now);

        if (_calendarMode == CalendarViewMode.Days)
        {
            DayViewPanel.Visibility = Visibility.Visible;
            PickerGrid.Visibility = Visibility.Collapsed;

            int year = _viewMonth.Year;
            int month = _viewMonth.Month;
            CalTitleBtn.Content = KhmerCalendarEngine.ConvertDigits(
                $"ខែ{KhmerCalendarEngine.SolarMonthsKm[month - 1]} {year} ▾",
                _settings.UseKhmerDigits);

            int firstDayOfWeek = (int)new DateOnly(year, month, 1).DayOfWeek;
            int daysInMonth = DateTime.DaysInMonth(year, month);

            for (int i = 0; i < 42; i++)
            {
                var cell = _dayCells[i];
                int day = i - firstDayOfWeek + 1;

                if (day < 1 || day > daysInMonth)
                {
                    cell.Button.Visibility = Visibility.Hidden;
                    cell.Button.Tag = null;
                    continue;
                }

                var d = new DateOnly(year, month, day);
                var info = KhmerCalendarEngine.FromDate(d);
                bool isSelected = d == _selectedDate;
                bool isToday = d == today;

                cell.Button.Visibility = Visibility.Visible;
                cell.Button.Tag = d;
                cell.Button.Background = isSelected ? accentBrush : Brushes.Transparent;
                cell.Button.Foreground = isSelected ? accentTextBrush : textBrush;
                cell.Button.BorderBrush = isToday && !isSelected ? accentBrush : Brushes.Transparent;
                cell.Button.BorderThickness = new Thickness(isToday ? 1 : 0);
                cell.Button.ToolTip = string.IsNullOrEmpty(info.EventName)
                    ? info.ShortLunar(_settings.UseKhmerDigits)
                    : $"{info.ShortLunar(_settings.UseKhmerDigits)}\n{info.EventName}";

                cell.Label.Text = KhmerCalendarEngine.ConvertDigits(day.ToString(), _settings.UseKhmerDigits);
                cell.Label.FontWeight = isSelected || isToday ? FontWeights.SemiBold : FontWeights.Normal;

                cell.SilDot.Fill = isSelected ? accentTextBrush : goldBrush;
                cell.SilDot.Visibility = info.IsSilDay ? Visibility.Visible : Visibility.Hidden;
            }
            return;
        }

        DayViewPanel.Visibility = Visibility.Collapsed;
        PickerGrid.Visibility = Visibility.Visible;

        if (_calendarMode == CalendarViewMode.Years)
        {
            int endYear = _yearPageStart + 11;
            CalTitleBtn.Content = KhmerCalendarEngine.ConvertDigits(
                $"ឆ្នាំ {_yearPageStart} – {endYear} ▴",
                _settings.UseKhmerDigits);

            for (int i = 0; i < 12; i++)
            {
                int yr = _yearPageStart + i;
                bool isSelectedYear = yr == _viewMonth.Year;
                bool isCurrentYear = yr == today.Year;

                var btn = _pickerCells[i];
                btn.Tag = yr;
                btn.Content = KhmerCalendarEngine.ConvertDigits(yr.ToString(), _settings.UseKhmerDigits);
                btn.FontWeight = isSelectedYear || isCurrentYear ? FontWeights.SemiBold : FontWeights.Normal;
                btn.Background = isSelectedYear ? accentBrush : surfaceBrush;
                btn.Foreground = isSelectedYear ? accentTextBrush : textBrush;
                btn.BorderBrush = isCurrentYear && !isSelectedYear ? accentBrush : Brushes.Transparent;
                btn.BorderThickness = new Thickness(isCurrentYear ? 1 : 0);
                btn.ToolTip = null;
            }
        }
        else
        {
            CalTitleBtn.Content = KhmerCalendarEngine.ConvertDigits(
                $"ឆ្នាំ {_viewMonth.Year} ▾",
                _settings.UseKhmerDigits);

            for (int i = 0; i < 12; i++)
            {
                int monthNum = i + 1;
                bool isSelectedMonth = monthNum == _viewMonth.Month;
                bool isCurrentMonth = _viewMonth.Year == today.Year && monthNum == today.Month;

                var btn = _pickerCells[i];
                btn.Tag = monthNum;
                btn.Content = KhmerCalendarEngine.SolarMonthsKm[i];
                btn.FontWeight = isSelectedMonth || isCurrentMonth ? FontWeights.SemiBold : FontWeights.Normal;
                btn.Background = isSelectedMonth ? accentBrush : surfaceBrush;
                btn.Foreground = isSelectedMonth ? accentTextBrush : textBrush;
                btn.BorderBrush = isCurrentMonth && !isSelectedMonth ? accentBrush : Brushes.Transparent;
                btn.BorderThickness = new Thickness(isCurrentMonth ? 1 : 0);
                btn.ToolTip = null;
            }
        }
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastText.Opacity = 1;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void CopyDate(DateOnly date)
    {
        var info = KhmerCalendarEngine.FromDate(date);
        string text = info.Format(_settings.ActiveFormat, _settings.UseKhmerDigits, _settings.CustomTemplate);
        Clipboard.SetText(text);
        ShowToast("បានចម្លង! (Copied)");
    }

    private void UpdateFormatButtons()
    {
        var res = Application.Current.Resources;
        Button[] buttons = [FmtFull, FmtEvent, FmtLunar, FmtSolar, FmtCustom];
        foreach (var btn in buttons)
        {
            bool active = Enum.TryParse<CopyFormat>(btn.Tag?.ToString(), out var fmt) && fmt == _settings.ActiveFormat;
            btn.Background = active ? (Brush)res["AccentBrush"] : (Brush)res["SurfaceBrush"];
            btn.Foreground = active ? (Brush)res["AccentTextBrush"] : (Brush)res["TextBrush"];
        }
    }

    private void UpdatePinVisual()
    {
        var res = Application.Current.Resources;
        BtnPin.Content = _isPinned ? "Pinned" : "Pin";
        BtnPin.Background = _isPinned ? (Brush)res["AccentBrush"] : (Brush)res["SurfaceBrush"];
        BtnPin.Foreground = _isPinned ? (Brush)res["AccentTextBrush"] : (Brush)res["TextBrush"];
    }

    private void UpdateTemplateBtnVisual()
    {
        var res = Application.Current.Resources;
        BtnTemplate.Background = _isEditingTemplate ? (Brush)res["AccentBrush"] : (Brush)res["SurfaceBrush"];
        BtnTemplate.Foreground = _isEditingTemplate ? (Brush)res["AccentTextBrush"] : (Brush)res["TextBrush"];
    }

    private void BtnCopy_Click(object sender, RoutedEventArgs e) => CopyDate(_selectedDate);
    private void DateCard_Click(object sender, MouseButtonEventArgs e) => CopyDate(_selectedDate);

    private void FormatBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && Enum.TryParse<CopyFormat>(btn.Tag?.ToString(), out var fmt))
        {
            bool wasAlreadyCustom = _settings.ActiveFormat == CopyFormat.Custom;
            _settings.ActiveFormat = fmt;
            SettingsService.Save(_settings);

            UpdateFormatButtons();
            RenderDateCard();

            // Clicking Custom while already on Custom toggles the inline template editor
            if (fmt == CopyFormat.Custom && wasAlreadyCustom)
                SetTemplateEditorVisible(!_isEditingTemplate);
            else if (fmt != CopyFormat.Custom && _isEditingTemplate)
                SetTemplateEditorVisible(false);
        }
    }

    private void BtnTemplate_Click(object sender, RoutedEventArgs e) =>
        SetTemplateEditorVisible(!_isEditingTemplate);

    private void BtnTemplateDone_Click(object sender, RoutedEventArgs e)
    {
        SetTemplateEditorVisible(false);
        ShowToast("បានរក្សាទុក! (Saved)");
    }

    private void TemplateTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitializing) return;
        _settings.CustomTemplate = TemplateTextBox.Text;
        RenderDateCard();

        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void TokenChip_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string token }) return;

        int caret = TemplateTextBox.CaretIndex;
        int selLen = TemplateTextBox.SelectionLength;
        string current = TemplateTextBox.Text;
        string updated = current.Remove(caret, selLen).Insert(caret, token);

        TemplateTextBox.Text = updated;
        TemplateTextBox.CaretIndex = caret + token.Length;
        TemplateTextBox.Focus();
    }

    private void PresetTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string preset }) return;

        TemplateTextBox.Text = preset switch
        {
            "Short" => KhmerCalendarEngine.ShortCustomTemplate,
            "Formal" => KhmerCalendarEngine.FormalDocCustomTemplate,
            _ => KhmerCalendarEngine.DefaultCustomTemplate
        };
        TemplateTextBox.CaretIndex = TemplateTextBox.Text.Length;
        SettingsService.Save(_settings);
    }

    private void BtnDigits_Click(object sender, RoutedEventArgs e)
    {
        _settings.UseKhmerDigits = !_settings.UseKhmerDigits;
        SettingsService.Save(_settings);

        BtnDigits.Content = _settings.UseKhmerDigits ? "០-៩" : "0-9";
        UpdateClock();
        RenderDateCard();
        RenderCalendar();
    }

    private void BtnPin_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        UpdatePinVisual();
    }

    private void CalPrev_Click(object sender, RoutedEventArgs e)
    {
        if (_calendarMode == CalendarViewMode.Days)
            _viewMonth = _viewMonth.AddMonths(-1);
        else if (_calendarMode == CalendarViewMode.Years)
            _yearPageStart -= 12;
        else
            _viewMonth = _viewMonth.AddYears(-1);

        RenderCalendar();
    }

    private void CalNext_Click(object sender, RoutedEventArgs e)
    {
        if (_calendarMode == CalendarViewMode.Days)
            _viewMonth = _viewMonth.AddMonths(1);
        else if (_calendarMode == CalendarViewMode.Years)
            _yearPageStart += 12;
        else
            _viewMonth = _viewMonth.AddYears(1);

        RenderCalendar();
    }

    private void CalToday_Click(object sender, RoutedEventArgs e)
    {
        _selectedDate = DateOnly.FromDateTime(DateTime.Now);
        _viewMonth = new DateOnly(_selectedDate.Year, _selectedDate.Month, 1);
        _yearPageStart = (_selectedDate.Year / 12) * 12;
        _calendarMode = CalendarViewMode.Days;

        if (_isEditingTemplate)
            SetTemplateEditorVisible(false);

        RenderDateCard();
        RenderCalendar();
    }

    private void ChkAutostart_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        AutostartService.SetEnabled(ChkAutostart.IsChecked == true);
    }
}
