using System.Text.Json;
using T00;

namespace T01;

// Style directions and original styling ideas only. Never send screenshots or handles to Gemini.
internal static class Fashion
{
    public static readonly Listing Jeans = new(
        "https://shopee.vn/Quần-Jean-Nữ-Lưng-Cao-Ống-Suông-Rộng-Màu-Trắng-S1803_618-i.1564590253.27989187101",
        "quần jean trắng lưng cao ống suông rộng");
    private static readonly Dictionary<string, string[]> Phrases = new()
    {
        ["hook"] = [
            "mấy bà có nguyên tủ áo basic mà sáng nào cũng “mặc gì giờ” không 😭",
            "tủ toàn áo thun mà muốn đổi gió thì thử đổi màu quần trước nè 🤍",
            "mấy bà team áo thun đâu rồi, lưu 3 cách phối này nè 🫶"
        ],
        ["outfit"] = [
            "cùng một chiếc jean trắng ống suông, thử áo vàng bơ đi cà phê, sơ mi sọc xanh đi làm, tối đổi sang áo đen là có 3 set rồi á",
            "jean trắng ống suông + áo vàng bơ cho hôm đi chơi, sơ mi sọc xanh cho hôm đi làm, còn hôm lười nghĩ thì cứ áo đen thôi 🤍"
        ],
        ["end"] = ["mấy bà chấm set mấy?", "tui vote set áo vàng bơ, còn mấy bà?", "team sơ mi xanh hay team áo đen đây?"],
        ["facebook"] = [
            "Một chiếc quần jean trắng ống suông, ba cách phối. Bạn thích áo vàng bơ, sơ mi sọc xanh hay áo thun đen?",
            "Thử phối jean trắng ống suông với áo vàng bơ khi đi chơi hoặc sơ mi sọc xanh khi đi làm. Bạn chọn set nào?"
        ],
        ["intro"] = ["Gợi ý phối đồ với [SP].", "Một mẫu [SP] để bạn tham khảo."],
        ["reply"] = [
            "Nếu thích quần suông thì bạn thử xem mẫu jean trắng lưng cao này nha. Bạn hay phối với áo thun hay sơ mi?",
            "Bạn thử phối jean trắng ống suông với áo thun đen xem sao. Nhớ đối chiếu bảng size của shop trước nha."
        ],
        ["disclosure"] = ["Link tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua link."],
    };

    public static JsonTask Request(Listing item)
    {
        if (item != Jeans) throw new InvalidDataException();
        return new($"""
            Write one Vietnamese Threads outfit post by combining a friendly casual hook, outfit ideas
            and an engaging end question from the schema. Choose complementary lines with no repeated
            questions. Also provide the Facebook version, intro, disclosure and a reply draft for
            “Mình tìm quần suông để phối áo thun, có gợi ý nào không?”.
            Verified listing title: {item.Title}. [SP] is inserted locally. Only suggest outfit ideas,
            never imply purchases, discounts, authenticity, stock, health effects or additional features.
            """, JsonSerializer.SerializeToElement(new
        {
            type = "object", additionalProperties = false, required = Phrases.Keys.ToArray(),
            properties = Phrases.ToDictionary(x => x.Key, x => new { type = "string", @enum = x.Value })
        }), 1536);
    }

    public static Draft Validate(JsonElement obj)
    {
        if (obj.EnumerateObject().Count() != Phrases.Count) throw new InvalidDataException();
        string Get(string name)
        {
            var s = obj.GetProperty(name).GetString() ?? "";
            if (!Phrases[name].Contains(s)) throw new InvalidDataException();
            return s.Replace("[SP]", Jeans.Title);
        }
        return new($"{Get("hook")}\n{Get("outfit")}. {Get("end")}",
            Get("facebook"), Get("intro"), Get("disclosure"), Get("reply"));
    }
}
