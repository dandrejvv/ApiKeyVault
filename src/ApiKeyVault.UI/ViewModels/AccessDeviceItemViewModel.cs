using CommunityToolkit.Mvvm.ComponentModel;

namespace ApiKeyVault.UI.ViewModels;

public sealed partial class AccessDeviceItemViewModel : ObservableObject
{
    private readonly Action _onSelectionChanged;

    public string LockboxId { get; }
    public string Name { get; }
    public string CreatedText { get; }
    public string LastUsedText { get; }
    public bool IsStale { get; }
    public bool IsCurrentDevice { get; }
    public bool CanRemove => !IsCurrentDevice;

    [ObservableProperty]
    private bool _isSelected;

    public AccessDeviceItemViewModel(
        string lockboxId,
        string name,
        DateTimeOffset created,
        DateTimeOffset? lastUsed,
        bool isCurrentDevice,
        DateTimeOffset now,
        Action onSelectionChanged)
    {
        LockboxId = lockboxId;
        Name = name;
        CreatedText = created.LocalDateTime.ToString("yyyy-MM-dd");
        IsCurrentDevice = isCurrentDevice;
        _onSelectionChanged = onSelectionChanged;

        if (!lastUsed.HasValue)
        {
            LastUsedText = "never";
            IsStale = false;
        }
        else
        {
            int days = Math.Max(0, (int)(now - lastUsed.Value).TotalDays);
            LastUsedText = days == 0 ? "today" : days == 1 ? "1 day ago" : $"{days} days ago";
            IsStale = days > 90;
        }
    }

    partial void OnIsSelectedChanged(bool value) => _onSelectionChanged();
}
