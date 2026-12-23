using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TokenMonitor.Core.Models;
using TokenMonitor.Core.Services;
using TokenMonitor.Services;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace TokenMonitor
{
    public partial class MainWindow : Window
    {
        private const int MinIntervalSeconds = 15;
        private const int MaxIntervalSeconds = 3600;
        private const decimal MaxCompensationMagnitude = 1000000000m;
        private const string MissingKeyMessage = "未配置 API Key，请右键托盘图标选择“设置”。";
        private const string CostHint = "按各次轮询中的账户余额下降金额累计估算，并非官方账单。";
        private static readonly TimeSpan BeijingOffset = TimeSpan.FromHours(8);

        private readonly CredentialStore _credentials;
        private readonly BalanceApiClient _apiClient;
        private readonly JsonFileStore<UserSettings> _settingsStore;
        private readonly JsonFileStore<DailyUsageState> _usageStore;

        private UserSettings _settings;
        private DailyUsageState _usageState;
        private BalanceSnapshot _lastSnapshot;
        private DispatcherTimer _pollTimer;
        private DispatcherTimer _midnightTimer;
        private CancellationTokenSource _refreshCancellation;
        private WinForms.NotifyIcon _trayIcon;
        private WinForms.ContextMenuStrip _trayMenu;
        private Drawing.Icon _trayIconImage;

        private bool _isInitialized;
        private bool _isRefreshing;
        private bool _isClosed;
        private string _statusMessage;
        private StatusTone _statusTone;

        public MainWindow()
        {
            _credentials = new CredentialStore();
            _apiClient = new BalanceApiClient();
            _settingsStore = new JsonFileStore<UserSettings>(AppPaths.SettingsFile);
            _usageStore = new JsonFileStore<DailyUsageState>(AppPaths.StateFile);
            _settings = NormalizeSettings(_settingsStore.Load());
            _usageState = _usageStore.Load() ?? new DailyUsageState();
            if (_usageState.Currencies == null)
            {
                _usageState.Currencies = new Dictionary<string, CurrencyUsageState>();
            }

            InitializeComponent();
        }

        private static UserSettings NormalizeSettings(UserSettings settings)
        {
            if (settings == null)
            {
                settings = new UserSettings();
            }

            if (settings.PollIntervalSeconds <= 0)
            {
                settings.PollIntervalSeconds = 60;
            }

            settings.PollIntervalSeconds = Math.Max(
                MinIntervalSeconds,
                Math.Min(MaxIntervalSeconds, settings.PollIntervalSeconds));
            settings.AmountUnit = settings.AmountUnit ?? string.Empty;
            settings.ConsumptionCompensation = decimal.Round(
                settings.ConsumptionCompensation,
                2,
                MidpointRounding.AwayFromZero);
            if (settings.ConsumptionCompensation > MaxCompensationMagnitude)
            {
                settings.ConsumptionCompensation = MaxCompensationMagnitude;
            }
            else if (settings.ConsumptionCompensation < -MaxCompensationMagnitude)
            {
                settings.ConsumptionCompensation = -MaxCompensationMagnitude;
            }

            return settings;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_isInitialized)
            {
                return;
            }

            _isInitialized = true;
            RestorePosition();
            CreateTrayIcon();

            _pollTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(_settings.PollIntervalSeconds)
            };
            _pollTimer.Tick += PollTimer_Tick;
            _pollTimer.Start();

            ScheduleMidnightTimer();

            if (_credentials.HasKey)
            {
                _ = RefreshAsync();
            }
            else
            {
                SetStatus(MissingKeyMessage, StatusTone.Warning);
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(OpenSettings));
            }
        }

        private async void PollTimer_Tick(object sender, EventArgs e)
        {
            await RefreshAsync();
        }

        private async void MidnightTimer_Tick(object sender, EventArgs e)
        {
            // 先立即把界面切换到“等待今日余额”，再发起新一天的首轮查询。
            ScheduleMidnightTimer();
            Render();
            await RefreshAsync();
        }

        private void ScheduleMidnightTimer()
        {
            if (_isClosed)
            {
                return;
            }

            if (_midnightTimer == null)
            {
                _midnightTimer = new DispatcherTimer(DispatcherPriority.Background);
                _midnightTimer.Tick += MidnightTimer_Tick;
            }

            DateTimeOffset now = DateTimeOffset.Now;
            DateTimeOffset beijingNow = now.ToOffset(BeijingOffset);
            DateTimeOffset nextMidnight = new DateTimeOffset(beijingNow.Date.AddDays(1), BeijingOffset);
            TimeSpan delay = nextMidnight - now;
            if (delay < TimeSpan.FromSeconds(1))
            {
                delay = TimeSpan.FromSeconds(1);
            }

            _midnightTimer.Stop();
            // 多等 1 秒，确保北京时间日期已经切换。
            _midnightTimer.Interval = delay + TimeSpan.FromSeconds(1);
            _midnightTimer.Start();
        }

        private async Task RefreshAsync()
        {
            if (_isClosed || _isRefreshing)
            {
                return;
            }

            string key = _credentials.ResolveKey();
            if (string.IsNullOrWhiteSpace(key))
            {
                SetStatus(MissingKeyMessage, StatusTone.Warning);
                return;
            }

            _isRefreshing = true;
            _refreshCancellation = new CancellationTokenSource();
            SetStatus("正在查询余额…", StatusTone.Loading);

            try
            {
                BalanceSnapshot snapshot = await _apiClient
                    .GetBalanceAsync(key, _refreshCancellation.Token)
                    .ConfigureAwait(true);

                DateTimeOffset now = DateTimeOffset.Now;
                DailyUsageTracker.Apply(_usageState, snapshot, now);
                _lastSnapshot = snapshot;

                string status = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                StatusTone tone = StatusTone.Ok;
                try
                {
                    _usageStore.Save(_usageState);
                }
                catch (Exception saveException)
                {
                    AppLog.Error("Save today's usage state", saveException);
                    status = "已刷新，但本地状态保存失败";
                    tone = StatusTone.Warning;
                }

                SetStatus(status, tone);
            }
            catch (OperationCanceledException) when (_isClosed)
            {
                return;
            }
            catch (BalanceApiException exception)
            {
                AppLog.Error("Refresh balance", exception);
                SetStatus(exception.Message, StatusTone.Error);
            }
            catch (Exception exception)
            {
                AppLog.Error("Refresh balance unexpected", exception);
                SetStatus("刷新失败，请稍后重试。", StatusTone.Error);
            }
            finally
            {
                _isRefreshing = false;
                if (_refreshCancellation != null)
                {
                    _refreshCancellation.Dispose();
                    _refreshCancellation = null;
                }

                if (!_isClosed)
                {
                    Render();
                }
            }
        }

        private void SetStatus(string message, StatusTone tone)
        {
            _statusMessage = message;
            _statusTone = tone;
            Render();
        }

        private string PickPrimaryCurrency(out CurrencyUsageState currencyState, out BalanceInfo balanceInfo)
        {
            currencyState = null;
            balanceInfo = null;
            string currency = null;

            if (_lastSnapshot != null && _lastSnapshot.Balances != null)
            {
                BalanceInfo first = null;
                BalanceInfo cny = null;
                foreach (BalanceInfo balance in _lastSnapshot.Balances)
                {
                    if (balance == null)
                    {
                        continue;
                    }

                    if (first == null)
                    {
                        first = balance;
                    }

                    if (string.Equals(balance.Currency, "CNY", StringComparison.OrdinalIgnoreCase))
                    {
                        cny = balance;
                        break;
                    }
                }

                balanceInfo = cny ?? first;
                if (balanceInfo != null)
                {
                    currency = balanceInfo.Currency;
                }
            }

            if (currency == null && _usageState.Currencies != null)
            {
                if (_usageState.Currencies.ContainsKey("CNY"))
                {
                    currency = "CNY";
                }
                else
                {
                    foreach (string key in _usageState.Currencies.Keys)
                    {
                        currency = key;
                        break;
                    }
                }
            }

            if (currency != null)
            {
                _usageState.Currencies.TryGetValue(currency, out currencyState);
            }

            return currency;
        }

        private void Render()
        {
            if (_isClosed || !_isInitialized)
            {
                return;
            }

            bool isToday = string.Equals(
                _usageState.Day,
                DailyUsageTracker.GetDayKey(DateTimeOffset.Now),
                StringComparison.Ordinal);

            CurrencyUsageState currencyState;
            BalanceInfo balanceInfo;
            string currency = PickPrimaryCurrency(out currencyState, out balanceInfo);

            if (isToday && currencyState != null && !string.IsNullOrEmpty(currency))
            {
                string amountUnit = _settings.AmountUnit ?? string.Empty;
                decimal compensation = _settings.ConsumptionCompensation;
                decimal displayedSpent = currencyState.Spent + compensation;
                string costText = FormatAmount(displayedSpent) + amountUnit;
                CostText.Text = costText;
                string costTooltip = "今日消耗：" + costText;
                if (compensation != 0m)
                {
                    costTooltip += Environment.NewLine
                        + "余额差分估算 " + FormatAmount(currencyState.Spent) + amountUnit
                        + " + 消耗补偿 " + FormatAmount(compensation) + amountUnit;
                }

                CostText.ToolTip = costTooltip + Environment.NewLine + CostHint;
                BalanceText.Text = "余额 " + FormatAmount(currencyState.LastBalance) + amountUnit;
                BalanceText.ToolTip = BuildBalanceTooltip(currencyState, balanceInfo);
                UpdateTrayText(currencyState);
            }
            else
            {
                CostText.Text = "—";
                CostText.ToolTip = CostHint;
                if (isToday)
                {
                    BalanceText.Text = _credentials.HasKey ? "尚未获取余额" : "尚未配置 API Key";
                }
                else
                {
                    BalanceText.Text = _credentials.HasKey ? "等待今日余额…" : "尚未配置 API Key";
                }

                BalanceText.ToolTip = null;
                UpdateTrayText(null);
            }

            RenderStatus();
        }

        private void RenderStatus()
        {
            string message = string.IsNullOrEmpty(_statusMessage) ? "准备中…" : _statusMessage;
            StatusText.Text = message;
            StatusText.ToolTip = string.IsNullOrEmpty(_statusMessage) ? null : _statusMessage;

            switch (_statusTone)
            {
                case StatusTone.Ok:
                    StatusDot.Fill = new SolidColorBrush(Color.FromRgb(74, 222, 128));
                    StatusText.Foreground = new SolidColorBrush(Color.FromRgb(134, 151, 175));
                    break;
                case StatusTone.Loading:
                    StatusDot.Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                    StatusText.Foreground = new SolidColorBrush(Color.FromRgb(169, 187, 212));
                    break;
                case StatusTone.Warning:
                    StatusDot.Fill = new SolidColorBrush(Color.FromRgb(251, 191, 36));
                    StatusText.Foreground = new SolidColorBrush(Color.FromRgb(252, 211, 77));
                    break;
                case StatusTone.Error:
                    StatusDot.Fill = new SolidColorBrush(Color.FromRgb(248, 113, 113));
                    StatusText.Foreground = new SolidColorBrush(Color.FromRgb(252, 165, 165));
                    break;
                default:
                    StatusDot.Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                    StatusText.Foreground = new SolidColorBrush(Color.FromRgb(134, 151, 175));
                    break;
            }
        }

        private string BuildBalanceTooltip(CurrencyUsageState state, BalanceInfo balanceInfo)
        {
            List<string> lines = new List<string>();
            string amountUnit = _settings.AmountUnit ?? string.Empty;
            if (balanceInfo != null)
            {
                lines.Add("充值余额：" + FormatAmount(balanceInfo.ToppedUpBalance) + amountUnit);
                lines.Add("赠金余额：" + FormatAmount(balanceInfo.GrantedBalance) + amountUnit);
            }

            lines.Add("今日首次观察余额：" + FormatAmount(state.StartingBalance) + amountUnit);
            if (state.IgnoredIncreases > 0m)
            {
                lines.Add("今日检测到余额增加：" + FormatAmount(state.IgnoredIncreases) + amountUnit + "（不计入消耗）");
            }

            DateTimeOffset updatedAt;
            if (!string.IsNullOrEmpty(state.LastUpdatedUtc)
                && DateTimeOffset.TryParse(
                    state.LastUpdatedUtc,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out updatedAt))
            {
                lines.Add("余额时间：" + updatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture));
            }

            lines.Add("轮询间隔：每 " + _settings.PollIntervalSeconds + " 秒");
            lines.Add("今日消耗为各次轮询中余额下降的累计估算，并非官方账单。");
            return string.Join(Environment.NewLine, lines);
        }

        private static string FormatAmount(decimal amount)
        {
            return amount.ToString("N2", CultureInfo.InvariantCulture);
        }

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            SaveWindowPosition();
            Hide();
        }

        private void OpenSettings()
        {
            if (_isClosed)
            {
                return;
            }

            if (!IsVisible)
            {
                ShowFromTray();
            }

            SettingsWindow dialog = new SettingsWindow(
                _credentials,
                _settings.PollIntervalSeconds,
                _settings.AmountUnit,
                _settings.ConsumptionCompensation);
            dialog.Owner = this;
            bool? saved = dialog.ShowDialog();
            if (saved != true || _isClosed)
            {
                return;
            }

            _settings.PollIntervalSeconds = Math.Max(
                MinIntervalSeconds,
                Math.Min(MaxIntervalSeconds, dialog.SelectedIntervalSeconds));
            _settings.AmountUnit = dialog.AmountUnit ?? string.Empty;
            _settings.ConsumptionCompensation = dialog.ConsumptionCompensation;

            try
            {
                _settingsStore.Save(_settings);
            }
            catch (Exception exception)
            {
                AppLog.Error("Save settings", exception);
                MessageBox.Show(
                    this,
                    "设置已在本次运行中生效，但写入设置文件失败：\n" + exception.Message,
                    "DeepSeek 今日消耗",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }

            if (_pollTimer != null)
            {
                _pollTimer.Interval = TimeSpan.FromSeconds(_settings.PollIntervalSeconds);
            }

            Render();
            _ = RefreshAsync();
        }

        private void RestorePosition()
        {
            if (_settings.Left.HasValue
                && _settings.Top.HasValue
                && IsPositionUsable(_settings.Left.Value, _settings.Top.Value))
            {
                Left = _settings.Left.Value;
                Top = _settings.Top.Value;
                return;
            }

            MoveToDefaultCorner();
        }

        private void MoveToDefaultCorner()
        {
            Rect workArea = SystemParameters.WorkArea;
            double width = double.IsNaN(ActualWidth) || ActualWidth <= 0 ? Width : ActualWidth;
            double height = double.IsNaN(ActualHeight) || ActualHeight <= 0 ? 132 : ActualHeight;
            Left = workArea.Right - width - 8;
            Top = workArea.Top + 8;
        }

        private bool IsPositionUsable(double left, double top)
        {
            double width = double.IsNaN(ActualWidth) || ActualWidth <= 0 ? Width : ActualWidth;
            double height = double.IsNaN(ActualHeight) || ActualHeight <= 0 ? 132 : ActualHeight;
            const double minimumVisible = 48;
            return left + width > SystemParameters.VirtualScreenLeft + minimumVisible
                && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - minimumVisible
                && top + height > SystemParameters.VirtualScreenTop + 24
                && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 24;
        }

        private void SaveWindowPosition()
        {
            if (_settings == null)
            {
                return;
            }

            _settings.Left = Left;
            _settings.Top = Top;
            try
            {
                _settingsStore.Save(_settings);
            }
            catch (Exception exception)
            {
                AppLog.Error("Save window position", exception);
            }
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            if (IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                return;
            }

            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                return;
            }

            SaveWindowPosition();
        }

        private static bool IsInteractiveElement(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null)
            {
                if (current is ButtonBase)
                {
                    return true;
                }

                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                {
                    current = VisualTreeHelper.GetParent(current);
                }
                else
                {
                    current = LogicalTreeHelper.GetParent(current);
                }
            }

            return false;
        }

        private void CreateTrayIcon()
        {
            try
            {
                _trayMenu = new WinForms.ContextMenuStrip();

                WinForms.ToolStripMenuItem showItem = new WinForms.ToolStripMenuItem("显示悬浮窗");
                showItem.Click += delegate
                {
                    Dispatcher.BeginInvoke(new Action(ShowFromTray));
                };
                _trayMenu.Items.Add(showItem);

                WinForms.ToolStripMenuItem refreshItem = new WinForms.ToolStripMenuItem("立即刷新");
                refreshItem.Click += delegate
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _ = RefreshAsync(); }));
                };
                _trayMenu.Items.Add(refreshItem);

                WinForms.ToolStripMenuItem settingsItem = new WinForms.ToolStripMenuItem("设置…");
                settingsItem.Click += delegate
                {
                    Dispatcher.BeginInvoke(new Action(OpenSettings));
                };
                _trayMenu.Items.Add(settingsItem);

                WinForms.ToolStripMenuItem resetItem = new WinForms.ToolStripMenuItem("重置今日统计…");
                resetItem.Click += delegate
                {
                    Dispatcher.BeginInvoke(new Action(ResetTodayFromTray));
                };
                _trayMenu.Items.Add(resetItem);

                _trayMenu.Items.Add(new WinForms.ToolStripSeparator());

                WinForms.ToolStripMenuItem exitItem = new WinForms.ToolStripMenuItem("退出");
                exitItem.Click += delegate
                {
                    Dispatcher.BeginInvoke(new Action(Close));
                };
                _trayMenu.Items.Add(exitItem);

                _trayIconImage = LoadTrayIcon();
                _trayIcon = new WinForms.NotifyIcon
                {
                    Icon = _trayIconImage,
                    Text = "DeepSeek 今日消耗",
                    ContextMenuStrip = _trayMenu,
                    Visible = true
                };
                _trayIcon.DoubleClick += delegate
                {
                    Dispatcher.BeginInvoke(new Action(ShowFromTray));
                };
            }
            catch (Exception exception)
            {
                AppLog.Error("Create tray icon", exception);
                DisposeTrayIcon();
            }
        }

        private Drawing.Icon LoadTrayIcon()
        {
            try
            {
                Drawing.Icon icon = Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
                if (icon != null)
                {
                    return icon;
                }
            }
            catch (Exception exception)
            {
                AppLog.Error("Load tray icon", exception);
            }

            return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
        }

        private void UpdateTrayText(CurrencyUsageState currencyState)
        {
            if (_trayIcon == null)
            {
                return;
            }

            string text;
            if (currencyState == null)
            {
                text = "DeepSeek 今日消耗：暂无数据";
            }
            else
            {
                decimal displayedSpent = currencyState.Spent + _settings.ConsumptionCompensation;
                text = "DeepSeek 今日消耗 " + FormatAmount(displayedSpent)
                    + " · 余额 " + FormatAmount(currencyState.LastBalance);
            }

            if (text.Length > 63)
            {
                text = text.Substring(0, 63);
            }

            try
            {
                _trayIcon.Text = text;
            }
            catch (ArgumentException)
            {
                // 某些系统对托盘提示长度更敏感，失败时保留旧提示。
            }
        }

        private void ShowFromTray()
        {
            if (_isClosed)
            {
                return;
            }

            if (!IsVisible)
            {
                Show();
            }

            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
            }

            if (!IsPositionUsable(Left, Top))
            {
                MoveToDefaultCorner();
            }

            Activate();
            // 重新置顶一次，确保从托盘恢复后仍在其他普通窗口之上。
            Topmost = false;
            Topmost = true;
        }

        private void ResetTodayFromTray()
        {
            if (_isClosed)
            {
                return;
            }

            if (!IsVisible)
            {
                ShowFromTray();
            }

            MessageBoxResult result = MessageBox.Show(
                this,
                "重置后，将以当前余额作为新的基准，已累计的今日消耗会清零。\n\n是否继续？",
                "重置今日统计",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question,
                MessageBoxResult.No);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            _usageState = new DailyUsageState();
            _lastSnapshot = null;
            try
            {
                _usageStore.Save(_usageState);
            }
            catch (Exception exception)
            {
                AppLog.Error("Reset today's usage state", exception);
            }

            SetStatus("今日统计已重置，正在重新获取余额…", StatusTone.Loading);
            _ = RefreshAsync();
        }

        private void Window_Closed(object sender, EventArgs e)
        {
            _isClosed = true;
            if (_pollTimer != null)
            {
                _pollTimer.Stop();
            }

            if (_midnightTimer != null)
            {
                _midnightTimer.Stop();
            }

            if (_refreshCancellation != null)
            {
                try
                {
                    _refreshCancellation.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }

            DisposeTrayIcon();
            _apiClient.Dispose();
        }

        private void DisposeTrayIcon()
        {
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            if (_trayMenu != null)
            {
                _trayMenu.Dispose();
                _trayMenu = null;
            }

            if (_trayIconImage != null)
            {
                _trayIconImage.Dispose();
                _trayIconImage = null;
            }
        }

        private enum StatusTone
        {
            Neutral,
            Ok,
            Loading,
            Warning,
            Error
        }
    }
}
