using System.Globalization;
using System.IO;
using AffiliateFactory.Core.Entities;
using AffiliateFactory.Desktop.Mvvm;

namespace AffiliateFactory.Desktop.ViewModels;

public sealed class ScoringEditor : ObservableObject
{
    private static readonly CultureInfo Format = CultureInfo.InvariantCulture;
    private int version;
    public ScoringEditor() { }
    public ScoringEditor(ScoringProfile profile, bool demand, DemandEvidence? d, string? title)
    {
        version = profile.Version;
        Labels = (profile.Labels ?? ScoringProfile.DefaultLabels).ToArray();
        Demand = demand;
        Heading = demand ? $"Bằng chứng nhu cầu · {title}" : $"Hồ sơ chấm điểm · v{version}";
        Weights = profile.Weights.Select(w => w.ToString()).ToArray();
        Bands = string.Join(", ", profile.Bands.Select(b => $"{b.Min:0}-{b.Max:0}"));
        Rules = string.Join(Environment.NewLine, profile.Audiences.Select(a => $"{a.Audience} = {a.Category}"));
        High = profile.High.ToString();
        Promising = profile.Promising.ToString();
        Coverage = profile.MinimumCoverage.ToString();
        Days = profile.FreshDays.ToString();
        Sales = d?.Sales?.ToString() ?? "";
        Reviews = d?.Reviews?.ToString() ?? "";
        Requests = d?.ObservedRequests?.ToString() ?? "";
        Stars = d?.Rating?.ToString(Format) ?? "";
        Source = d?.Source ?? "";
        Observed = d?.ObservedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Format) ?? "";
        Verified = d?.Verified == true;
    }

    public bool Demand { get; }
    public string[] Labels { get; } = ScoringProfile.DefaultLabels;
    public string Heading { get; } = "";
    public string[] Weights { get; private set; } = [];
    public string Bands { get; set; } = "";
    public string Rules { get; set; } = "";
    public string High { get; set; } = "";
    public string Promising { get; set; } = "";
    public string Coverage { get; set; } = "";
    public string Days { get; set; } = "";
    public string Sales { get; set; } = "";
    public string Reviews { get; set; } = "";
    public string Requests { get; set; } = "";
    public string Stars { get; set; } = "";
    public string Source { get; set; } = "";
    public string Observed { get; set; } = "";
    public bool Verified { get; set; }

    public void Restore()
    {
        Weights = ScoringProfile.Default.Weights.Select(w => w.ToString()).ToArray();
        OnPropertyChanged(nameof(Weights));
    }

    private static int Number(string text) => int.TryParse(text.Trim(), NumberStyles.None, Format, out var n)
        ? n : throw new InvalidDataException("Vui lòng nhập số nguyên không âm, không dùng dấu tách hàng nghìn.");
    private static string[] Pair(string text, char separator) =>
        text.Split(separator, StringSplitOptions.TrimEntries) is { Length: 2 } pair
            ? pair : throw new InvalidDataException("Kiểm tra định dạng khoảng giá và quy tắc nhóm khách.");

    public ScoringProfile BuildProfile() => new(version + 1, Weights.Select(Number).ToArray(),
        Bands.Split(',').Select(x => Pair(x, '-')).Select(v => new PriceBand(Number(v[0]),Number(v[1]))).ToArray(),
        Rules.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => Pair(x, '='))
            .Select(v => new AudienceRule(v[0],v[1])).ToArray(), Number(High), Number(Promising), Number(Coverage), Number(Days),
        Labels.Select(x => x.Trim()).ToArray());

    public DemandEvidence BuildEvidence()
    {
        static int? Optional(string text) => string.IsNullOrWhiteSpace(text) ? null : Number(text);
        decimal? stars = string.IsNullOrWhiteSpace(Stars) ? null :
            decimal.TryParse(Stars.Replace(',', '.'), NumberStyles.AllowDecimalPoint, Format, out var s)
                ? s : throw new InvalidDataException("Số sao không hợp lệ.");
        DateTimeOffset? at = string.IsNullOrWhiteSpace(Observed) ? null :
            DateTimeOffset.TryParseExact(Observed, "yyyy-MM-dd HH:mm", Format, DateTimeStyles.AssumeLocal, out var time)
                ? time.ToUniversalTime() : throw new InvalidDataException("Nhập giờ địa phương theo yyyy-MM-dd HH:mm.");
        return new(Optional(Sales), Optional(Reviews), stars, Optional(Requests), Source.Trim(), at, Verified);
    }
}
