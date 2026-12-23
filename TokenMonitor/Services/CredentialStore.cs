using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using TokenMonitor.Core.Services;

namespace TokenMonitor.Services
{
    /// <summary>API Key 使用当前 Windows 用户的 DPAPI 加密后保存在本地，不写入日志或数据库。</summary>
    public sealed class CredentialStore
    {
        private const string EnvironmentVariableName = "DEEPSEEK_API_KEY";
        private readonly string _credentialPath;

        public CredentialStore()
            : this(AppPaths.CredentialFile)
        {
        }

        public CredentialStore(string credentialPath)
        {
            _credentialPath = credentialPath;
        }

        public bool IsEnvironmentOverride
        {
            get { return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariableName)); }
        }

        public bool HasStoredKey
        {
            get
            {
                try
                {
                    return !string.IsNullOrWhiteSpace(ReadStoredKey());
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        public bool HasKey
        {
            get { return IsEnvironmentOverride || HasStoredKey; }
        }

        /// <summary>环境变量优先，便于开发调试；否则使用 DPAPI 加密保存的 Key。</summary>
        public string ResolveKey()
        {
            string fromEnvironment = Environment.GetEnvironmentVariable(EnvironmentVariableName);
            if (!string.IsNullOrWhiteSpace(fromEnvironment))
            {
                return fromEnvironment.Trim();
            }

            return ReadStoredKey();
        }

        public void Save(string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ArgumentException("API Key 不能为空。", "apiKey");
            }

            byte[] plainBytes = Encoding.UTF8.GetBytes(apiKey.Trim());
            byte[] encrypted = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
            Array.Clear(plainBytes, 0, plainBytes.Length);
            AtomicFile.WriteAllText(_credentialPath, Convert.ToBase64String(encrypted));
            Array.Clear(encrypted, 0, encrypted.Length);
        }

        public void ClearStoredKey()
        {
            if (File.Exists(_credentialPath))
            {
                File.Delete(_credentialPath);
            }
        }

        private string ReadStoredKey()
        {
            if (!File.Exists(_credentialPath))
            {
                return null;
            }

            string base64 = File.ReadAllText(_credentialPath, Encoding.UTF8).Trim();
            if (base64.Length == 0)
            {
                return null;
            }

            byte[] encrypted = Convert.FromBase64String(base64);
            byte[] plainBytes = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
            try
            {
                return Encoding.UTF8.GetString(plainBytes);
            }
            finally
            {
                Array.Clear(plainBytes, 0, plainBytes.Length);
            }
        }
    }
}
