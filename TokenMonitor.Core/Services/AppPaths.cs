using System;
using System.IO;

namespace TokenMonitor.Core.Services
{
    /// <summary>应用的本地数据目录，全部位于当前用户 LocalAppData 下。</summary>
    public static class AppPaths
    {
        public static string DataDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DeepSeekTokenMonitor");
            }
        }

        public static string SettingsFile
        {
            get { return Path.Combine(DataDirectory, "settings.json"); }
        }

        public static string StateFile
        {
            get { return Path.Combine(DataDirectory, "today-usage.json"); }
        }

        public static string CredentialFile
        {
            get { return Path.Combine(DataDirectory, "api-key.dat"); }
        }

        public static string LogDirectory
        {
            get { return Path.Combine(DataDirectory, "logs"); }
        }
    }
}
