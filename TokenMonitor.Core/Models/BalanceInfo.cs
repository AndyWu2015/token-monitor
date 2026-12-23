using System;
using System.Collections.Generic;

namespace TokenMonitor.Core.Models
{
    /// <summary>某个币种的最新余额。</summary>
    public sealed class BalanceInfo
    {
        public string Currency { get; set; }
        public decimal TotalBalance { get; set; }
        public decimal GrantedBalance { get; set; }
        public decimal ToppedUpBalance { get; set; }
    }

    /// <summary>一次 GET /user/balance 请求的结果。</summary>
    public sealed class BalanceSnapshot
    {
        public BalanceSnapshot()
        {
            Balances = new List<BalanceInfo>();
        }

        public bool IsAvailable { get; set; }
        public IList<BalanceInfo> Balances { get; set; }
        public DateTimeOffset FetchedAt { get; set; }
    }
}
