using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace WakeDog;

/// <summary>A bar from 0 to 1 with an optional line at <see cref="Mark"/>. The bar is gray until it reaches the line.</summary>
public sealed class Meter : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<Meter, double>(nameof(Value));
    public static readonly StyledProperty<double> MarkProperty = AvaloniaProperty.Register<Meter, double>(nameof(Mark));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(Track));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<IBrush?> BelowMarkFillProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(BelowMarkFill));
    public static readonly StyledProperty<IBrush?> LineProperty = AvaloniaProperty.Register<Meter, IBrush?>(nameof(Line));

    static Meter() => AffectsRender<Meter>(ValueProperty, MarkProperty, TrackProperty, FillProperty, BelowMarkFillProperty, LineProperty);

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>0 means no line.</summary>
    public double Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush? BelowMarkFill { get => GetValue(BelowMarkFillProperty); set => SetValue(BelowMarkFillProperty, value); }
    public IBrush? Line { get => GetValue(LineProperty); set => SetValue(LineProperty, value); }

    public override void Render(DrawingContext drawing)
    {
        var area = new Rect(Bounds.Size);
        using var clip = drawing.PushClip(new RoundedRect(area, area.Height / 2));
        drawing.DrawRectangle(Track, null, area);
        drawing.DrawRectangle(Value >= Mark ? Fill : BelowMarkFill, null, area.WithWidth(area.Width * Math.Clamp(Value, 0, 1)));
        if (Mark > 0) drawing.DrawRectangle(Line, null, area.WithX(area.Width * Mark - 1).WithWidth(2));
    }
}
