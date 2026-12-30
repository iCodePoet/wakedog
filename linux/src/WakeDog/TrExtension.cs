namespace WakeDog;

/// <summary>A text in XAML: <c>{local:Tr start}</c>.</summary>
public sealed class TrExtension(string key)
{
    public string ProvideValue() => Text.Get(key);
}
