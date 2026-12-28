using System.Globalization;
using Kavalan.Logging;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.JSInterop;
using ReverseProxyServer.Data.DTO;
using ReverseProxyServer.Web.Components.Dashboard;
using ReverseProxyServer.Web.Services;

namespace ReverseProxyServer.Web.Components.Pages;

public partial class Home : IAsyncDisposable
{
    [Inject] private IDashboardDataService DashboardService { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;
    [Inject] private IOptionsMonitor<DatabaseSettings> DatabaseSettings { get; set; } = default!;
    [Inject] private ProxyEventRelay EventRelay { get; set; } = default!;

    // Tab state
    private string _activeTab = "statistics";

    // Date range
    private DateTime _fromDate = DateTime.Today;
    private DateTime _toDate = DateTime.Today.AddDays(1).AddSeconds(-1);
    private DateTime _worldViewFromDate = DateTime.Today;
    private DateTime _worldViewToDate = DateTime.Today.AddDays(1).AddSeconds(-1);
    private int _worldViewDataRevision;
    private WorldViewTab? _worldViewRef;

    // Loading
    private bool _isLoading = true;
    private bool _isLoadingConnections = true;
    private bool _hasInitialized;
    private string? _error;

    // Stats
    private ConnectionStats? _connectionStats;
    private long? _uniqueIPs;
    private long? _uniquePorts;
    private long? _blacklistedIPs;
    private TopConnectionInfo? _topConnection;
    private BandwidthStats? _bandwidthStats;

    // Connections
    private PagedResult<Data.DTO.Connection>? _pagedConnections;
    private int _currentPage = 1;
    private int _pageSize = 50;
    private ConnectionFilter _filter = new();
    private ConnectionLog? _connectionLogRef;
    private List<CountryInfo> _distinctCountries = [];

    // Realtime
    private bool _hubConnected;
    private readonly List<LogEvent> _liveEvents = new();
    private bool _autoScroll = true;
    private const int MaxLiveEvents = 500;

    // Search
    private PagedResult<SearchResult>? _searchResults;
    private int _searchPage = 1;
    private string _searchTerm = string.Empty;
    private SearchSortOrder _searchSortOrder = SearchSortOrder.Relevance;
    private long _totalSearchableRecords;
    private bool _searchUseDateRange;
    private const int SearchPageSize = 24;

    // Database switcher
    private bool _showDbSwitcher;
    private string _activeDb = "Release";
    private DotNetObjectReference<Home>? _dotNetRef;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender && !_hasInitialized)
        {
            _hasInitialized = true;
            _dotNetRef = DotNetObjectReference.Create(this);
            await JS.InvokeVoidAsync("eval", """
                if (!window.__dbSwitcherHandler) {
                    window.__dbSwitcherHandler = (e) => {
                        if (e.ctrlKey && e.shiftKey && e.code === 'KeyD') {
                            e.preventDefault();
                            if (window.__dbSwitcherRef)
                                window.__dbSwitcherRef.invokeMethodAsync('ToggleDbSwitcher');
                        }
                    };
                    document.addEventListener('keydown', window.__dbSwitcherHandler);
                }
                window.__setDbSwitcherRef = (ref) => { window.__dbSwitcherRef = ref; };
                if (!window.__scrollTopHandler) {
                    window.__scrollTopHandler = () => {
                        const btn = document.getElementById('scrollTopBtn');
                        if (btn) btn.style.opacity = window.scrollY > 200 ? '1' : '0';
                        if (btn) btn.style.pointerEvents = window.scrollY > 200 ? 'auto' : 'none';
                    };
                    window.addEventListener('scroll', window.__scrollTopHandler, { passive: true });
                }
                """);
            await JS.InvokeVoidAsync("__setDbSwitcherRef", _dotNetRef);
            ReadStateFromUrl();
            EventRelay.EventReceived += ReceiveLogEventAsync;
            _hubConnected = true;
            await LoadAllDataAsync(preserveState: true);

            if (_activeTab == "search" && !string.IsNullOrWhiteSpace(_searchTerm))
                await LoadSearchResultsAsync();
        }
    }

    [JSInvokable]
    public void ToggleDbSwitcher()
    {
        _showDbSwitcher = !_showDbSwitcher;
        InvokeAsync(StateHasChanged);
    }

    private async Task FilterByIPAsync(string ipAddress)
    {
        _filter = new ConnectionFilter { RemoteAddress = ipAddress };
        _currentPage = 1;
        _connectionLogRef?.ClearExpandedSessions();
        StateHasChanged();
        await LoadConnectionsPageAsync();
        await UpdateUrlAsync();
    }

    private async Task FilterByCountryAsync(string countryCode)
    {
        _filter = new ConnectionFilter { CountryCode = countryCode };
        _currentPage = 1;
        _activeTab = "statistics";
        _connectionLogRef?.ClearExpandedSessions();
        await InvokeAsync(StateHasChanged);
        await LoadConnectionsPageAsync();
        await UpdateUrlAsync();
    }

    private async Task SwitchDatabaseAsync(string target)
    {
        var settings = DatabaseSettings.CurrentValue;
        var newPath = target == "Debug" ? settings.DebugPath : settings.ReleasePath;

        if (string.IsNullOrEmpty(newPath) || settings.Path == newPath)
        {
            _showDbSwitcher = false;
            return;
        }

        settings.Path = newPath;
        _activeDb = target;
        _showDbSwitcher = false;
        await LoadAllDataAsync();
    }

    private async Task ChangePageSizeAsync(int size)
    {
        if (_pageSize == size) return;
        _pageSize = size;
        _currentPage = 1;
        _connectionLogRef?.ClearExpandedSessions();
        await LoadConnectionsPageAsync();
    }

    // --- Data Loading ---

    private async Task LoadAllDataAsync(bool preserveState = false)
    {
        _worldViewFromDate = _fromDate;
        _worldViewToDate = _toDate;
        _worldViewDataRevision++;
        _error = null;
        _connectionStats = null;
        _uniqueIPs = null;
        _uniquePorts = null;
        _blacklistedIPs = null;
        _topConnection = null;
        _bandwidthStats = null;
        _isLoading = true;
        _isLoadingConnections = true;

        if (!preserveState)
        {
            _currentPage = 1;
            _connectionLogRef?.ClearExpandedSessions();
            _filter = new();
        }

        await InvokeAsync(StateHasChanged);

        var tasks = new List<Task>
        {
            RunAsync(async () =>
            {
                _connectionStats = await DashboardService.GetConnectionStatsAsync(_fromDate, _toDate);
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _uniqueIPs = await DashboardService.GetUniqueIPsCountAsync(_fromDate, _toDate);
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _uniquePorts = await DashboardService.GetUniquePortsCountAsync(_fromDate, _toDate);
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _blacklistedIPs = await DashboardService.GetBlacklistedIPsCountAsync(_fromDate, _toDate);
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _topConnection = await DashboardService.GetTopConnectionAsync(_fromDate, _toDate);
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _bandwidthStats = await DashboardService.GetBandwidthStatsAsync(_fromDate, _toDate);
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _pagedConnections = await DashboardService.GetConnectionsPagedAsync(_fromDate, _toDate, _currentPage, _pageSize, _filter);
                _isLoadingConnections = false;
                await InvokeAsync(StateHasChanged);
            }),
            RunAsync(async () =>
            {
                _distinctCountries = await DashboardService.GetDistinctCountriesAsync(_fromDate, _toDate);
            }),
            RunAsync(async () =>
            {
                _totalSearchableRecords = await DashboardService.GetTotalConnectionDataCountAsync();
            })
        };

        await Task.WhenAll(tasks);

        _isLoading = false;
        await InvokeAsync(StateHasChanged);
    }

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await Task.Run(action);
        }
        catch (Exception ex)
        {
            _error ??= ex.Message;
        }
    }

    private async Task LoadConnectionsPageAsync()
    {
        _isLoadingConnections = true;
        await InvokeAsync(StateHasChanged);
        await Task.Yield();

        try
        {
            _pagedConnections = await Task.Run(() => DashboardService.GetConnectionsPagedAsync(_fromDate, _toDate, _currentPage, _pageSize, _filter));
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
        finally
        {
            _isLoadingConnections = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    // --- Page & Filter Callbacks ---

    private async Task HandlePageChanged(int page)
    {
        if (page < 1 || (_pagedConnections != null && page > _pagedConnections.TotalPages)) return;
        if (_isLoadingConnections) return;

        _currentPage = page;
        _connectionLogRef?.ClearExpandedSessions();
        await LoadConnectionsPageAsync();
        await UpdateUrlAsync();
    }

    private async Task HandleFilterChanged(ConnectionFilter filter)
    {
        _filter = filter;
        _currentPage = 1;
        _connectionLogRef?.ClearExpandedSessions();
        await LoadConnectionsPageAsync();
        await UpdateUrlAsync();
    }

    private async Task HandleSortChanged(string column)
    {
        var currentColumn = _filter.SortColumn ?? nameof(Connection.ConnectionTime);

        if (currentColumn == column)
            _filter.SortDescending = !_filter.SortDescending;
        else
        {
            _filter.SortColumn = column;
            _filter.SortDescending = true;
        }

        _filter.SortColumn = column;
        _currentPage = 1;
        _connectionLogRef?.ClearExpandedSessions();
        await LoadConnectionsPageAsync();
        await UpdateUrlAsync();
    }

    // --- Search ---

    private async Task HandleSearchAsync(string searchTerm)
    {
        _searchTerm = searchTerm;
        _searchPage = 1;

        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            _searchResults = null;
            await UpdateUrlAsync();
            return;
        }

        await LoadSearchResultsAsync();
        await UpdateUrlAsync();
    }

    private async Task HandleSearchPageChanged(int page)
    {
        _searchPage = page;
        await LoadSearchResultsAsync();
        await UpdateUrlAsync();
    }

    private async Task HandleSearchSortChanged(SearchSortOrder sortOrder)
    {
        _searchSortOrder = sortOrder;
        _searchPage = 1;
        await LoadSearchResultsAsync();
        await UpdateUrlAsync();
    }

    private void HandleSearchDateRangeToggled(bool useRange)
    {
        _searchUseDateRange = useRange;
    }

    private async Task LoadSearchResultsAsync()
    {
        try
        {
            var fromDate = _searchUseDateRange ? _fromDate : (DateTime?)null;
            var toDate = _searchUseDateRange ? _toDate : (DateTime?)null;
            _searchResults = await DashboardService.SearchConnectionDataAsync(_searchTerm, _searchPage, SearchPageSize, _searchSortOrder, fromDate, toDate);
        }
        catch (Exception ex)
        {
            _error = $"Search failed: {ex.Message}";
        }

        await InvokeAsync(StateHasChanged);
    }

    // --- Quick Date Ranges ---

    private async Task SetToday()
    {
        _fromDate = DateTime.Today;
        _toDate = DateTime.Today.AddDays(1).AddSeconds(-1);
        await LoadAllDataAsync();
        await UpdateUrlAsync();
    }

    private async Task SetYesterday()
    {
        _fromDate = DateTime.Today.AddDays(-1);
        _toDate = DateTime.Today.AddSeconds(-1);
        await LoadAllDataAsync();
        await UpdateUrlAsync();
    }

    private async Task SetThisWeek()
    {
        var today = DateTime.Today;
        var diff = (7 + (today.DayOfWeek - DayOfWeek.Monday)) % 7;
        _fromDate = today.AddDays(-diff);
        _toDate = DateTime.Today.AddDays(1).AddSeconds(-1);
        await LoadAllDataAsync();
        await UpdateUrlAsync();
    }

    private async Task SetThisMonth()
    {
        _fromDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        _toDate = DateTime.Today.AddDays(1).AddSeconds(-1);
        await LoadAllDataAsync();
        await UpdateUrlAsync();
    }

    private async Task SetThisYear()
    {
        _fromDate = new DateTime(DateTime.Today.Year, 1, 1);
        _toDate = DateTime.Today.AddDays(1).AddSeconds(-1);
        await LoadAllDataAsync();
        await UpdateUrlAsync();
    }

    private async Task SetLastYear()
    {
        _fromDate = new DateTime(DateTime.Today.Year - 1, 1, 1);
        _toDate = new DateTime(DateTime.Today.Year - 1, 12, 31, 23, 59, 59);
        await LoadAllDataAsync();
        await UpdateUrlAsync();
    }

    // --- Live events ---

    private Task ReceiveLogEventAsync(LogEvent logEvent) => InvokeAsync(async () =>
    {
        _liveEvents.Insert(0, logEvent);
        if (_liveEvents.Count > MaxLiveEvents)
            _liveEvents.RemoveAt(_liveEvents.Count - 1);

        if (_autoScroll) StateHasChanged();
        if (_activeTab == "worldview" && _worldViewRef is { LiveEnabled: true } worldView &&
            logEvent.Message.StartsWith("Connection received from ", StringComparison.Ordinal))
            await worldView.HandleLiveConnectionAsync(logEvent.Message);
    });

    private void ClearLiveEvents() => _liveEvents.Clear();

    private void TogglePauseAutoScroll()
    {
        _autoScroll = !_autoScroll;
        if (_autoScroll) StateHasChanged();
    }

    // --- Helpers ---

    private string GetDatabaseSize()
    {
        try
        {
            var path = DatabaseSettings.CurrentValue.Path;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "—";
            var bytes = new FileInfo(path).Length;
            return bytes switch
            {
                >= 1_073_741_824 => $"{bytes / 1_073_741_824.0:F2} GB",
                >= 1_048_576 => $"{bytes / 1_048_576.0:F1} MB",
                >= 1_024 => $"{bytes / 1_024.0:F1} KB",
                _ => $"{bytes} B"
            };
        }
        catch { return "—"; }
    }

    // --- URL State ---

    private void ReadStateFromUrl()
    {
        var uri = Navigation.ToAbsoluteUri(Navigation.Uri);
        var query = QueryHelpers.ParseQuery(uri.Query);

        if (query.TryGetValue("tab", out var tab))
            _activeTab = tab.ToString();

        if (query.TryGetValue("from", out var from) && DateTime.TryParse(from, CultureInfo.InvariantCulture, out var fromDate))
            _fromDate = fromDate;
        if (query.TryGetValue("to", out var to) && DateTime.TryParse(to, CultureInfo.InvariantCulture, out var toDate))
            _toDate = toDate;

        if (query.TryGetValue("page", out var page) && int.TryParse(page, out var p))
            _currentPage = p;

        if (query.TryGetValue("fType", out var fType)) _filter.ProxyType = fType;
        if (query.TryGetValue("fAddr", out var fAddr)) _filter.RemoteAddress = fAddr;
        if (query.TryGetValue("fPort", out var fPort)) _filter.RemotePort = fPort;
        if (query.TryGetValue("fLAddr", out var fLAddr)) _filter.LocalAddress = fLAddr;
        if (query.TryGetValue("fLPort", out var fLPort)) _filter.LocalPort = fLPort;
        if (query.TryGetValue("fBl", out var fBl)) _filter.IsBlacklisted = fBl;
        if (query.TryGetValue("fCountry", out var fCountry)) _filter.CountryCode = fCountry;
        if (query.TryGetValue("sort", out var sort)) _filter.SortColumn = sort;
        if (query.TryGetValue("sortDir", out var sortDir)) _filter.SortDescending = sortDir == "desc";

        if (query.TryGetValue("q", out var q)) _searchTerm = q.ToString();
        if (query.TryGetValue("sPage", out var sPage) && int.TryParse(sPage, out var sp)) _searchPage = sp;
        if (query.TryGetValue("sSort", out var sSort) && Enum.TryParse<SearchSortOrder>(sSort, out var so)) _searchSortOrder = so;
    }

    private async Task UpdateUrlAsync()
    {
        var parameters = new Dictionary<string, string?>();

        if (_activeTab != "statistics") parameters["tab"] = _activeTab;

        var defaultFrom = DateTime.Today;
        var defaultTo = DateTime.Today.AddDays(1).AddSeconds(-1);
        if (_fromDate != defaultFrom) parameters["from"] = _fromDate.ToString("yyyy-MM-ddTHH:mm:ss");
        if (_toDate != defaultTo) parameters["to"] = _toDate.ToString("yyyy-MM-ddTHH:mm:ss");

        if (_activeTab == "statistics")
        {
            if (_currentPage > 1) parameters["page"] = _currentPage.ToString();
            if (!string.IsNullOrWhiteSpace(_filter.ProxyType)) parameters["fType"] = _filter.ProxyType;
            if (!string.IsNullOrWhiteSpace(_filter.RemoteAddress)) parameters["fAddr"] = _filter.RemoteAddress;
            if (!string.IsNullOrWhiteSpace(_filter.RemotePort)) parameters["fPort"] = _filter.RemotePort;
            if (!string.IsNullOrWhiteSpace(_filter.LocalAddress)) parameters["fLAddr"] = _filter.LocalAddress;
            if (!string.IsNullOrWhiteSpace(_filter.LocalPort)) parameters["fLPort"] = _filter.LocalPort;
            if (!string.IsNullOrWhiteSpace(_filter.IsBlacklisted)) parameters["fBl"] = _filter.IsBlacklisted;
            if (!string.IsNullOrWhiteSpace(_filter.CountryCode)) parameters["fCountry"] = _filter.CountryCode;
            if (!string.IsNullOrWhiteSpace(_filter.SortColumn)) parameters["sort"] = _filter.SortColumn;
            if (_filter.SortColumn != null && !_filter.SortDescending) parameters["sortDir"] = "asc";
        }

        if (_activeTab == "search")
        {
            if (!string.IsNullOrWhiteSpace(_searchTerm)) parameters["q"] = _searchTerm;
            if (_searchPage > 1) parameters["sPage"] = _searchPage.ToString();
            if (_searchSortOrder != SearchSortOrder.Relevance) parameters["sSort"] = _searchSortOrder.ToString();
        }

        var url = QueryHelpers.AddQueryString("/legacy", parameters);
        await JS.InvokeVoidAsync("mapboxWorldView.replaceDashboardUrl", url, _activeTab == "worldview");
    }

    private async Task SetTabAsync(string tab)
    {
        if (_activeTab == tab) return;

        _activeTab = tab;
        await UpdateUrlAsync();
    }

    public async ValueTask DisposeAsync()
    {
        EventRelay.EventReceived -= ReceiveLogEventAsync;
        try
        {
            await JS.InvokeVoidAsync("eval", """
                if (window.__dbSwitcherHandler) {
                    document.removeEventListener('keydown', window.__dbSwitcherHandler);
                    window.__dbSwitcherHandler = null;
                    window.__dbSwitcherRef = null;
                }
                """);
        }
        catch { }

        _dotNetRef?.Dispose();
    }
}
