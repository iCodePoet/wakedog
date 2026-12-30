using Avalonia.Data;

namespace WakeDog;

/// <summary>A text in XAML that changes with the language: <c>{local:Tr start}</c>.</summary>
public sealed class TrExtension(string key)
{
    public BindingBase ProvideValue() => new ReflectionBinding($"[{key}]") { Source = TextSource.Current, Mode = BindingMode.OneWay };
}
