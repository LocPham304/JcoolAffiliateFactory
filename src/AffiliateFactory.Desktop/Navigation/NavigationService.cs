using AffiliateFactory.Desktop.Mvvm;

namespace AffiliateFactory.Desktop.Navigation;

public enum NavigationSection
{
    Overview,
    Diagnostics
}

public interface INavigationService
{
    NavigationSection CurrentSection { get; }
    ObservableObject CurrentViewModel { get; }
    event EventHandler? NavigationChanged;
    void NavigateTo(NavigationSection section);
}

public sealed class NavigationService : INavigationService
{
    private readonly IReadOnlyDictionary<NavigationSection, ObservableObject> views;
    private NavigationSection currentSection = NavigationSection.Overview;

    public NavigationService(IEnumerable<KeyValuePair<NavigationSection, ObservableObject>> registeredViews)
    {
        views = registeredViews.ToDictionary(x => x.Key, x => x.Value);
        if (!views.ContainsKey(NavigationSection.Overview))
            throw new InvalidOperationException("Thiếu màn hình mặc định Overview.");
    }

    public NavigationSection CurrentSection => currentSection;
    public ObservableObject CurrentViewModel => views[currentSection];
    public event EventHandler? NavigationChanged;

    public void NavigateTo(NavigationSection section)
    {
        if (!views.ContainsKey(section) || currentSection == section)
            return;

        currentSection = section;
        NavigationChanged?.Invoke(this, EventArgs.Empty);
    }
}
