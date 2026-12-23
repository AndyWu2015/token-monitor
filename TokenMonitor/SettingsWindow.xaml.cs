using System;
using System.Collections.Generic;
using System.Windows;
using TokenMonitor.Services;

namespace TokenMonitor
{
    public partial class SettingsWindow : Window
    {
        private readonly CredentialStore _credentials;

        public SettingsWindow(CredentialStore credentials, int currentIntervalSeconds)
        {
            _credentials = credentials ?? throw new ArgumentNullException("credentials");
            InitializeComponent();

            SelectedIntervalSeconds = currentIntervalSeconds > 0 ? currentIntervalSeconds : 60;

            List<IntervalOption> options = new List<IntervalOption>
            {
                new IntervalOption(15, "15 秒"),
                new IntervalOption(30, "30 秒"),
                new IntervalOption(60, "1 分钟（60 秒）"),
                new IntervalOption(120, "2 分钟"),
                new IntervalOption(300, "5 分钟"),
                new IntervalOption(600, "10 分钟"),
                new IntervalOption(1800, "30 分钟"),
                new IntervalOption(3600, "1 小时")
            };

            IntervalOption selected = null;
            foreach (IntervalOption option in options)
            {
                if (option.Seconds == SelectedIntervalSeconds)
                {
                    selected = option;
                    break;
                }
            }

            if (selected == null)
            {
                selected = new IntervalOption(SelectedIntervalSeconds, SelectedIntervalSeconds + " 秒");
                options.Add(selected);
            }

            IntervalCombo.ItemsSource = options;
            IntervalCombo.SelectedItem = selected;

            if (_credentials.IsEnvironmentOverride)
            {
                KeyHintText.Text = "检测到环境变量 DEEPSEEK_API_KEY，将优先使用它；这里保存的 Key 不会覆盖环境变量。";
            }
            else if (_credentials.HasStoredKey)
            {
                KeyHintText.Text = "已使用 Windows 当前用户加密保存 API Key。留空保持不变；输入新的 Key 可替换。";
            }
            else
            {
                KeyHintText.Text = "输入 DeepSeek API Key 后保存，将使用 Windows 当前用户加密存放。";
            }

            Loaded += delegate
            {
                if (!_credentials.HasKey)
                {
                    ApiKeyBox.Focus();
                }
            };
        }

        public int SelectedIntervalSeconds { get; private set; }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            IntervalOption option = IntervalCombo.SelectedItem as IntervalOption;
            if (option == null)
            {
                MessageBox.Show(this, "请选择轮询间隔。", "设置", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string enteredKey = ApiKeyBox.Password.Trim();
            if (string.IsNullOrEmpty(enteredKey) && !_credentials.HasKey)
            {
                MessageBox.Show(this, "请输入 API Key。", "设置", MessageBoxButton.OK, MessageBoxImage.Information);
                ApiKeyBox.Focus();
                return;
            }

            if (!string.IsNullOrEmpty(enteredKey))
            {
                try
                {
                    _credentials.Save(enteredKey);
                }
                catch (Exception exception)
                {
                    AppLog.Error("Save API key", exception);
                    MessageBox.Show(
                        this,
                        "无法安全保存 API Key：\n" + exception.Message,
                        "设置",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }
            }

            SelectedIntervalSeconds = option.Seconds;
            DialogResult = true;
        }

        private sealed class IntervalOption
        {
            public IntervalOption(int seconds, string label)
            {
                Seconds = seconds;
                Label = label;
            }

            public int Seconds { get; private set; }
            public string Label { get; private set; }

            public override string ToString()
            {
                return Label;
            }
        }
    }
}
