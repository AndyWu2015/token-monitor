using System;
using System.IO;
using System.Text;
using TokenMonitor.Core.Services;

namespace TokenMonitor.Services
{
    /// <summary>极简错误日志。调用方不得传入 API Key、请求头或响应正文。</summary>
    public static class AppLog
    {
        private static readonly object Gate = new object();

        public static void Error(string context, Exception exception)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(AppPaths.LogDirectory);
                    string file = Path.Combine(
                        AppPaths.LogDirectory,
                        "monitor-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
                    StringBuilder text = new StringBuilder();
                    text.AppendLine("[" + DateTimeOffset.Now.ToString("o") + "] " + context);
                    if (exception != null)
                    {
                        text.AppendLine(exception.ToString());
                    }

                    File.AppendAllText(file, text.ToString(), Encoding.UTF8);
                }
            }
            catch
            {
                // 日志失败不能影响主程序运行。
            }
        }
    }
}
