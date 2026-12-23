using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using TokenMonitor.Core.Models;

namespace TokenMonitor.Core.Services
{
    public sealed class BalanceApiException : Exception
    {
        public BalanceApiException(string message, int? statusCode = null, Exception innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
        }

        public int? StatusCode { get; private set; }
    }

    /// <summary>调用 DeepSeek 官方余额接口并解析响应，不会记录或输出 API Key。</summary>
    public sealed class BalanceApiClient : IDisposable
    {
        public static readonly Uri DefaultEndpoint = new Uri("https://api.deepseek.com/user/balance");
        private readonly HttpClient _httpClient;
        private readonly Uri _endpoint;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer
        {
            MaxJsonLength = 1024 * 1024
        };

        public BalanceApiClient()
            : this(new HttpClient(), DefaultEndpoint)
        {
        }

        /// <summary>供测试注入自定义 HttpMessageHandler 和地址。</summary>
        public BalanceApiClient(HttpMessageHandler handler, Uri endpoint)
            : this(new HttpClient(handler ?? throw new ArgumentNullException("handler")), endpoint)
        {
        }

        private BalanceApiClient(HttpClient httpClient, Uri endpoint)
        {
            _httpClient = httpClient;
            _endpoint = endpoint ?? DefaultEndpoint;
            _httpClient.Timeout = TimeSpan.FromSeconds(15);
        }

        public async Task<BalanceSnapshot> GetBalanceAsync(string apiKey, CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new ArgumentException("API Key 不能为空。", "apiKey");
            }

            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, _endpoint))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                request.Headers.TryAddWithoutValidation("User-Agent", "TokenMonitor/1.0");

                HttpResponseMessage response;
                try
                {
                    response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new BalanceApiException("余额查询超时，请检查网络连接。", null, ex);
                }
                catch (HttpRequestException ex)
                {
                    throw new BalanceApiException("无法连接 DeepSeek 余额接口，请检查网络连接。", null, ex);
                }

                using (response)
                {
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new BalanceApiException(FormatHttpError(response.StatusCode), (int)response.StatusCode);
                    }

                    string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return ParseResponse(body);
                }
            }
        }

        private BalanceSnapshot ParseResponse(string body)
        {
            RawBalanceResponse raw;
            try
            {
                raw = _serializer.Deserialize<RawBalanceResponse>(body);
            }
            catch (Exception ex)
            {
                throw new BalanceApiException("余额接口返回的数据格式无法解析。", null, ex);
            }

            if (raw == null || raw.balance_infos == null)
            {
                throw new BalanceApiException("余额接口返回的数据缺少 balance_infos。");
            }

            List<BalanceInfo> balances = new List<BalanceInfo>();
            HashSet<string> seenCurrencies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RawBalanceInfo rawBalance in raw.balance_infos)
            {
                if (rawBalance == null || string.IsNullOrWhiteSpace(rawBalance.currency))
                {
                    throw new BalanceApiException("余额接口返回了空的币种信息。");
                }

                string currency = rawBalance.currency.Trim().ToUpperInvariant();
                if (!seenCurrencies.Add(currency))
                {
                    throw new BalanceApiException("余额接口返回了重复的币种：" + currency + "。");
                }

                balances.Add(new BalanceInfo
                {
                    Currency = currency,
                    TotalBalance = ParseAmount(rawBalance.total_balance, "total_balance"),
                    GrantedBalance = ParseOptionalAmount(rawBalance.granted_balance),
                    ToppedUpBalance = ParseOptionalAmount(rawBalance.topped_up_balance)
                });
            }

            if (balances.Count == 0)
            {
                throw new BalanceApiException("余额接口没有返回任何币种余额。");
            }

            return new BalanceSnapshot
            {
                IsAvailable = raw.is_available,
                Balances = balances,
                FetchedAt = DateTimeOffset.Now
            };
        }

        private static decimal ParseAmount(string value, string fieldName)
        {
            decimal amount;
            if (string.IsNullOrWhiteSpace(value)
                || !decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
            {
                throw new BalanceApiException("余额接口返回的 " + fieldName + " 不是有效数字。");
            }

            return amount;
        }

        private static decimal ParseOptionalAmount(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return 0m;
            }

            return ParseAmount(value, "balance");
        }

        private static string FormatHttpError(System.Net.HttpStatusCode statusCode)
        {
            int code = (int)statusCode;
            switch (code)
            {
                case 401:
                    return "API Key 无效或已失效（HTTP 401）。";
                case 403:
                    return "该 API Key 无权查询余额（HTTP 403）。";
                case 429:
                    return "请求过于频繁（HTTP 429），稍后会自动重试。";
                default:
                    if (code >= 500)
                    {
                        return "DeepSeek 服务暂时不可用（HTTP " + code + "），稍后会自动重试。";
                    }

                    return "余额查询失败（HTTP " + code + "）。";
            }
        }

        public void Dispose()
        {
            _httpClient.Dispose();
        }
    }

    // JavaScriptSerializer 按属性名匹配 JSON 字段，因此这里保留接口的 snake_case 名称。
    public sealed class RawBalanceResponse
    {
        public bool is_available { get; set; }
        public List<RawBalanceInfo> balance_infos { get; set; }
    }

    public sealed class RawBalanceInfo
    {
        public string currency { get; set; }
        public string total_balance { get; set; }
        public string granted_balance { get; set; }
        public string topped_up_balance { get; set; }
    }
}
