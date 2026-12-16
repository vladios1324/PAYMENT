using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PaymentModule.Server.Models;
using UglyToad.PdfPig;

namespace PaymentModule.Server.Classes;

public class GigaChatService
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);

    private string? _cachedToken;
    private DateTimeOffset _tokenExpiresAt = DateTimeOffset.MinValue;

    public GigaChatService(IConfiguration config, IHttpClientFactory httpFactory)
    {
        _config = config;
        _httpFactory = httpFactory;
    }

    public async Task<string> AskAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
    {
        var model = _config["GigaChat:Model"] ?? "GigaChat";
        return await SendCompletionAsync(model, systemPrompt, userPrompt, null, ct);
    }

    public async Task<ParsedReceiptDto> ParseReceiptAsync(string filePath, string extension, CancellationToken ct = default)
    {
        const string systemPrompt =
            "Ты — система автоматического распознавания банковских чеков об оплате общежития (Сбербанк Онлайн, СБП и другие банки РФ). " +
            "Извлеки из чека ровно 4 поля и верни СТРОГО один JSON-объект без пояснений и без markdown-разметки:\n" +
            "{\n" +
            "  \"amount\": 4950.00,\n" +
            "  \"serviceRecipient\": \"ФИО получателя услуги или плательщика\",\n" +
            "  \"paymentPurpose\": \"Назначение платежа\",\n" +
            "  \"receiptNumber\": \"СУИП / СБП ID / УПНО\"\n" +
            "}\n" +
            "Правила:\n" +
            "- amount: число (итоговая сумма платежа в рублях, без символа валюты и пробелов, разделитель точка).\n" +
            "- serviceRecipient: возьми из поля «ФИО получателя услуги»; если его нет — из поля «Плательщик».\n" +
            "- paymentPurpose: точный текст из поля «Назначение платежа».\n" +
            "- receiptNumber: строго в следующем приоритете: 1) Идентификатор платежа (СУИП), 2) Идентификатор/номер операции СБП (СБП ID), 3) УПНО. " +
            "Если номер перенесён на следующую строку, обязательно объедини все символы без пробелов и не теряй последние цифры.\n" +
            "- Если какое-то текстовое поле отсутствует на чеке, укажи null.";

        string rawJson;
        var ext = extension.ToLowerInvariant();
        string? extractedPdfText = null;

        if (ext == ".pdf")
            extractedPdfText = TryExtractPdfText(filePath);

        if (!string.IsNullOrWhiteSpace(extractedPdfText) && extractedPdfText.Length >= 30)
        {
            var model = _config["GigaChat:Model"] ?? "GigaChat";
            var userPrompt = $"Распознай данные из следующего текста банковского чека и верни только JSON:\n\n{extractedPdfText}";
            rawJson = await SendCompletionAsync(model, systemPrompt, userPrompt, null, ct);
        }
        else
        {
            var fileId = await UploadFileAsync(filePath, ext, ct);
            var visionModel = _config["GigaChat:VisionModel"] ?? "GigaChat-Pro";
            var fallbackModel = _config["GigaChat:Model"] ?? "GigaChat";
            const string userPrompt = "Распознай данные с прикреплённого банковского чека и верни только JSON.";

            try
            {
                rawJson = await SendCompletionAsync(visionModel, systemPrompt, userPrompt, new List<string> { fileId }, ct);
            }
            catch
            {
                rawJson = await SendCompletionAsync(fallbackModel, systemPrompt, userPrompt, new List<string> { fileId }, ct);
            }
        }

        var parsed = ParseReceiptJson(rawJson);

        // Для PDF дополнительно сверяем номер чека (СУИП -> СБП ID -> УПНО), чтобы исключить обрезку перенесённых цифр
        if (!string.IsNullOrWhiteSpace(extractedPdfText))
        {
            var exactId = ExtractReceiptIdFromText(extractedPdfText);
            if (!string.IsNullOrWhiteSpace(exactId))
            {
                parsed = parsed with { ReceiptNumber = Truncate(exactId, 100) };
            }
        }

        return parsed;
    }

    private static string? TryExtractPdfText(string filePath)
    {
        try
        {
            using var document = PdfDocument.Open(filePath);
            var sb = new StringBuilder();

            foreach (var page in document.GetPages())
            {
                var words = page.GetWords().ToList();
                if (words.Count == 0)
                {
                    if (!string.IsNullOrWhiteSpace(page.Text))
                        sb.AppendLine(page.Text);
                    continue;
                }

                // Группируем слова в строки по вертикальной координате Y (сверху вниз)
                var lines = new List<(double Y, List<(double X, string Text)> Words)>();
                foreach (var w in words.OrderByDescending(w => w.BoundingBox.Bottom).ThenBy(w => w.BoundingBox.Left))
                {
                    var y = w.BoundingBox.Bottom;
                    var existing = lines.FirstOrDefault(l => Math.Abs(l.Y - y) < 3.5);
                    if (existing.Words is null)
                    {
                        lines.Add((y, new List<(double, string)> { (w.BoundingBox.Left, w.Text) }));
                    }
                    else
                    {
                        existing.Words.Add((w.BoundingBox.Left, w.Text));
                    }
                }

                foreach (var line in lines.OrderByDescending(l => l.Y))
                {
                    var lineText = string.Join(" ", line.Words.OrderBy(w => w.X).Select(w => w.Text));
                    sb.AppendLine(lineText);
                }
            }

            var text = sb.ToString().Trim();

            // Склеиваем длинные коды (например, УПНО/СБП ID), если хвост из 1–8 символов перенесён на следующую строку
            text = Regex.Replace(
                text,
                @"(?<=[0-9A-Za-z]{12,})\r?\n(?=[0-9A-Za-z]{1,8}(?:\r?\n|$))",
                "");

            return text;
        }
        catch
        {
            return null;
        }
    }

    private static string? ExtractReceiptIdFromText(string text)
    {
        var patterns = new[]
        {
            // 1. СУИП (Сбербанк и др.)
            @"(?:Идентификатор\s+платежа\s*\(СУИП\)|СУИП)\s*[:\-]?\s*([A-Za-z0-9\-]{6,64})",
            // 2. СБП ID / Номер операции СБП
            @"(?:Идентификатор\s+операции\s+(?:в\s+)?СБП|Номер\s+операции\s+(?:в\s+)?СБП|СБП\s*ID|ID\s*(?:операции\s+)?СБП)\s*[:\-]?\s*([A-Za-z0-9\-]{6,64})",
            // 3. УПНО (полностью, включая склеенный перенос)
            @"УПНО\s*[:\-]?\s*([0-9A-Za-z]{10,64})"
        };

        foreach (var pattern in patterns)
        {
            var m = Regex.Match(text, pattern, RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var val = Regex.Replace(m.Groups[1].Value, @"\s+", "").Trim();
                if (!string.IsNullOrWhiteSpace(val))
                    return val;
            }
        }

        return null;
    }

    private async Task<string> UploadFileAsync(string filePath, string ext, CancellationToken ct)
    {
        var token = await GetAccessTokenAsync(ct);
        var filesUrl = _config["GigaChat:FilesUrl"] ?? "https://gigachat.devices.sberbank.ru/api/v1/files";

        var contentType = ext switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        var client = _httpFactory.CreateClient("GigaChat");
        using var form = new MultipartFormDataContent();
        await using var fs = File.OpenRead(filePath);
        using var fileContent = new StreamContent(fs);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(fileContent, "file", Path.GetFileName(filePath));
        form.Add(new StringContent("general"), "purpose");

        using var req = new HttpRequestMessage(HttpMethod.Post, filesUrl);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = form;

        using var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Ошибка загрузки файла в GigaChat ({(int)resp.StatusCode}): {body}");

        using var doc = JsonDocument.Parse(body);
        var fileId = doc.RootElement.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(fileId))
            throw new InvalidOperationException("GigaChat не вернул идентификатор загруженного файла.");

        return fileId;
    }

    private async Task<string> SendCompletionAsync(
        string model,
        string systemPrompt,
        string userPrompt,
        List<string>? attachments,
        CancellationToken ct)
    {
        var token = await GetAccessTokenAsync(ct);
        var completionsUrl = _config["GigaChat:CompletionsUrl"]
            ?? "https://gigachat.devices.sberbank.ru/api/v1/chat/completions";

        var payload = new GigaChatRequest
        {
            Model = model,
            Stream = false,
            RepetitionPenalty = 1,
            Messages = new List<GigaChatMessage>
            {
                new() { Role = "system", Content = systemPrompt },
                new() { Role = "user", Content = userPrompt, Attachments = attachments }
            }
        };

        var client = _httpFactory.CreateClient("GigaChat");
        using var req = new HttpRequestMessage(HttpMethod.Post, completionsUrl);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GigaChat API вернул ошибку {(int)resp.StatusCode}: {body}");

        var parsed = JsonSerializer.Deserialize<GigaChatResponse>(body);
        var content = parsed?.Choices?.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(content))
            throw new InvalidOperationException("GigaChat вернул пустой ответ.");

        return content.Trim();
    }

    private static ParsedReceiptDto ParseReceiptJson(string rawResponse)
    {
        var cleaned = rawResponse.Trim();
        var match = Regex.Match(cleaned, @"\{[\s\S]*\}");
        if (!match.Success)
            throw new InvalidOperationException($"GigaChat вернул неожиданный формат при распознавании чека: {cleaned}");

        using var doc = JsonDocument.Parse(match.Value);
        var root = doc.RootElement;

        decimal amount = 0m;
        if (root.TryGetProperty("amount", out var amtEl))
        {
            if (amtEl.ValueKind == JsonValueKind.Number)
            {
                amtEl.TryGetDecimal(out amount);
            }
            else if (amtEl.ValueKind == JsonValueKind.String)
            {
                var s = (amtEl.GetString() ?? string.Empty)
                    .Replace("₽", "")
                    .Replace("руб.", "")
                    .Replace("руб", "")
                    .Replace("\u00A0", "")
                    .Replace(" ", "")
                    .Replace(',', '.')
                    .Trim();
                decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out amount);
            }
        }

        string? ReadStr(string prop)
        {
            if (!root.TryGetProperty(prop, out var el) || el.ValueKind == JsonValueKind.Null)
                return null;
            var val = el.ValueKind == JsonValueKind.String ? el.GetString() : el.ToString();
            return string.IsNullOrWhiteSpace(val) ? null : val.Trim();
        }

        var recipient = Truncate(ReadStr("serviceRecipient"), 255);
        var purpose = Truncate(ReadStr("paymentPurpose"), 300);
        var rawNumber = ReadStr("receiptNumber");
        var number = Truncate(rawNumber != null ? Regex.Replace(rawNumber, @"\s+", "") : null, 100);

        return new ParsedReceiptDto(amount, recipient, purpose, number);
    }

    private static string? Truncate(string? value, int maxLen) =>
        value != null && value.Length > maxLen ? value[..maxLen] : value;

    private async Task<string> GetAccessTokenAsync(CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(_cachedToken) && DateTimeOffset.UtcNow < _tokenExpiresAt)
            return _cachedToken;

        await _tokenLock.WaitAsync(ct);
        try
        {
            if (!string.IsNullOrWhiteSpace(_cachedToken) && DateTimeOffset.UtcNow < _tokenExpiresAt)
                return _cachedToken;

            var clientId = _config["GigaChat:ClientId"];
            var authKey = _config["GigaChat:AuthorizationKey"];
            var scope = _config["GigaChat:Scope"] ?? "GIGACHAT_API_PERS";
            var oauthUrl = _config["GigaChat:OAuthUrl"]
                ?? "https://ngw.devices.sberbank.ru:9443/api/v2/oauth";

            if (string.IsNullOrWhiteSpace(authKey))
                throw new InvalidOperationException("Не задан GigaChat:AuthorizationKey в appsettings.json.");

            var rqUid = !string.IsNullOrWhiteSpace(clientId) ? clientId : Guid.NewGuid().ToString();

            var client = _httpFactory.CreateClient("GigaChat");
            using var req = new HttpRequestMessage(HttpMethod.Post, oauthUrl);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Headers.Add("RqUID", rqUid);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", authKey);
            req.Content = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("scope", scope)
            });

            using var resp = await client.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Ошибка авторизации GigaChat ({(int)resp.StatusCode}): {body}");

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var accessToken = root.TryGetProperty("access_token", out var tokEl) ? tokEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(accessToken))
                throw new InvalidOperationException("Не удалось получить access_token от GigaChat.");

            DateTimeOffset expiresAt = DateTimeOffset.UtcNow.AddMinutes(25);
            if (root.TryGetProperty("expires_at", out var expEl))
            {
                if (expEl.ValueKind == JsonValueKind.Number && expEl.TryGetInt64(out var expMs))
                    expiresAt = DateTimeOffset.FromUnixTimeMilliseconds(expMs).AddSeconds(-60);
                else if (expEl.ValueKind == JsonValueKind.String && long.TryParse(expEl.GetString(), out var expMsStr))
                    expiresAt = DateTimeOffset.FromUnixTimeMilliseconds(expMsStr).AddSeconds(-60);
            }

            _cachedToken = accessToken;
            _tokenExpiresAt = expiresAt;
            return _cachedToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private sealed class GigaChatRequest
    {
        [JsonPropertyName("model")]
        public string Model { get; set; } = "GigaChat";

        [JsonPropertyName("messages")]
        public List<GigaChatMessage> Messages { get; set; } = new();

        [JsonPropertyName("stream")]
        public bool Stream { get; set; }

        [JsonPropertyName("repetition_penalty")]
        public int RepetitionPenalty { get; set; } = 1;
    }

    private sealed class GigaChatMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = "user";

        [JsonPropertyName("content")]
        public string Content { get; set; } = string.Empty;

        [JsonPropertyName("attachments")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Attachments { get; set; }
    }

    private sealed class GigaChatResponse
    {
        [JsonPropertyName("choices")]
        public List<GigaChatChoice>? Choices { get; set; }
    }

    private sealed class GigaChatChoice
    {
        [JsonPropertyName("message")]
        public GigaChatMessage? Message { get; set; }
    }
}