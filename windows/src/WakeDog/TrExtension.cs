using System.Windows.Data;
using System.Windows.Markup;

namespace WakeDog;

/// <summary>A text in XAML that changes with the language: <c>{local:Tr start}</c>.</summary>
[MarkupExtensionReturnType(typeof(object))]
internal sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider services) =>
        new Binding($"[{key}]") { Source = TextSource.Current, Mode = BindingMode.OneWay }.ProvideValue(services);
}
