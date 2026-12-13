using AffiliateFactory.Core.Enums;

namespace AffiliateFactory.Core.Contracts;

public enum FacebookKind { Text, Photo, Link }

public sealed record FacebookInput(string PageId, FacebookKind Kind, string Text,
    string? File = null, bool Authorized = false, string? LinkId = null, string? Url = null, string? DraftId = null);

public sealed record FacebookPhoto(byte[] Bytes, string Mime, string Digest);
public interface IFacebookPhotoReader { FacebookPhoto Read(string path); }

public sealed record FacebookLoginResult(SocialTarget User, string Token, DateTimeOffset Until)
{
    public override string ToString() => "Facebook session [REDACTED]";
}

public interface IFacebookGateway
{
    Task<FacebookLoginResult> LoginAsync(string appId, string configId, string secret,
        ILocalOAuthCallbackService callbacks, Action<string> open, CancellationToken ct);
    Task<byte[]?> PictureAsync(CancellationToken ct);
    Task<IFacebookSession> OpenPageAsync(string pageId, CancellationToken ct);
}

public interface IFacebookSession
{
    Task<string> SendAsync(string text, string? url, FacebookPhoto? photo, CancellationToken ct);
    Task<FacebookResult?> ReadAsync(PublishingOperation item, CancellationToken ct);
}

public sealed record FacebookResult(string Id, DateTimeOffset Published, string? Permalink);

public static class FacebookPolicy
{
    public const string Redirect = "https://threads-sample.meta:8000/facebook/callback";
    public const string Scope = "pages_show_list,pages_read_engagement,pages_manage_posts";
    public static bool Granted(IReadOnlyList<FacebookPermissionStatus> grants) =>
        Scope.Split(',').All(p => grants.Any(x => x.Permission == p && x.Status == "granted"));

    public static string Error(Exception e) => e switch
    {
        LocalOAuthException local => local.Message,
        MetaException { Issue: MetaIssue.BadCallback } => "Kiểm tra App ID, cấu hình Login, URI chuyển hướng và thời hạn đăng nhập.",
        MetaException { Issue: MetaIssue.Expired } => "Phiên hết hạn hoặc bị thu hồi. Kết nối lại ở D02.",
        MetaException { Issue: MetaIssue.Denied } => "Thiếu quyền hoặc sai Trang. Kiểm tra ba quyền, CREATE_CONTENT và vai trò trong ứng dụng.",
        MetaException { Issue: MetaIssue.RateLimited } => "Meta giới hạn lượt gọi. Chờ hết hạn mức trước khi kiểm tra lại.",
        MetaException { Issue: MetaIssue.NoPage or MetaIssue.NotConnected } => "Chọn lại Trang đã cấp quyền trong D02.",
        MetaException { Issue: MetaIssue.InvalidContent } => "Meta từ chối dữ liệu. Kiểm tra nội dung và cấu hình ứng dụng.",
        OperationCanceledException => "Đã hủy hoặc hết thời gian chờ.",
        _ => "Không xác minh được phản hồi Facebook. Kiểm tra mạng và cấu hình ứng dụng."
    };
}
