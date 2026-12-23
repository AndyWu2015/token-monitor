using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using TokenMonitor.Services;

namespace TokenMonitor
{
    public partial class App : Application
    {
        private const string MutexName = @"Local\TokenMonitor.SingleInstance";
        private Mutex _singleInstanceMutex;
        private bool _ownsMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // .NET Framework 默认可能协商到较旧的 TLS 版本，这里显式允许 TLS 1.2。
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, MutexName, out createdNew);
            _ownsMutex = createdNew;
            if (!createdNew)
            {
                MessageBox.Show(
                    "DeepSeek 今日消耗已经在运行。\n它位于屏幕右上角；隐藏后可以从系统托盘恢复。",
                    "DeepSeek 今日消耗",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            DispatcherUnhandledException += OnDispatcherUnhandledException;

            MainWindow window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppLog.Error("UI thread", e.Exception);
            MessageBox.Show(
                "程序遇到未处理的错误，已记录日志。\n\n" + e.Exception.Message +
                "\n\n日志目录：" + Core.Services.AppPaths.LogDirectory,
                "DeepSeek 今日消耗",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_singleInstanceMutex != null)
            {
                if (_ownsMutex)
                {
                    try
                    {
                        _singleInstanceMutex.ReleaseMutex();
                    }
                    catch (ApplicationException)
                    {
                    }
                }

                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }

            base.OnExit(e);
        }
    }
}
