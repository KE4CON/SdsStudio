using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SdsStudio.Services.Settings;

namespace SdsStudio.Desktop.ViewModels;

// Preferences → "Database age check": when the Database tab warns that the card's database is old.
public partial class PreferencesViewModel
{
    /// <summary>Days; 0 = never warn. decimal? because that is what NumericUpDown binds to.</summary>
    [ObservableProperty] public partial decimal? DatabaseWarningDays { get; set; } = CardCheckSettings.DefaultDatabaseWarningDays;
    [ObservableProperty] public partial bool CardCheckDirty { get; set; }

    partial void OnDatabaseWarningDaysChanged(decimal? value) => Touch(() => CardCheckDirty = true);
    partial void OnCardCheckDirtyChanged(bool value) => OnPropertyChanged(nameof(HasUnsavedChanges));

    private void LoadCardCheck(CardCheckSettings c) => DatabaseWarningDays = c.DatabaseWarningDays;

    [RelayCommand] public void ResetCardCheck() { LoadCardCheck(new CardCheckSettings()); CardCheckDirty = true; ResetNote(); }

    private int DatabaseWarningDaysValue => (int)Math.Clamp(DatabaseWarningDays ?? CardCheckSettings.DefaultDatabaseWarningDays, 0, 36500);
}
