using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TokenMonitor;
using TokenMonitor.Core.Models;
using TokenMonitor.Core.Services;
using TokenMonitor.Services;

namespace UiPreview
{
    /// <summary>
    /// 开发用预览：不显示窗口、不联网、不读写正式数据文件，
    /// 直接给悬浮窗填入示例状态后离屏渲染成 PNG。
    /// </summary>
    internal static class Program
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--smoke")
            {
                return RunSmoke();
            }

            string dataDirectory = Path.Combine(Path.GetTempPath(), "TokenMonitorPreviewData-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("TOKENMONITOR_DATA_DIR", dataDirectory, EnvironmentVariableTarget.Process);
            try
            {
                return RunPreviewCore();
            }
            finally
            {
                Environment.SetEnvironmentVariable("TOKENMONITOR_DATA_DIR", null, EnvironmentVariableTarget.Process);
                if (Directory.Exists(dataDirectory))
                {
                    Directory.Delete(dataDirectory, true);
                }
            }
        }

        private static int RunPreviewCore()
        {
            try
            {
                Application application = new Application();
                string projectRoot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", ".."));
                string docsDirectory = Path.Combine(projectRoot, "docs");
                Directory.CreateDirectory(docsDirectory);

                MainWindow window = new MainWindow();
                DailyUsageState state = new DailyUsageState
                {
                    Day = DailyUsageTracker.GetDayKey(DateTimeOffset.Now)
                };
                state.Currencies["CNY"] = new CurrencyUsageState
                {
                    StartingBalance = 272.25m,
                    LastBalance = 271.81m,
                    Spent = 0.44m,
                    IgnoredIncreases = 0m,
                    LastUpdatedUtc = DateTimeOffset.UtcNow.ToString("o")
                };
                BalanceSnapshot snapshot = new BalanceSnapshot
                {
                    IsAvailable = true,
                    FetchedAt = DateTimeOffset.Now,
                    Balances = new List<BalanceInfo>
                    {
                        new BalanceInfo
                        {
                            Currency = "CNY",
                            TotalBalance = 271.81m,
                            GrantedBalance = 10.00m,
                            ToppedUpBalance = 261.81m
                        }
                    }
                };

                SetField(window, "_usageState", state);
                SetField(window, "_lastSnapshot", snapshot);
                SetField(window, "_isInitialized", true);
                UserSettings previewSettings = (UserSettings)GetField(window, "_settings");
                previewSettings.AmountUnit = "元";
                previewSettings.ConsumptionCompensation = 0.50m;

                SetStatus(window, "13:54:28", "Ok");
                Render(window, Path.Combine(docsDirectory, "preview.png"));

                SetStatus(window, "无法连接 DeepSeek 余额接口，请检查网络连接。", "Error");
                Render(window, Path.Combine(docsDirectory, "preview-error.png"));

                // 设置窗口预览（不弹窗；只渲染内容区）。
                Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "TokenMonitorUiPreview"));
                CredentialStore credentials = new CredentialStore(Path.Combine(Path.GetTempPath(), "TokenMonitorUiPreview", "none.dat"));
                SettingsWindow settings = new SettingsWindow(credentials, 60, "元", 0.50m);
                FrameworkElement settingsRoot = (FrameworkElement)settings.Content;
                settings.Content = null;
                Border settingsHost = new Border
                {
                    Background = settings.Background,
                    Child = settingsRoot
                };
                SavePng(RenderElement(settingsHost, 450), Path.Combine(docsDirectory, "preview-settings.png"));

                Console.WriteLine("Preview images written to " + docsDirectory);
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, PrivateInstance);
            if (field == null)
            {
                throw new InvalidOperationException("找不到字段：" + name);
            }

            field.SetValue(target, value);
        }

        private static object GetField(object target, string name)
        {
            FieldInfo field = target.GetType().GetField(name, PrivateInstance);
            if (field == null)
            {
                throw new InvalidOperationException("找不到字段：" + name);
            }

            return field.GetValue(target);
        }

        /// <summary>
        /// 开发用启动冒烟测试：窗口透明且移出屏幕，不抢占焦点，托盘图标创建后立即隐藏。
        /// 使用无效的临时 Key 走一遍真实请求链路，预期进入错误状态而不是崩溃。
        /// </summary>
        private static int RunSmoke()
        {
            string dataDirectory = Path.Combine(Path.GetTempPath(), "TokenMonitorSmokeData-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("TOKENMONITOR_DATA_DIR", dataDirectory, EnvironmentVariableTarget.Process);
            try
            {
                return RunSmokeCore();
            }
            finally
            {
                Environment.SetEnvironmentVariable("TOKENMONITOR_DATA_DIR", null, EnvironmentVariableTarget.Process);
                if (Directory.Exists(dataDirectory))
                {
                    Directory.Delete(dataDirectory, true);
                }
            }
        }

        private static int RunSmokeCore()
        {
            string originalKey = Environment.GetEnvironmentVariable("DEEPSEEK_API_KEY");
            Environment.SetEnvironmentVariable("DEEPSEEK_API_KEY", null, EnvironmentVariableTarget.Process);
            try
            {
                CheckCredentialStore();
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("Credential smoke failed: " + exception);
                return 1;
            }
            finally
            {
                Environment.SetEnvironmentVariable("DEEPSEEK_API_KEY", originalKey, EnvironmentVariableTarget.Process);
            }

            Environment.SetEnvironmentVariable("DEEPSEEK_API_KEY", "sk-smoke-invalid-key", EnvironmentVariableTarget.Process);
            Application application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            MainWindow window = new MainWindow
            {
                ShowActivated = false,
                Topmost = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -12000,
                Top = -12000,
                Opacity = 0
            };

            int exitCode = 0;
            application.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs args)
            {
                Console.Error.WriteLine("Smoke unhandled exception: " + args.Exception);
                exitCode = 1;
                args.Handled = true;
                window.Close();
                application.Shutdown();
            };

            window.Loaded += delegate
            {
                // Loaded 中的定位逻辑会使用默认右上角，这里再次移到屏幕外，并立即隐藏刚创建的托盘图标。
                window.Left = -12000;
                window.Top = -12000;
                object tray = GetField(window, "_trayIcon");
                if (tray != null)
                {
                    ((System.Windows.Forms.NotifyIcon)tray).Visible = false;
                }
            };

            DateTime startedAt = DateTime.UtcNow;
            DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            timer.Tick += delegate
            {
                bool busy = (bool)GetField(window, "_isRefreshing");
                bool tooLong = DateTime.UtcNow - startedAt > TimeSpan.FromSeconds(14);
                if (busy && !tooLong)
                {
                    return;
                }

                timer.Stop();
                try
                {
                    bool initialized = (bool)GetField(window, "_isInitialized");
                    string status = Convert.ToString(GetField(window, "_statusMessage"));
                    object tone = GetField(window, "_statusTone");
                    object tray = GetField(window, "_trayIcon");
                    DispatcherTimer pollTimer = (DispatcherTimer)GetField(window, "_pollTimer");
                    Console.WriteLine(
                        "Smoke: initialized=" + initialized
                        + ", trayCreated=" + (tray != null)
                        + ", pollEnabled=" + (pollTimer != null && pollTimer.IsEnabled)
                        + ", busy=" + busy
                        + ", tone=" + tone
                        + ", status=" + status);

                    if (!initialized
                        || tray == null
                        || pollTimer == null
                        || !pollTimer.IsEnabled
                        || busy
                        || !string.Equals(Convert.ToString(tone), "Error", StringComparison.Ordinal))
                    {
                        exitCode = 1;
                    }
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine("Smoke inspection failed: " + exception);
                    exitCode = 1;
                }
                finally
                {
                    window.Close();
                    application.Shutdown();
                }
            };
            timer.Start();
            window.Show();
            application.Run();
            return exitCode;
        }

        private static void CheckCredentialStore()
        {
            string directory = Path.Combine(Path.GetTempPath(), "TokenMonitorCredentialSmoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                string path = Path.Combine(directory, "api-key.dat");
                CredentialStore store = new CredentialStore(path);
                store.Save("sk-smoke-secret-123");
                string onDisk = File.ReadAllText(path, Encoding.UTF8);
                if (onDisk.Contains("sk-smoke-secret-123"))
                {
                    throw new Exception("DPAPI 加密文件里出现了明文 Key。");
                }

                if (!store.HasStoredKey || store.HasKey != true || store.ResolveKey() != "sk-smoke-secret-123")
                {
                    throw new Exception("保存后的 Key 无法正确读回。");
                }

                store.ClearStoredKey();
                if (store.HasStoredKey || File.Exists(path))
                {
                    throw new Exception("清除 Key 失败。");
                }

                Console.WriteLine("Credential smoke: DPAPI encrypt/save/read/clear OK");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void SetStatus(MainWindow window, string message, string tone)
        {
            SetField(window, "_statusMessage", message);
            FieldInfo toneField = window.GetType().GetField("_statusTone", PrivateInstance);
            toneField.SetValue(window, Enum.Parse(toneField.FieldType, tone));
            MethodInfo render = window.GetType().GetMethod("Render", PrivateInstance, null, Type.EmptyTypes, null);
            render.Invoke(window, null);
        }

        private static void Render(MainWindow window, string path)
        {
            FrameworkElement root = (FrameworkElement)window.Content;
            root.Height = window.Height;
            SavePng(RenderElement(root, window.Width), path);
        }

        private static RenderTargetBitmap RenderElement(FrameworkElement element, double width)
        {
            element.Width = Math.Max(1, width - element.Margin.Left - element.Margin.Right);
            element.Measure(new Size(width, double.PositiveInfinity));
            double height = Math.Max(1, element.DesiredSize.Height);
            element.Arrange(new Rect(0, 0, width, height));
            element.UpdateLayout();

            double scale = 2.0;
            RenderTargetBitmap bitmap = new RenderTargetBitmap(
                (int)Math.Ceiling(width * scale),
                (int)Math.Ceiling(height * scale),
                96 * scale,
                96 * scale,
                PixelFormats.Pbgra32);
            bitmap.Render(element);
            return bitmap;
        }

        private static void SavePng(BitmapSource bitmap, string path)
        {
            PngBitmapEncoder encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (FileStream stream = File.Create(path))
            {
                encoder.Save(stream);
            }
        }
    }
}
