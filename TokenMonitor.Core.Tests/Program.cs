using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TokenMonitor.Core.Models;
using TokenMonitor.Core.Services;

namespace TokenMonitor.Core.Tests
{
    internal static class Program
    {
        private static int _passed;

        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                Run("首次轮询建立基准，消耗为 0", TestFirstPollEstablishesBaseline);
                Run("余额连续下降会累计为今日消耗", TestDecreasingBalanceAccumulatesSpent);
                Run("余额上升视为充值，不冲减已消费金额", TestRechargeIsIgnored);
                Run("同一自然日重启后继续累计", TestSameDayRestartContinues);
                Run("北京时间零点后重置基准", TestNewDayResetsBaseline);
                Run("多个币种分别统计", TestCurrenciesAreIndependent);
                Run("新出现的币种从当前余额开始统计", TestNewCurrencyStartsAtCurrentBalance);
                Run("状态文件可以保存并读回", TestStatePersistsAndReloads);
                Run("损坏的状态文件不会导致崩溃", TestCorruptStateFallsBackToEmpty);
                Run("余额接口响应的解析和鉴权头", TestBalanceApiSuccess);
                Run("余额接口 401 显示明确错误", TestBalanceApiUnauthorized);
                Run("余额接口异常 JSON 显示格式错误", TestBalanceApiMalformedJson);
                Run("余额接口空列表显示缺少余额", TestBalanceApiEmptyList);
                Run("TOKENMONITOR_DATA_DIR 可以把状态文件重定向到临时目录", TestDataDirectoryOverride);

                Console.WriteLine();
                Console.WriteLine("全部通过：" + _passed + " 项测试。");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("测试失败：" + ex);
                return 1;
            }
        }

        private static void Run(string name, Action test)
        {
            test();
            _passed++;
            Console.WriteLine("[PASS] " + name);
        }

        private static DateTimeOffset Beijing(int year, int month, int day, int hour, int minute)
        {
            return new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(8));
        }

        private static BalanceInfo Money(string currency, decimal total)
        {
            return new BalanceInfo
            {
                Currency = currency,
                TotalBalance = total,
                GrantedBalance = 0m,
                ToppedUpBalance = total
            };
        }

        private static BalanceSnapshot Snapshot(params BalanceInfo[] balances)
        {
            return new BalanceSnapshot
            {
                IsAvailable = true,
                Balances = new List<BalanceInfo>(balances),
                FetchedAt = DateTimeOffset.Now
            };
        }

        private static void AssertTrue(bool condition, string message)
        {
            if (!condition)
            {
                throw new Exception("断言失败：" + message);
            }
        }

        private static void AssertEqual<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new Exception("断言失败：" + message + "，期望 " + expected + "，实际 " + actual);
            }
        }

        private static void TestFirstPollEstablishesBaseline()
        {
            DailyUsageState state = new DailyUsageState();
            UsageUpdate update = DailyUsageTracker.Apply(
                state, Snapshot(Money("cny", 100.25m)), Beijing(2026, 12, 23, 10, 0));

            CurrencyUsageState cny = state.Currencies["CNY"];
            AssertTrue(update.WasReset, "首日应标记为重置");
            AssertEqual("2026-12-23", state.Day, "日期键");
            AssertEqual(100.25m, cny.StartingBalance, "基准余额");
            AssertEqual(100.25m, cny.LastBalance, "最新余额");
            AssertEqual(0m, cny.Spent, "首次消耗");
        }

        private static void TestDecreasingBalanceAccumulatesSpent()
        {
            DailyUsageState state = new DailyUsageState();
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 100m)), Beijing(2026, 12, 23, 10, 0));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 98.75m)), Beijing(2026, 12, 23, 10, 1));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 97.50m)), Beijing(2026, 12, 23, 10, 2));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 97.50m)), Beijing(2026, 12, 23, 10, 3));

            CurrencyUsageState cny = state.Currencies["CNY"];
            AssertEqual(2.50m, cny.Spent, "累计消耗");
            AssertEqual(97.50m, cny.LastBalance, "最新余额");
            AssertEqual(0m, cny.IgnoredIncreases, "没有余额增加");
        }

        private static void TestRechargeIsIgnored()
        {
            DailyUsageState state = new DailyUsageState();
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 100m)), Beijing(2026, 12, 23, 10, 0));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 95m)), Beijing(2026, 12, 23, 10, 1));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 195m)), Beijing(2026, 12, 23, 10, 2));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 193m)), Beijing(2026, 12, 23, 10, 3));

            CurrencyUsageState cny = state.Currencies["CNY"];
            AssertEqual(7m, cny.Spent, "充值不应减少已消费金额");
            AssertEqual(100m, cny.IgnoredIncreases, "忽略的余额增加");
            AssertEqual(193m, cny.LastBalance, "最新余额");
            AssertEqual(100m, cny.StartingBalance, "基准保持不变");
        }

        private static void TestSameDayRestartContinues()
        {
            string directory = Path.Combine(Path.GetTempPath(), "TokenMonitorTests-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "today-usage.json");
            try
            {
                DailyUsageState state = new DailyUsageState();
                DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 100m)), Beijing(2026, 12, 23, 9, 0));
                DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 98m)), Beijing(2026, 12, 23, 9, 1));
                JsonFileStore<DailyUsageState> store = new JsonFileStore<DailyUsageState>(path);
                store.Save(state);

                // 模拟进程重启：从文件重新读取状态。
                DailyUsageState reloaded = store.Load();
                DailyUsageTracker.Apply(reloaded, Snapshot(Money("CNY", 97m)), Beijing(2026, 12, 23, 9, 2));

                CurrencyUsageState cny = reloaded.Currencies["CNY"];
                AssertEqual(100m, cny.StartingBalance, "重启后沿用当天基准");
                AssertEqual(3m, cny.Spent, "重启后继续累计");
                AssertEqual("2026-12-23", reloaded.Day, "日期保持不变");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void TestNewDayResetsBaseline()
        {
            DailyUsageState state = new DailyUsageState();
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 100m)), Beijing(2026, 12, 23, 23, 59));
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 99m)), Beijing(2026, 12, 23, 23, 59));
            AssertEqual(1m, state.Currencies["CNY"].Spent, "前一天消耗");

            UsageUpdate update = DailyUsageTracker.Apply(
                state, Snapshot(Money("CNY", 120m)), Beijing(2026, 12, 24, 0, 1));

            CurrencyUsageState cny = state.Currencies["CNY"];
            AssertTrue(update.WasReset, "跨日应重置");
            AssertEqual("2026-12-24", state.Day, "新日期键");
            AssertEqual(120m, cny.StartingBalance, "新的一天以当前余额为基准");
            AssertEqual(0m, cny.Spent, "新的一天消耗清零");
            AssertEqual(0m, cny.IgnoredIncreases, "新的一天忽略增加清零");
            AssertEqual(
                "2026-12-24",
                DailyUsageTracker.GetDayKey(new DateTimeOffset(2026, 12, 23, 16, 30, 0, TimeSpan.Zero)),
                "UTC 16:30 对应北京时间次日");
        }

        private static void TestCurrenciesAreIndependent()
        {
            DailyUsageState state = new DailyUsageState();
            DailyUsageTracker.Apply(
                state, Snapshot(Money("CNY", 100m), Money("USD", 20m)), Beijing(2026, 12, 23, 10, 0));
            DailyUsageTracker.Apply(
                state, Snapshot(Money("CNY", 99m), Money("USD", 19m)), Beijing(2026, 12, 23, 10, 1));

            AssertEqual(1m, state.Currencies["CNY"].Spent, "CNY 消耗");
            AssertEqual(1m, state.Currencies["USD"].Spent, "USD 消耗");
            AssertEqual(99m, state.Currencies["CNY"].LastBalance, "CNY 余额");
            AssertEqual(19m, state.Currencies["USD"].LastBalance, "USD 余额");
        }

        private static void TestNewCurrencyStartsAtCurrentBalance()
        {
            DailyUsageState state = new DailyUsageState();
            DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 100m)), Beijing(2026, 12, 23, 10, 0));
            DailyUsageTracker.Apply(
                state, Snapshot(Money("CNY", 99m), Money("USD", 20m)), Beijing(2026, 12, 23, 10, 1));

            AssertEqual(1m, state.Currencies["CNY"].Spent, "CNY 继续累计");
            AssertEqual(20m, state.Currencies["USD"].StartingBalance, "USD 当前余额成为基准");
            AssertEqual(0m, state.Currencies["USD"].Spent, "USD 新币种从 0 开始");
        }

        private static void TestStatePersistsAndReloads()
        {
            string directory = Path.Combine(Path.GetTempPath(), "TokenMonitorTests-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "state.json");
            try
            {
                DailyUsageState state = new DailyUsageState();
                DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 100.1234m)), Beijing(2026, 12, 23, 10, 0));
                DailyUsageTracker.Apply(state, Snapshot(Money("CNY", 99.0001m)), Beijing(2026, 12, 23, 10, 1));
                JsonFileStore<DailyUsageState> store = new JsonFileStore<DailyUsageState>(path);
                store.Save(state);

                DailyUsageState loaded = store.Load();
                AssertEqual("2026-12-23", loaded.Day, "日期");
                AssertEqual(1.1233m, loaded.Currencies["CNY"].Spent, "小数精度");
                AssertEqual(100.1234m, loaded.Currencies["CNY"].StartingBalance, "基准");
                AssertTrue(File.Exists(path), "状态文件存在");
                AssertEqual(1, Directory.GetFiles(directory).Length, "保存后不留下临时文件");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void TestCorruptStateFallsBackToEmpty()
        {
            string directory = Path.Combine(Path.GetTempPath(), "TokenMonitorTests-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "state.json");
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(path, "{ this is not valid json");
                DailyUsageState loaded = new JsonFileStore<DailyUsageState>(path).Load();
                AssertTrue(loaded != null, "返回空状态对象");
                AssertEqual(string.Empty, loaded.Day, "损坏文件不保留日期");
                AssertEqual(0, loaded.Currencies.Count, "损坏文件不保留币种");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static void TestBalanceApiSuccess()
        {
            string lastAuthorization = null;
            string lastUri = null;
            StubHandler handler = new StubHandler(request =>
            {
                lastAuthorization = request.Headers.Authorization == null ? null : request.Headers.Authorization.ToString();
                lastUri = request.RequestUri.ToString();
                return JsonResponse(HttpStatusCode.OK,
                    "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"cny\",\"total_balance\":\"110.25\",\"granted_balance\":\"10.00\",\"topped_up_balance\":\"100.25\"}]}");
            });

            using (BalanceApiClient client = new BalanceApiClient(handler, BalanceApiClient.DefaultEndpoint))
            {
                BalanceSnapshot snapshot = client.GetBalanceAsync("  sk-test-key  ").GetAwaiter().GetResult();
                AssertEqual("Bearer sk-test-key", lastAuthorization, "Authorization 头");
                AssertEqual("https://api.deepseek.com/user/balance", lastUri, "请求地址");
                AssertTrue(snapshot.IsAvailable, "is_available");
                AssertEqual(1, snapshot.Balances.Count, "币种数量");
                AssertEqual("CNY", snapshot.Balances[0].Currency, "币种规范化");
                AssertEqual(110.25m, snapshot.Balances[0].TotalBalance, "总余额");
                AssertEqual(10.00m, snapshot.Balances[0].GrantedBalance, "赠金");
                AssertEqual(100.25m, snapshot.Balances[0].ToppedUpBalance, "充值余额");
            }
        }

        private static void TestBalanceApiUnauthorized()
        {
            StubHandler handler = new StubHandler(request =>
                JsonResponse(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"Authentication Fails\"}}"));
            using (BalanceApiClient client = new BalanceApiClient(handler, BalanceApiClient.DefaultEndpoint))
            {
                BalanceApiException error = ExpectBalanceApiException(
                    () => client.GetBalanceAsync("sk-invalid").GetAwaiter().GetResult());
                AssertEqual(401, error.StatusCode.GetValueOrDefault(), "状态码");
                AssertTrue(error.Message.Contains("API Key 无效"), "提示包含 Key 无效");
                AssertTrue(!error.Message.Contains("sk-invalid"), "错误信息不能泄露 Key");
            }
        }

        private static void TestBalanceApiMalformedJson()
        {
            StubHandler handler = new StubHandler(request =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{not valid json", Encoding.UTF8, "application/json")
                });
            using (BalanceApiClient client = new BalanceApiClient(handler, BalanceApiClient.DefaultEndpoint))
            {
                BalanceApiException error = ExpectBalanceApiException(
                    () => client.GetBalanceAsync("sk-test").GetAwaiter().GetResult());
                AssertTrue(error.Message.Contains("无法解析"), "提示格式错误");
            }
        }

        private static void TestBalanceApiEmptyList()
        {
            StubHandler handler = new StubHandler(request =>
                JsonResponse(HttpStatusCode.OK, "{\"is_available\":true,\"balance_infos\":[]}"));
            using (BalanceApiClient client = new BalanceApiClient(handler, BalanceApiClient.DefaultEndpoint))
            {
                BalanceApiException error = ExpectBalanceApiException(
                    () => client.GetBalanceAsync("sk-test").GetAwaiter().GetResult());
                AssertTrue(error.Message.Contains("没有返回任何币种"), "提示空余额");
            }
        }

        private static void TestDataDirectoryOverride()
        {
            const string variableName = "TOKENMONITOR_DATA_DIR";
            string originalValue = Environment.GetEnvironmentVariable(variableName);
            string temporaryDirectory = Path.Combine(Path.GetTempPath(), "TokenMonitorPathTests-" + Guid.NewGuid().ToString("N"));
            try
            {
                Environment.SetEnvironmentVariable(variableName, temporaryDirectory, EnvironmentVariableTarget.Process);
                string expected = Path.GetFullPath(temporaryDirectory);
                AssertEqual(expected, AppPaths.DataDirectory, "数据目录重定向");
                AssertEqual(Path.Combine(expected, "settings.json"), AppPaths.SettingsFile, "设置文件位置");
                AssertEqual(Path.Combine(expected, "today-usage.json"), AppPaths.StateFile, "状态文件位置");
                AssertEqual(Path.Combine(expected, "api-key.dat"), AppPaths.CredentialFile, "凭据文件位置");
            }
            finally
            {
                Environment.SetEnvironmentVariable(variableName, originalValue, EnvironmentVariableTarget.Process);
            }
        }

        private static BalanceApiException ExpectBalanceApiException(Action action)
        {
            try
            {
                action();
            }
            catch (BalanceApiException ex)
            {
                return ex;
            }

            throw new Exception("期望抛出 BalanceApiException，但实际没有异常。");
        }

        private static HttpResponseMessage JsonResponse(HttpStatusCode code, string json)
        {
            return new HttpResponseMessage(code)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

            public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            {
                _respond = respond;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(_respond(request));
            }
        }
    }
}
