using System;
using System.Collections.Generic;
using System.Globalization;
using TokenMonitor.Core.Models;

namespace TokenMonitor.Core.Services
{
    public sealed class UsageUpdate
    {
        public string Day { get; set; }
        public bool WasReset { get; set; }
    }

    /// <summary>
    /// 通过相邻两次余额的差值估算消耗：
    /// 余额下降计入今日消耗；余额上升视为充值/赠金增加，不冲减已经累计的消耗。
    /// 状态由调用方保存，因此应用重启后仍能接着统计同一个自然日。
    /// </summary>
    public static class DailyUsageTracker
    {
        private static readonly TimeSpan BeijingOffset = TimeSpan.FromHours(8);

        public static string GetDayKey(DateTimeOffset localTime)
        {
            return localTime.ToOffset(BeijingOffset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        public static UsageUpdate Apply(DailyUsageState state, BalanceSnapshot snapshot, DateTimeOffset now)
        {
            if (state == null)
            {
                throw new ArgumentNullException("state");
            }

            if (snapshot == null)
            {
                throw new ArgumentNullException("snapshot");
            }

            if (snapshot.Balances == null)
            {
                throw new ArgumentException("余额快照缺少币种列表。", "snapshot");
            }

            if (state.Currencies == null)
            {
                state.Currencies = new Dictionary<string, CurrencyUsageState>();
            }

            string today = GetDayKey(now);
            bool wasReset = !string.Equals(state.Day, today, StringComparison.Ordinal);
            if (wasReset)
            {
                state.Day = today;
                state.Currencies = new Dictionary<string, CurrencyUsageState>();
            }

            string updatedAt = now.UtcDateTime.ToString("o", CultureInfo.InvariantCulture);
            HashSet<string> seenCurrencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BalanceInfo balance in snapshot.Balances)
            {
                if (balance == null || string.IsNullOrWhiteSpace(balance.Currency))
                {
                    throw new InvalidOperationException("余额快照中存在空的币种。");
                }

                string currency = balance.Currency.Trim().ToUpperInvariant();
                if (!seenCurrencies.Add(currency))
                {
                    throw new InvalidOperationException("余额快照中存在重复币种：" + currency + "。");
                }

                CurrencyUsageState currencyState;
                if (!state.Currencies.TryGetValue(currency, out currencyState))
                {
                    state.Currencies[currency] = new CurrencyUsageState
                    {
                        StartingBalance = balance.TotalBalance,
                        LastBalance = balance.TotalBalance,
                        Spent = 0m,
                        IgnoredIncreases = 0m,
                        LastUpdatedUtc = updatedAt
                    };
                    continue;
                }

                decimal change = currencyState.LastBalance - balance.TotalBalance;
                if (change > 0m)
                {
                    currencyState.Spent += change;
                }
                else if (change < 0m)
                {
                    currencyState.IgnoredIncreases += -change;
                }

                currencyState.LastBalance = balance.TotalBalance;
                currencyState.LastUpdatedUtc = updatedAt;
            }

            return new UsageUpdate { Day = today, WasReset = wasReset };
        }
    }
}
