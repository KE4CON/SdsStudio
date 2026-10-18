namespace SdsStudio.Desktop.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    public ProgramViewModel Program { get; } = new();
    public LiveViewModel Live { get; } = new();
}
