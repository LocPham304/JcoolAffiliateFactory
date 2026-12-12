using System.Text.Json;
using T00;

namespace T01;

internal sealed record Draft(string Threads, string Facebook, string Intro, string Disclosure, string Reply)
{
    public string WithDisclosure(string text) => $"{text}\n{Disclosure}";
}

internal static class Drafts
{
    public const string Disclosure = "Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua liên kết.";
    // Gemini composes approved fragments. Each added factual phrase comes from a reviewed title.
    private static readonly string[] Fields =
        ["intent", "match", "threads", "facebook", "intro", "disclosure", "reply", "hook", "question"];
    private static readonly Dictionary<string, string[]> Options = new()
    {
        ["threads"] = ["Bạn nghĩ sao về [SP]?", "Thử thêm [SP] vào danh sách để so sánh nhé.", "Một gợi ý cho bạn là [SP]."],
        ["facebook"] = ["Nếu bạn đang cân nhắc vài lựa chọn, hãy xem thêm [SP].",
            "Trước khi quyết định, bạn có thể tham khảo [SP].", "Gợi ý để bạn so sánh hôm nay là [SP]."],
        ["intro"] = ["Sản phẩm được giới thiệu là [SP].", "Gợi ý hôm nay là [SP].", "Bạn có thể tham khảo [SP]."],
        ["disclosure"] = [Disclosure],
        ["reply"] = ["Bạn thử xem [SP] nhé.", "Theo nhu cầu bạn vừa nêu, mình gợi ý [SP].",
            "Bạn có thể cân nhắc [SP] rồi đối chiếu thêm với yêu cầu của mình."]
    };

    private static readonly string[][] Hooks =
    [
        ["Đang sắp xếp lại tủ đồ?", "Đến lúc chọn móc treo quần áo rồi nhỉ?"],
        ["Bạn thích dùng chuột không dây?", "Đang tìm chuột cho góc làm việc?"],
        ["Bạn hay mang nước theo khi ra ngoài?", "Đang tìm bình nước 500 ml?"]
    ];
    private static readonly string[][] Questions =
    [
        ["Bạn định treo loại quần áo nào?", "Bạn muốn tìm móc cho áo hay cho quần?"],
        ["Bạn dùng máy tính ở nhà hay mang theo đi làm?", "Bạn còn yêu cầu nào về cách kết nối không?"],
        ["Bạn muốn mang bình đi làm hay đi học?", "Ngoài dung tích, bạn còn ưu tiên điều gì?"]
    ];

    public static JsonTask Request(Listing[] products, IOpportunitySource source)
    {
        if (products.Length != Catalog.Products.Length || products.Where((p, i) =>
            p.Title != Catalog.Products[i].Title || new Uri(p.Url) != new Uri(Catalog.Products[i].Url)).Any())
            throw new InvalidDataException("Unreviewed metadata.");

        static object Pick(params string[] choices) => new { type = "string", @enum = choices };
        static object Row() => new
        {
            type = "object", additionalProperties = false, required = Fields,
            properties = new
            {
                intent = Pick("shopping", "other"),
                match = new { type = "integer", @enum = new[] { 0, 1, 2, 3 } },
                threads = Pick(Options["threads"]), facebook = Pick(Options["facebook"]),
                intro = Pick(Options["intro"]), disclosure = Pick(Options["disclosure"]), reply = Pick(Options["reply"]),
                hook = Pick(Hooks.SelectMany(x => x).ToArray()),
                question = Pick(Questions.SelectMany(x => x).ToArray())
            }
        };
        var schema = JsonSerializer.SerializeToElement(new
        {
            type = "object", additionalProperties = false, required = new[] { "one", "two", "three", "ignore" },
            properties = new { one = Row(), two = Row(), three = Row(), ignore = Pick("shopping", "other") }
        });
        return new($"""
            For each of the first three Vietnamese questions in order (one, two, three), classify shopping
            intent, match the product by ID (0 for no match), and compose a Vietnamese content kit using
            the schema. For the fourth question return just the intent in ignore.
            Products: {JsonSerializer.Serialize(products.Select((p, i) => new { id = i+1, title = p.Title }).Reverse())}
            Questions: {JsonSerializer.Serialize(source.Questions)}
            Pick the best contextual hook, the conversational Threads line, the Facebook recommendation,
            a short introduction, disclosure, a personal reply draft and a useful follow-up question.
            Vary wording across products. Use only phrases for the matching product. [SP] stands for its title.
            Never infer authenticity, discounts, experience, specifications, health benefits or stock.
            """, schema, 3072);
    }

    public static Draft[] Validate(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 4 ||
            root.GetProperty("ignore").GetString() != "other") throw new AiError("Rejected non-shopping classification.");
        return new[] { "one", "two", "three" }.Select((key, i) =>
        {
            var item = root.GetProperty(key);
            if (item.EnumerateObject().Count() != Fields.Length ||
                item.GetProperty("intent").GetString() != "shopping" || item.GetProperty("match").GetInt32() != i + 1)
                throw new AiError($"Rejected row {i + 1} intent or match.");
            string Render(string field, string[]? approved = null)
            {
                var text = item.GetProperty(field).GetString() ?? "";
                if (!(approved ?? Options[field]).Contains(text))
                    throw new AiError($"Rejected row {i + 1} {field} wording.");
                return text.Replace("[SP]", Catalog.Products[i].Title, StringComparison.Ordinal);
            }
            var hook = Render("hook", Hooks[i]);
            var question = Render("question", Questions[i]);
            return new Draft($"{hook} {Render("threads")}", $"{Render("facebook")} {question}",
                Render("intro"), Render("disclosure"), $"{Render("reply")} {question}");
        }).ToArray();
    }

    public static async Task<T> GenerateAsync<T>(Vault vault, JsonTask job, Func<JsonElement, T> validate, CancellationToken ct)
    {
        var limits = vault.State.Model?.Limits;
        if (limits is null || limits.DailyCalls > 20 || limits.DailyTokens > 50000)
            throw new AiError("Run T00 setup with a verified Free Tier model and limits <= 20 and 50000.");
        using var provider = new GeminiProvider(vault, TimeProvider.System);
        var engine = new AiEngine(provider, vault, TimeProvider.System);
        var result = await engine.DraftAsync(job, el => validate(el), ct);
        return validate(result);
    }
}
