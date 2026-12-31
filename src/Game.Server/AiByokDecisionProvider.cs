using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Game.Core;

namespace Game.Server
{
    /// <summary>
    /// OpenAI 相容 HTTP 決策器。金鑰只從環境變數或行程內設定讀取，絕不寫死。
    /// 缺金鑰、逾時或錯誤時由 FallbackDecisionProvider 改走 LocalAuto。
    /// </summary>
    public sealed class AiByokDecisionProvider : IDecisionProvider
    {
        private readonly HttpClient _http;
        private readonly string? _apiKey;
        private readonly string _baseUrl;
        private readonly string _model;

        public AiByokDecisionProvider(HttpClient http, string? apiKey, string? baseUrl, string? model)
        {
            _http = http;
            _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;
            _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.TrimEnd('/');
            _model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model;
        }

        public ControlMode Mode => ControlMode.AiByok;

        public bool HasKey => _apiKey != null;

        public ActionCommand Decide(DecisionContext context)
        {
            if (_apiKey == null)
            {
                throw new InvalidOperationException("未設定 API 金鑰");
            }

            var prompt = BuildPrompt(context);
            using var req = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/chat/completions");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            var body = new
            {
                model = _model,
                temperature = 0.2,
                messages = new object[]
                {
                    new { role = "system", content = "You are a dungeon tactics assistant. Return only JSON: {\"type\":\"kill\",\"target\":\"goblin\"}. type must be an English game command verb." },
                    new { role = "user", content = prompt }
                }
            };
            req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var resp = _http.Send(req, cts.Token);
            resp.EnsureSuccessStatusCode();
            var json = resp.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult();
            var content = ExtractContent(json);
            return ActionCommandJson.ParseLoose(content);
        }

        private static string BuildPrompt(DecisionContext ctx)
        {
            var sb = new StringBuilder();
            sb.Append("玩家 ").Append(ctx.PlayerName)
                .Append(" HP ").Append(ctx.Hp).Append('/').Append(ctx.MaxHp)
                .Append(" 區域 ").Append(ctx.Area)
                .Append(" 座標 ").Append(ctx.X).Append(',').Append(ctx.Y)
                .Append(" 戰鬥中=").Append(ctx.InBattle);
            if (ctx.InBattle && ctx.Battle != null)
            {
                foreach (var unit in ctx.Battle.Units)
                {
                    sb.Append('\n').Append(unit.DisplayName).Append(" HP ").Append(unit.Hp).Append('/').Append(unit.MaxHp);
                }
            }

            sb.Append("\nChoose one legal English command.");
            return sb.ToString();
        }

        private static string ExtractContent(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var msg = choices[0].GetProperty("message");
                if (msg.TryGetProperty("content", out var content))
                {
                    return content.GetString() ?? "";
                }
            }

            return json;
        }
    }
}
