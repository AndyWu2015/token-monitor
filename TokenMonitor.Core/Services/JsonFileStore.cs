using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace TokenMonitor.Core.Services
{
    /// <summary>极简 JSON 文件存储。文件不存在或损坏时返回默认对象。</summary>
    public sealed class JsonFileStore<T> where T : class, new()
    {
        private readonly object _gate = new object();
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer
        {
            MaxJsonLength = 1024 * 1024
        };

        public JsonFileStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("文件路径不能为空。", "filePath");
            }

            FilePath = Path.GetFullPath(filePath);
        }

        public string FilePath { get; private set; }

        public T Load()
        {
            lock (_gate)
            {
                if (!File.Exists(FilePath))
                {
                    return new T();
                }

                try
                {
                    string json = File.ReadAllText(FilePath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return new T();
                    }

                    return _serializer.Deserialize<T>(json) ?? new T();
                }
                catch (Exception ex)
                {
                    if (ex is OutOfMemoryException || ex is StackOverflowException)
                    {
                        throw;
                    }

                    // 损坏或版本不兼容的状态文件按“尚无数据”处理，应用仍然可以启动。
                    return new T();
                }
            }
        }

        public void Save(T value)
        {
            if (value == null)
            {
                throw new ArgumentNullException("value");
            }

            lock (_gate)
            {
                string json = _serializer.Serialize(value);
                AtomicFile.WriteAllText(FilePath, json);
            }
        }
    }
}
