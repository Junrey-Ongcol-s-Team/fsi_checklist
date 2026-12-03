// =====================================================================
// PAGE 2 (Dashboard) - ViewModel.
//   - 4 ka indicator (Drafts, Missing signature, Completed, Awaiting approval) - i-tap aron mo-filter
//   - search bar - mangita sa owner, business, plate no., form, reference o status
//   - listahan: titulo = owner, ubos = unsang inspection, progress bar (green = humana, yellow = naay kulang)
// =====================================================================
using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using fsi_checklist.Services;
using fsi_checklist.Views;

namespace fsi_checklist.ViewModels;

/// <summary>One inspection card on the dashboard.</summary>
public sealed partial class DashboardRow : ObservableObject
{
    private static readonly Color Green = Color.FromArgb("#2E7D32");
    private static readonly Color Yellow = Color.FromArgb("#F9A825");

    // Himoon ang card: titulo = owner, ubos = form ug business, detalye = petsa ug reference.
    public DashboardRow(DashboardItem item)
    {
        Id = item.Id;
        State = item.State;
        Title = item.OwnerName;
        SubTitle = string.Equals(item.OwnerName, item.SubjectName, StringComparison.OrdinalIgnoreCase)
            ? item.TemplateName
            : $"{item.TemplateName} · {item.SubjectName}";

        var parts = new List<string>();
        if (item.DateInspected is { } date)
            parts.Add(date.ToString("d MMM yyyy"));
        if (!string.IsNullOrWhiteSpace(item.ReferenceNo))
            parts.Add($"Ref. {item.ReferenceNo}");
        DetailLine = parts.Count > 0 ? string.Join(" · ", parts) : "No date or reference";

        Fraction = item.Progress.Fraction;
        bool complete = item.Progress.IsComplete;
        // Green kung humana, yellow kung naay kulang pa.
        ProgressColor = complete ? Green : Yellow;
        ProgressText = item.Progress.Total == 0
            ? "No checklist items"
            : complete
                ? $"All {item.Progress.Total} items done"
                : $"{item.Progress.Done} of {item.Progress.Total} done · {item.Progress.Missing} missing";

        (StateText, StateColor) = State switch
        {
            InspectionState.Draft => ("Draft", Color.FromArgb("#FFE08A")),
            InspectionState.MissingSignature => ("Missing signature", Color.FromArgb("#FFCC80")),
            InspectionState.AwaitingApproval => ("Awaiting approval", Color.FromArgb("#90CAF9")),
            _ => ("Completed", Color.FromArgb("#A8E6B0")),
        };

        // LOCKED: "Lock this inspection" na-tap na, dili na ma-edit
        IsLocked = item.IsLocked;
        if (IsLocked)
            StateText += " \U0001F512";

        FormIsFinished = complete;
        // Tanang text nga pwede pangitaon sa search bar, gamay nga letra.
        SearchBlob = $"{item.OwnerName} {item.SubjectName} {item.TemplateName} {item.ReferenceNo} {StateText} {(IsLocked ? "locked" : "")}".ToLowerInvariant();
    }

    public string Id { get; }
    public InspectionState State { get; }
    public string Title { get; }
    public string SubTitle { get; }
    public string DetailLine { get; }
    public string StateText { get; }
    public Color StateColor { get; }
    public double Fraction { get; }
    public Color ProgressColor { get; }
    public string ProgressText { get; }
    public bool FormIsFinished { get; }
    public bool IsLocked { get; }

    // SELECT (para sa Export): makita ang checkbox kung IsSelecting; IsSelected = gi-tick
    [ObservableProperty] private bool isSelecting;
    [ObservableProperty] private bool isSelected;

    // Ma-tawag kung gi-tick o gi-untick (para ma-update ang "Export (n)")
    public event Action? SelectionChanged;
    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke();
    public bool CanEdit => !IsLocked;   // "Edit entries" makita ra kung dili locked
    public string SearchBlob { get; }
    public bool CanDelete => State is InspectionState.Draft or InspectionState.MissingSignature;
    public string AccessibilityText => $"{Title}, {SubTitle}, {StateText}, {ProgressText}";
}

public sealed partial class DashboardPageViewModel : ObservableObject
{
    private readonly SessionService _session;
    private readonly InspectionService _inspections;
    private readonly PrintService _print;   // para sa PDF sulod sa Export
    private List<DashboardRow> _all = new();
    public string FullName =>
    _session.CurrentUser is { } u ? $"{u.FirstName} {u.LastName}".ToUpper() : "";
    public DashboardPageViewModel(InspectionService inspections, PrintService print, SessionService session)
    {
        _inspections = inspections;
        _print = print;
        _session = session;
    }

    public ObservableCollection<DashboardRow> Items { get; } = new();

    [ObservableProperty] private int drafts;
    [ObservableProperty] private int missingSignatures;
    [ObservableProperty] private int completed;
    [ObservableProperty] private int awaitingApproval;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    private string searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyText))]
    private string selectedFilter = "ALL";

    [ObservableProperty]
    private bool isRefreshing;

    // True kung walay makita sa listahan (para sa "walay sulod" nga mensahe).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasItems))]
    private bool isEmpty = true;

    // Ang listahan makita ra kung naay sulod (sa Windows, motabon ang listahan sa mensahe).
    public bool HasItems => !IsEmpty;

    public string EmptyText =>
        !string.IsNullOrWhiteSpace(SearchText) ? "No inspections match your search."
        : SelectedFilter switch
        {
            "DRAFT" => "No drafts.",
            "MISSING" => "Nothing is waiting for a signature.",
            "COMPLETED" => "No completed inspections yet.",
            "AWAITING" => "Nothing is waiting for approval.",
            _ => "No inspections yet. Tap “New inspection” to start.",
        };

    private CancellationTokenSource? _searchDebounce;

    partial void OnSearchTextChanged(string value)
    {
        _searchDebounce?.Cancel();
        _searchDebounce?.Dispose();
        _searchDebounce = new CancellationTokenSource();
        var token = _searchDebounce.Token;
        _ = DebounceSearchAsync(token);
    }
    partial void OnSelectedFilterChanged(string value) => ApplyFilter();
    private async Task DebounceSearchAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(300, token);
            ApplyFilter();
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke cancelled this one.
        }
    }

    // Kuhaon ang data gikan sa database, i-update ang 4 ka numero, ug i-filter ang listahan.
    // GUARD: para dili mag-doble ang pag-load (pananglitan OnAppearing ug OnInspectionIdChanged
    // parehas mo-tawag). Ang ikaduha nga tawag laktawan ra.
    private bool _loading;

    [RelayCommand]
    public async Task LoadAsync()
    {
        if (_loading)
            return;

        _loading = true;
        try { await LoadCoreAsync(); }
        finally { _loading = false; }
    }

    private async Task LoadCoreAsync()
    {
        try
        {
            var data = await _inspections.GetDashboardAsync();
            Drafts = data.Drafts;
            MissingSignatures = data.MissingSignatures;
            Completed = data.Completed;
            AwaitingApproval = data.AwaitingApproval;
            _all = data.Items.Select(i => new DashboardRow(i)).ToList();
            foreach (var row in _all)
            {
                row.IsSelecting = IsSelecting;
                row.SelectionChanged += UpdateExportText;
            }
            UpdateExportText();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            await Dialogs.ShowAsync("Couldn't load the dashboard", AppLog.Describe(ex));
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsRefreshing = true;
        try { await LoadAsync(); }
        finally { IsRefreshing = false; }
    }
    private const int RecentCount = 5;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotViewingAll))]
    private bool isViewingAll;

    public bool IsNotViewingAll => !IsViewingAll;

    [ObservableProperty]
    private string showRowsText = string.Empty;

    [ObservableProperty]
    private bool isListLoading;
    partial void OnShowRowsTextChanged(string value)
    {
        try
        {
            Debug.WriteLine($"[Dashboard] ShowRowsText='{value}'");
            if (IsViewingAll)
                ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Dashboard] OnShowRowsTextChanged failed");
            Debug.WriteLine(ex);
        }
    }
    // I-filter ang listahan base sa gipiling indicator ug sa gi-type sa search bar.
    private void ApplyFilter()
    {
        try
        {
            Debug.WriteLine($"[Dashboard] ApplyFilter filter={SelectedFilter} viewAll={IsViewingAll}");
            IEnumerable<DashboardRow> query = _all;

            query = SelectedFilter switch
            {
                "DRAFT" => query.Where(r => r.State == InspectionState.Draft),
                "MISSING" => query.Where(r => r.State == InspectionState.MissingSignature),
                "COMPLETED" => query.Where(r => r.State == InspectionState.Completed),
                "AWAITING" => query.Where(r => r.State == InspectionState.AwaitingApproval),
                _ => query,
            };

            string search = (SearchText ?? string.Empty).Trim().ToLowerInvariant();
            if (search.Length > 0)
                query = query.Where(r => r.SearchBlob.Contains(search));

            var rows = query.ToList();
            if (!IsViewingAll)
                rows = rows.Take(RecentCount).ToList();
            else if (int.TryParse(ShowRowsText, out int take) && take > 0)
                rows = rows.Take(take).ToList();

            Items.Clear();
            foreach (var row in rows)
                Items.Add(row);

            IsEmpty = Items.Count == 0;
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Dashboard] ApplyFilter failed");
            Debug.WriteLine(ex);
        }
    }
    [RelayCommand]
    private async Task ViewAllAsync()
    {
        try
        {
            Debug.WriteLine("[Dashboard] ViewAll");
            IsListLoading = true;
            IsViewingAll = true;
            await Task.Yield();
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Dashboard] ViewAll failed");
            Debug.WriteLine(ex);
        }
        finally
        {
            IsListLoading = false;
        }
    }
    [RelayCommand]
    private void ShowRecent()
    {
        try
        {
            Debug.WriteLine("[Dashboard] ShowRecent");
            IsViewingAll = false;
            ApplyFilter();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex, "[Dashboard] ShowRecent failed");
            Debug.WriteLine(ex);
        }
    }
    /// <summary>Tapping an indicator filters the list; tapping it again shows everything.</summary>
    [RelayCommand]
    private void SetFilter(string? filter) =>
        SelectedFilter = string.IsNullOrEmpty(filter) || SelectedFilter == filter ? "ALL" : filter;

    // Pag-tap sa card: kung draft nga wala pa humana -> ablihan ang form (mabalikan); kung dili -> sign-off page.
    [RelayCommand]
    private async Task OpenAsync(DashboardRow? row)
    {
        if (row == null)
            return;

        // An unfinished form opens for filling in; everything else opens the sign-off page.
        string route = row.State == InspectionState.Draft && !row.FormIsFinished
            ? $"{nameof(FormPage)}?inspectionId={Uri.EscapeDataString(row.Id)}"
            : $"{nameof(SignoffPage)}?inspectionId={Uri.EscapeDataString(row.Id)}";

        await Nav.GoAsync(route);
    }

    // EDIT button sa card (usa ra): STEP 1 = detalye (ngalan, address, owner, contact number, IO no., petsa),
    // STEP 2 = ang form (entries). Pwede KANUNAY (bisan na-Complete ug naka-pirma na), gawas kung LOCKED.
    [RelayCommand]
    private async Task EditAsync(DashboardRow? row)
    {
        if (row == null)
            return;
        try
        {
            var (allowed, reason) = await _inspections.CheckEditAsync(row.Id);
            if (!allowed)
            {
                await Dialogs.ShowAsync("Can't edit", reason);
                return;
            }

            await Nav.GoAsync($"{nameof(EditDetailsPage)}?inspectionId={Uri.EscapeDataString(row.Id)}");
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            await Dialogs.ShowAsync("Couldn't open for editing", AppLog.Describe(ex));
        }
    }

    // LOCK THIS INSPECTION button sa card: pangutan-on una, dayon i-lock (dili na ma-edit, walay unlock).
    [RelayCommand]
    private async Task LockAsync(DashboardRow? row)
    {
        if (row == null || row.IsLocked)
            return;
        try
        {
            bool confirmed = await Dialogs.ConfirmAsync(
                "Lock this inspection?",
                $"After locking, “{row.Title}” can no longer be edited (answers, photos and signatures). This can't be undone.",
                "Lock", "Cancel");
            if (!confirmed)
                return;

            var (ok, message) = await _inspections.LockInspectionAsync(row.Id);
            await Dialogs.ShowAsync(ok ? "Locked" : "Can't lock yet", message);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            await Dialogs.ShowAsync("Couldn't lock", AppLog.Describe(ex));
        }
    }

    // Swipe -> Delete: pangutan-on una, dayon i-delete ang draft.
    [RelayCommand]
    private async Task DeleteAsync(DashboardRow? row)
    {
        if (row == null || !row.CanDelete)
            return;

        bool confirmed = await Dialogs.ConfirmAsync(
            "Delete this draft?", $"“{row.Title}” and everything filled in so far will be deleted.");
        if (!confirmed)
            return;

        try
        {
            await _inspections.DeleteDraftAsync(row.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            await Dialogs.ShowAsync("Couldn't delete", AppLog.Describe(ex));
        }
    }

    [RelayCommand]
    private Task NewInspectionAsync() => Nav.GoAsync(nameof(ChecklistTypesPage));

    // ----- SELECT + EXPORT / IMPORT ---------------------------------------------
    // "Select" -> mogawas ang checkbox sa matag card -> i-tick -> "Export (n)" -> .zip -> Share.
    // "Import" -> pilion ang .zip gikan sa laing tablet -> i-add ang mga inspection.

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotSelecting))]
    private bool isSelecting;

    public bool IsNotSelecting => !IsSelecting;

    [ObservableProperty]
    private string exportText = "Export (0)";

    partial void OnIsSelectingChanged(bool value)
    {
        foreach (var row in _all)
        {
            row.IsSelecting = value;
            if (!value)
                row.IsSelected = false;
        }
        UpdateExportText();
    }

    private void UpdateExportText() => ExportText = $"Export ({_all.Count(r => r.IsSelected)})";

    // Pag-tap sa card samtang "Select" mode: i-tick / i-untick (dili ablihan)
    public void ToggleRow(DashboardRow row) => row.IsSelected = !row.IsSelected;

    [RelayCommand]
    private void StartSelect() => IsSelecting = true;

    [RelayCommand]
    private void CancelSelect() => IsSelecting = false;

    // Select all: i-tick tanan nga makita; kung naka-tick na tanan, tangtangon tanan
    [RelayCommand]
    private void SelectAll()
    {
        bool all = Items.Count > 0 && Items.All(r => r.IsSelected);
        foreach (var row in Items)
            row.IsSelected = !all;
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        var ids = _all.Where(r => r.IsSelected).Select(r => r.Id).ToList();
        if (ids.Count == 0)
        {
            await Dialogs.ShowAsync("Nothing selected", "Tick at least one inspection to export.");
            return;
        }
        try
        {
            var export = await _inspections.ExportBundleAsync(ids, _print.BuildPdfAsync);
            IsSelecting = false;

            // Asa na-save (aron makit-an sa ulahi), dayon SHARE: Messenger, Gmail, Drive, Bluetooth ...
            string where = export.SavedTo != null
                ? $"Saved in {export.SavedTo}:\n{export.FileName}\n\nNext, choose where to send it (Messenger, Gmail, Drive ...)."
                : $"{export.FileName}\n\nNext, choose where to send it (Messenger, Gmail, Drive ...).";
            await Dialogs.ShowAsync($"Exported {ids.Count} inspection(s)", where);

            await Microsoft.Maui.ApplicationModel.DataTransfer.Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = $"Send {ids.Count} inspection(s)",
                File = new ShareFile(export.FilePath, "application/zip"),
            });
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            await Dialogs.ShowAsync("Couldn't export", AppLog.Describe(ex));
        }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        try
        {
            bool proceed = await Shell.Current.DisplayAlertAsync(
                "Choose an FSI export (.zip) from Downloads, Messenger, Gmail or Drive.",
                "Select the exported inspection file to import.",
                "Yes",
                "No");

            if (!proceed)
                return;

            var file = await Microsoft.Maui.Storage.FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Choose an FSI export (.zip)",
            });
            if (file == null)
                return;

            ImportResult result;
            await using (var stream = await file.OpenReadAsync())
                result = await _inspections.ImportBundleAsync(stream);

            string message = $"{result.Imported} inspection(s) added.";
            if (result.Skipped > 0)
                message += $"\n\n{result.Skipped} skipped:\n\u2022 " + string.Join("\n\u2022 ", result.Notes);
            await Dialogs.ShowAsync("Import finished", message);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            AppLog.Error(ex);
            await Dialogs.ShowAsync("Couldn't import", AppLog.Describe(ex));
        }
    }
}
