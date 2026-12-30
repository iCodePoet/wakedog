using System.Windows.Markup;

namespace WakeDog;

/// <summary>A text in XAML: <c>{local:Tr start}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
internal sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) => Text.Get(key);
}
