using System.Windows;
using System.Windows.Media;

namespace WakeDog;

/// <summary>A bar from 0 to 1 with an optional line at <see cref="Mark"/>. The bar is gray until it reaches the line.</summary>
internal sealed class Meter : FrameworkElement
{
    private static DependencyProperty Register<T>(string name, T initial) => DependencyProperty.Register(
        name, typeof(T), typeof(Meter), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), 0.0);
    public static readonly DependencyProperty MarkProperty = Register(nameof(Mark), 0.0);
    public static readonly DependencyProperty TrackProperty = Register<Brush?>(nameof(Track), null);
    public static readonly DependencyProperty FillProperty = Register<Brush?>(nameof(Fill), null);
    public static readonly DependencyProperty BelowMarkFillProperty = Register<Brush?>(nameof(BelowMarkFill), null);
    public static readonly DependencyProperty LineProperty = Register<Brush?>(nameof(Line), null);

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>0 means no line.</summary>
    public double Mark { get => (double)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? BelowMarkFill { get => (Brush?)GetValue(BelowMarkFillProperty); set => SetValue(BelowMarkFillProperty, value); }
    public Brush? Line { get => (Brush?)GetValue(LineProperty); set => SetValue(LineProperty, value); }

    protected override void OnRender(DrawingContext drawing)
    {
        var area = new Rect(RenderSize);
        var radius = area.Height / 2;
        drawing.PushClip(new RectangleGeometry(area, radius, radius));
        drawing.DrawRectangle(Track, null, area);
        var bar = area with { Width = area.Width * Math.Clamp(Value, 0, 1) };
        drawing.DrawRectangle(Value >= Mark ? Fill : BelowMarkFill, null, bar);
        if (Mark > 0) drawing.DrawRectangle(Line, null, area with { X = area.Width * Mark - 1, Width = 2 });
        drawing.Pop();
    }
}
