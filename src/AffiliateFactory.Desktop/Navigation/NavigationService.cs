using AffiliateFactory.Desktop.Mvvm;

namespace AffiliateFactory.Desktop.Navigation;

public enum NavigationSection
{
    Dashboard,
    Accounts,
    Products,
    AffiliateLinks,
    Campaigns,
    Content,
    Opportunities,
    Revenue,
    ActivityLogs,
    Settings
}

public sealed record NavigationDescriptor(
    NavigationSection Section,
    string Code,
    string Title,
    string Subtitle,
    string IconKey,
    string ShortcutHint);

public interface INavigationService
{
    IReadOnlyList<NavigationDescriptor> Destinations { get; }
    NavigationSection CurrentSection { get; }
    NavigationDescriptor CurrentDescriptor { get; }
    ObservableObject CurrentViewModel { get; }
    bool IsInitialized(NavigationSection section);
    event EventHandler? NavigationChanged;
    void NavigateTo(NavigationSection section);
}

public sealed class NavigationService : INavigationService
{
    public static readonly IReadOnlyList<NavigationDescriptor> AllDestinations =
    [
        new(NavigationSection.Dashboard, "D01", "Tổng quan", "Chỉ số hệ thống, trạng thái tích hợp và Worker nền cục bộ", "IconDashboard", "Ctrl+1"),
        new(NavigationSection.Accounts, "D02", "Tài khoản", "Trạng thái kết nối nhà cung cấp AI, Affiliate và mạng xã hội", "IconAccounts", "Ctrl+2"),
        new(NavigationSection.Products, "D03", "Sản phẩm", "Danh mục sản phẩm thật và trạng thái rà soát metadata", "IconProducts", "Ctrl+3"),
        new(NavigationSection.AffiliateLinks, "D04", "Kho Affiliate", "Liên kết tiếp thị nhập tay và trạng thái hoa hồng ước tính", "IconAffiliate", "Ctrl+4"),
        new(NavigationSection.Campaigns, "D05", "Chiến dịch", "Quản lý trạng thái chiến dịch (chờ bộ lập lịch ở giai đoạn sau)", "IconCampaigns", "Ctrl+5"),
        new(NavigationSection.Content, "D06", "Nội dung", "Bản nháp tiếng Việt, xem trước nội dung và trạng thái kiểm duyệt", "IconContent", "Ctrl+6"),
        new(NavigationSection.Opportunities, "D07", "Cơ hội", "Nhu cầu mua sắm hợp lệ và bản nháp phản hồi bắt buộc duyệt tay", "IconOpportunities", "Ctrl+7"),
        new(NavigationSection.Revenue, "D08", "Doanh thu", "Tổng hợp hoa hồng và bảng đơn hàng đối soát (chỉ nguồn hợp lệ)", "IconRevenue", "Ctrl+8"),
        new(NavigationSection.ActivityLogs, "D09", "Nhật ký", "Nhật ký hoạt động cục bộ đã lọc bí mật từ SQLite", "IconLogs", "Ctrl+9"),
        new(NavigationSection.Settings, "D10", "Cài đặt", "Cấu hình nhà cung cấp AI, tùy chọn hệ thống và lưu trữ cục bộ", "IconSettings", "Ctrl+0")
    ];

    private readonly IReadOnlyDictionary<NavigationSection, Func<ObservableObject>> factories;
    private readonly Dictionary<NavigationSection, ObservableObject> instances = [];
    private readonly IReadOnlyDictionary<NavigationSection, NavigationDescriptor> descriptorMap;
    private NavigationSection currentSection = NavigationSection.Dashboard;

    public NavigationService(IReadOnlyDictionary<NavigationSection, Func<ObservableObject>> factories)
    {
        this.factories = factories;
        descriptorMap = AllDestinations.ToDictionary(d => d.Section);
        foreach (var destination in AllDestinations)
        {
            if (!factories.ContainsKey(destination.Section))
                throw new InvalidOperationException($"Thiếu ViewModel factory cho màn hình {destination.Code} ({destination.Section}).");
        }
    }

    public IReadOnlyList<NavigationDescriptor> Destinations => AllDestinations;
    public NavigationSection CurrentSection => currentSection;
    public NavigationDescriptor CurrentDescriptor => descriptorMap[currentSection];
    public ObservableObject CurrentViewModel => GetOrCreate(currentSection);

    public bool IsInitialized(NavigationSection section) => instances.ContainsKey(section);

    public event EventHandler? NavigationChanged;

    public void NavigateTo(NavigationSection section)
    {
        if (!factories.ContainsKey(section))
            return;

        var changed = currentSection != section;
        currentSection = section;
        _ = GetOrCreate(section);

        if (changed)
            NavigationChanged?.Invoke(this, EventArgs.Empty);
    }

    private ObservableObject GetOrCreate(NavigationSection section)
    {
        if (!instances.TryGetValue(section, out var vm))
        {
            vm = factories[section]();
            instances[section] = vm;
        }
        return vm;
    }
}
