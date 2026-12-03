namespace ERP.UI.Services;

public enum ToastTone
{
    Info,
    Success,
    Warning,
    Danger
}

public sealed record ToastMessage(Guid Id, string Title, string? Detail, ToastTone Tone);

public sealed class ToastService
{
    private readonly List<ToastMessage> _messages = [];

    public event Action? Changed;

    public IReadOnlyList<ToastMessage> Messages => _messages.AsReadOnly();

    public void Show(string title, string? detail = null, ToastTone tone = ToastTone.Info)
    {
        var msg = new ToastMessage(Guid.NewGuid(), title, detail, tone);
        _messages.Add(msg);
        Changed?.Invoke();
    }

    public void Success(string title, string? detail = null) => Show(title, detail, ToastTone.Success);
    public void Error(string title, string? detail = null) => Show(title, detail, ToastTone.Danger);
    public void Warning(string title, string? detail = null) => Show(title, detail, ToastTone.Warning);

    public void Dismiss(Guid id)
    {
        var removed = _messages.RemoveAll(m => m.Id == id);
        if (removed > 0)
        {
            Changed?.Invoke();
        }
    }
}
