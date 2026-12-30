using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: CollectionBehavior(DisableTestParallelization = true)]
[assembly: AssemblyFixture(typeof(WakeDog.Tests.UiThread))]

namespace WakeDog.Tests;

/// <summary>The one UI thread that all tests share, with the app's styles but without its startup.</summary>
public sealed class UiThread : IDisposable
{
    private readonly Dispatcher _dispatcher;

    public UiThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                new App().InitializeComponent();
                ready.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception error)
            {
                ready.SetException(error);
                return;
            }
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
        UseLanguage("en-US");
    }

    public void UseLanguage(string name) => Run(() =>
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(name));

    public void Post(Action action) => _dispatcher.BeginInvoke(action);

    public void Run(Action action) => _dispatcher.Invoke(action);

    public T Run<T>(Func<T> function) => _dispatcher.Invoke(function);

    public Task RunAsync(Func<Task> function) => _dispatcher.InvokeAsync(function).Task.Unwrap();

    public void WaitUntil(string what, Func<bool> condition, int seconds = 30)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!Run(condition))
        {
            Assert.True(DateTime.UtcNow < end, $"Timed out waiting until {what}");
            Thread.Sleep(20);
        }
    }

    /// <summary>Saves what the window shows in windows/screenshots/, without its title bar.</summary>
    public void Screenshot(Window window, string name)
    {
        // Lets the layout, the bindings and short animations finish.
        Thread.Sleep(400);
        Run(() =>
        {
            const double scale = 2;
            var content = (FrameworkElement)VisualTreeHelper.GetChild(window, 0);
            var size = new Size(content.ActualWidth, content.ActualHeight);
            var picture = new DrawingVisual();
            using (var drawing = picture.RenderOpen())
            {
                drawing.DrawRectangle(window.TryFindResource("SolidBackgroundFillColorBaseBrush") as Brush ?? Brushes.White, null, new Rect(size));
                drawing.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None }, null, new Rect(size));
            }
            var image = new RenderTargetBitmap(
                (int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(picture);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            var folder = Directory.CreateDirectory(Path.Combine(TestFiles.Repository, "windows", "screenshots"));
            using var file = File.Create(Path.Combine(folder.FullName, $"{name}.png"));
            png.Save(file);
        });
    }

    public void Dispose() => _dispatcher.InvokeShutdown();
}
