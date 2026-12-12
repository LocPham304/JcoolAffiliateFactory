using System.Globalization;
using System.Text;
using T00;
using T01;

Console.OutputEncoding = Encoding.UTF8;
using var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
var ct = cancel.Token;
var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "JcoolAffiliateFactory");
var socialPath = Path.Combine(root, "T01");
var media = new ProductMedia(socialPath);
try
{
    if (args is not [var command]) return Help();
    switch (command)
    {
        case "import":
            var item = new ManualAffiliate().Import(new Listing(
                Ask("URL sản phẩm") ?? "", Ask("Tên"), Ask("URL ảnh"),
                Ask("URL đã chuyển"), Amount("Hoa hồng %"), Amount("Ước tính VND")));
            Console.WriteLine($"MANUAL ONLY | {new Uri(item.Url).IdnHost} | tên {Known(item.Title)} | ảnh {Known(item.Image)}" +
                $" | URL chuyển {Known(item.Converted)} | % {Known(item.Percentage)} | VND {Known(item.EstimateVnd)}");
            Console.WriteLine("Chỉ trong bộ nhớ. Chưa xác nhận quyền quảng bá hoặc hoa hồng.");
            break;
        case "media":
            var gallery = media.Resolve(Ask("URL gốc đầy đủ của sản phẩm") ?? "", ct);
            Console.WriteLine(gallery.Description);
            Console.WriteLine(Path.GetDirectoryName(gallery.Files[0]));
            break;
        case "fashion":
            using (var vault = new Vault(Path.Combine(root, "T00")))
            using (var log = new SocialStore(socialPath))
            {
                var listing = new ManualAffiliate().Import(Fashion.Jeans);
                var draft = await Drafts.GenerateAsync(vault, Fashion.Request(listing), Fashion.Validate, ct);
                Console.WriteLine("DRY RUN | Shopee | chưa có link tiếp thị");
                var outfits = media.Resolve(listing.Url, ct);
                Console.WriteLine($"Facebook | {draft.Facebook}\nGiới thiệu | {draft.Intro}\nTrả lời cần duyệt | {draft.Reply}");
                Show(log.Stage(draft.WithDisclosure(draft.Threads), outfits));
                var day = vault.State.Usage;
                Console.WriteLine($"HTTP {day.Requests} | generate {day.Generations} | tokens {day.Total} | reserved {day.Reserved} | hits {day.Hits}");
            }
            break;
        case "dry-run":
            using (var vault = new Vault(Path.Combine(root, "T00")))
            {
                Console.WriteLine("DRY RUN | Gemini thật | nhập tay | không gọi mạng xã hội");
                var products = Catalog.Import(new ManualAffiliate());
                var pictures = products.Select(p => media.Resolve(p.Url, ct)).ToArray();
                var source = new Examples();
                var before = vault.State.Today(DateTimeOffset.UtcNow);
                var http = before.Requests;
                var tokens = before.Total;
                var generations = before.Generations;
                var drafts = await Drafts.GenerateAsync(vault, Drafts.Request(products, source), Drafts.Validate, ct);
                for (int i = 0; i < products.Length; i++)
                {
                    var draft = drafts[i];
                    Console.WriteLine($"\n{i+1}. {new Uri(products[i].Url).IdnHost} | {products[i].Title}");
                    Console.WriteLine(pictures[i].Description);
                    Console.WriteLine("Link chuyển, % và số tiền hoa hồng chưa xác định.");
                    Console.WriteLine($"Nhu cầu | {source.Questions[i]} | shopping | match {i+1}");
                    Console.WriteLine($"Threads | {draft.Threads}\nFacebook | {draft.Facebook}");
                    Console.WriteLine($"Giới thiệu | {draft.Intro}\nPhản hồi cần duyệt | {draft.Reply}");
                    Console.WriteLine($"Disclosure | {draft.Disclosure}");
                }
                var day = vault.State.Usage;
                Console.WriteLine($"\nCâu 4 | other | bỏ qua\nHTTP +{day.Requests-http} | generate +{day.Generations-generations} | tokens +{day.Total-tokens}");
                Console.WriteLine($"Ngày PT | HTTP {day.Requests} | generate {day.Generations} | tokens {day.Total} | reserved {day.Reserved} | hits {day.Hits}");
                using var log = new SocialStore(socialPath);
                var candidate = log.Stage(drafts[0].WithDisclosure(drafts[0].Threads), pictures[0]);
                Show(candidate);
            }
            break;
        case "review":
            using (var log = new SocialStore(socialPath))
            {
                if (log.State.LastDryRun == null) { Console.WriteLine("Chưa có bản nháp."); return 1; }
                Show(log.Current());
                var decision = Ask("DRY RUN | APPROVE hoặc REJECT kèm dấu cách và mã đầy đủ, Enter để giữ nguyên");
                if (decision != null) Show(log.Review(decision));
            }
            break;
        case "threads-auth":
        case "facebook-page":
        case "threads-status":
        case "facebook-status":
        case "threads-logout":
        case "facebook-logout":
            using (var store = new SocialStore(socialPath))
            using (var threads = new ThreadsClient(store))
            using (var pages = new FacebookClient(store))
            {
                MetaClient service = command.StartsWith("threads", StringComparison.Ordinal) ? threads : pages;
                if (command.EndsWith("-logout", StringComparison.Ordinal))
                {
                    store.Write(service.Service, null);
                    Console.WriteLine("Đã bỏ token cục bộ. Thu hồi quyền riêng tại Meta.");
                    break;
                }
                Target account;
                if (command == "threads-auth")
                {
                    RequireTerminal();
                    var login = new ThreadsLogin(Ask("Threads App ID") ?? "", new Uri(Ask("Redirect HTTPS") ?? ""));
                    Console.WriteLine("Mở bằng trình duyệt, đăng nhập thủ công. Không chia sẻ URL phiên.");
                    Console.WriteLine(login.AuthorizationUrl);
                    account = await threads.ConnectAsync(login, Hidden("URL callback", ct), Hidden("Threads app secret", ct), ct);
                }
                else if (command == "facebook-page")
                {
                    RequireTerminal();
                    var page = Ask("ID Page thử được quản lý") ?? "";
                    var minutes = int.Parse(Ask("Số phút còn hạn của user token (lưu tối đa 60 phút)") ?? "0",
                        CultureInfo.InvariantCulture);
                    var expires = DateTimeOffset.UtcNow.AddMinutes(Math.Clamp(minutes, 0, 60));
                    account = await pages.SelectPageAsync(Hidden("User token do Meta cấp", ct), page, expires, ct);
                }
                else account = await service.AccountAsync(ct);
                Console.WriteLine($"{service.Service} | CONNECTED | chỉ đọc");
                if (!Console.IsOutputRedirected && !account.Name.Any(char.IsControl)) Console.WriteLine(account.Name);
            }
            break;
        default: return Help();
    }
    return 0;
}
catch (OperationCanceledException) { Console.Error.WriteLine("Đã hủy."); }
catch (MetaException e) { Console.Error.WriteLine($"Meta | {e.Issue} | chưa xác nhận kết nối."); }
catch (AiError e) { Console.Error.WriteLine(e.Message); }
catch (InvalidDataException) { Console.Error.WriteLine("Dữ liệu hoặc bản nháp không đạt kiểm tra. Không đăng."); }
catch (Exception) { Console.Error.WriteLine("Lỗi kho cục bộ, cấu hình hoặc định dạng phản hồi. Không in chi tiết nhạy cảm."); }
return 1;

static string Known(object? field) => field == null ? "chưa rõ" : "đã nhập";
static void Show(Preview preview)
{
    Console.WriteLine($"\nDRY RUN | Threads | {preview.Decision} | {preview.At:u} | không có Post ID");
    Console.WriteLine(preview.Text);
    if (preview.Media is { } images) Console.WriteLine(images.Description);
    Console.WriteLine(preview.Digest);
}

static void RequireTerminal()
{
    if (Console.IsInputRedirected || Console.IsOutputRedirected) throw new InvalidOperationException();
}

static string Hidden(string label, CancellationToken ct)
{
    RequireTerminal();
    Console.Write($"{label} (ẩn) > ");
    var value = new StringBuilder();
    while (value.Length < 16384)
    {
        ct.ThrowIfCancellationRequested();
        var key = Console.ReadKey(intercept: true);
        if (key.Key == ConsoleKey.Escape) throw new OperationCanceledException();
        if (key.Key == ConsoleKey.Enter)
        {
            Console.WriteLine();
            return value.Length != 0 ? value.ToString() : throw new InvalidDataException();
        }
        if (key.Key == ConsoleKey.Backspace)
        {
            if (value.Length != 0) value.Length--;
        }
        else if (char.IsAscii(key.KeyChar) && !char.IsWhiteSpace(key.KeyChar) && !char.IsControl(key.KeyChar))
            value.Append(key.KeyChar);
        else throw new InvalidDataException();
    }
    throw new InvalidDataException();
}
static string? Ask(string question)
{
    Console.Write(question + " > ");
    var s = Console.ReadLine()?.Trim();
    return string.IsNullOrEmpty(s) ? null : s;
}
static decimal? Amount(string question) => Ask(question) is not string s ? null :
    decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n :
        throw new InvalidDataException();

static int Help()
{
    Console.WriteLine("T01 | dry-run | fashion | media | review | import | threads-auth | facebook-page");
    Console.WriteLine("threads-status | facebook-status | threads-logout | facebook-logout");
    return 1;
}
