using System;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Jeek.Avalonia.Localization.Example;

public partial class MainViewModel : ObservableObject
{
    public MainViewModel()
    {
        Localizer.LanguageChanged += OnLanguageChanged;
        RefreshLanguageState();
    }

    [ObservableProperty]
    private string _currentLanguage = Localizer.Language;

    [ObservableProperty]
    private string _statusKey = "StatusReady";

    [ObservableProperty]
    private string _userName = "Avalonia";

    [ObservableProperty]
    private int _doneCount = 3;

    [ObservableProperty]
    private int _totalCount = 10;

    public bool IsEn => string.Equals(CurrentLanguage, "en", StringComparison.OrdinalIgnoreCase);
    public bool IsZh => string.Equals(CurrentLanguage, "zh", StringComparison.OrdinalIgnoreCase);
    public bool IsJa => string.Equals(CurrentLanguage, "ja", StringComparison.OrdinalIgnoreCase);
    public bool IsAr => string.Equals(CurrentLanguage, "ar", StringComparison.OrdinalIgnoreCase);

    public string ItemsSummary => Localizer.GetPlural("Items", DoneCount);
    public string CultureText => Localizer.CurrentCulture.Name;
    public string FlowBadge => Localizer.FlowDirection == FlowDirection.RightToLeft ? "RTL" : "LTR";

    partial void OnDoneCountChanged(int value)
    {
        OnPropertyChanged(nameof(ItemsSummary));
    }

    [RelayCommand]
    public void SetLanguage(string code)
    {
        Localizer.Language = code;
    }

    [RelayCommand]
    public void ToggleStatusKey()
    {
        StatusKey = StatusKey == "StatusReady" ? "StatusSyncing" : "StatusReady";
    }

    [RelayCommand]
    public void IncrementDone()
    {
        if (DoneCount < TotalCount)
            DoneCount++;
    }

    [RelayCommand]
    public void DecrementDone()
    {
        if (DoneCount > 0)
            DoneCount--;
    }

    private void OnLanguageChanged(object? sender, EventArgs e) => RefreshLanguageState();

    private void RefreshLanguageState()
    {
        CurrentLanguage = Localizer.Language;
        OnPropertyChanged(nameof(IsEn));
        OnPropertyChanged(nameof(IsZh));
        OnPropertyChanged(nameof(IsJa));
        OnPropertyChanged(nameof(IsAr));
        OnPropertyChanged(nameof(ItemsSummary));
        OnPropertyChanged(nameof(CultureText));
        OnPropertyChanged(nameof(FlowBadge));
    }
}
