using System.Collections.Generic;

namespace TokenMonitor.Core.Models
{
    /// <summary>
    /// 一天内按币种保存的余额状态。该对象会原样持久化，重启后可以接着统计当天消耗。
    /// </summary>
    public sealed class DailyUsageState
    {
        public DailyUsageState()
        {
            Day = string.Empty;
            Currencies = new Dictionary<string, CurrencyUsageState>();
        }

        /// <summary>北京时间日期，格式 yyyy-MM-dd。</summary>
        public string Day { get; set; }

        /// <summary>币种（大写）到余额统计状态的映射。</summary>
        public Dictionary<string, CurrencyUsageState> Currencies { get; set; }
    }

    public sealed class CurrencyUsageState
    {
        /// <summary>当天首次观察到该币种时的总余额。</summary>
        public decimal StartingBalance { get; set; }

        /// <summary>上一次成功轮询时该币种的总余额。</summary>
        public decimal LastBalance { get; set; }

        /// <summary>当天累计的余额下降金额（只累计正向消耗）。</summary>
        public decimal Spent { get; set; }

        /// <summary>当天检测到的余额增加合计，通常是充值或赠金；不计入也不冲减 Spent。</summary>
        public decimal IgnoredIncreases { get; set; }

        /// <summary>最后一次成功更新的 UTC 时间，ISO 8601 格式。</summary>
        public string LastUpdatedUtc { get; set; }
    }
}
