using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace WorkshopOS.Client.Controls;

public sealed partial class SignatureCapturePanel : UserControl
{
    public event EventHandler<SignatureCapturedEventArgs>? Saved;

    public static readonly DependencyProperty SignerNameProperty =
        DependencyProperty.Register(nameof(SignerName), typeof(string), typeof(SignatureCapturePanel),
            new PropertyMetadata(""));

    public static readonly DependencyProperty BriefProperty =
        DependencyProperty.Register(nameof(Brief), typeof(string), typeof(SignatureCapturePanel),
            new PropertyMetadata("Sign in the box below.", OnBriefChanged));

    private Polyline? _activeStroke;
    private bool _drawing;
    private int _strokeCount;

    public string SignerName
    {
        get => (string)GetValue(SignerNameProperty);
        set => SetValue(SignerNameProperty, value);
    }

    public string Brief
    {
        get => (string)GetValue(BriefProperty);
        set => SetValue(BriefProperty, value);
    }

    public SignatureCapturePanel()
    {
        InitializeComponent();
    }

    private static void OnBriefChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SignatureCapturePanel panel && e.NewValue is string text)
            panel.BriefText.Text = string.IsNullOrWhiteSpace(text) ? "Sign in the box below." : text;
    }

    public void ClearPad()
    {
        Pad.Children.Clear();
        _activeStroke = null;
        _drawing = false;
        _strokeCount = 0;
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => ClearPad();

    private void Pad_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Pad);
        if (!point.Properties.IsLeftButtonPressed &&
            point.PointerDeviceType != PointerDeviceType.Pen &&
            point.PointerDeviceType != PointerDeviceType.Touch)
            return;

        _drawing = true;
        _activeStroke = new Polyline
        {
            Stroke = new SolidColorBrush(Color.FromArgb(255, 16, 24, 32)),
            StrokeThickness = 2.5,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        _activeStroke.Points.Add(point.Position);
        Pad.Children.Add(_activeStroke);
        _strokeCount++;
        Pad.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void Pad_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_drawing || _activeStroke is null) return;
        var point = e.GetCurrentPoint(Pad);
        if (point.Properties.IsLeftButtonPressed ||
            point.PointerDeviceType is PointerDeviceType.Pen or PointerDeviceType.Touch)
        {
            AppendPoint(point.Position);
            e.Handled = true;
        }
    }

    private void Pad_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_drawing) return;
        AppendPoint(e.GetCurrentPoint(Pad).Position);
        EndStroke(e.Pointer);
        e.Handled = true;
    }

    private void Pad_PointerCanceled(object sender, PointerRoutedEventArgs e) => EndStroke(e.Pointer);

    private void Pad_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        _drawing = false;
        _activeStroke = null;
    }

    private void AppendPoint(Point position)
    {
        if (_activeStroke is null) return;
        if (_activeStroke.Points.Count > 0)
        {
            var last = _activeStroke.Points[^1];
            var dx = position.X - last.X;
            var dy = position.Y - last.Y;
            if ((dx * dx) + (dy * dy) < 1.5) return;
        }

        _activeStroke.Points.Add(position);
    }

    private void EndStroke(Pointer pointer)
    {
        _drawing = false;
        _activeStroke = null;
        try { Pad.ReleasePointerCapture(pointer); } catch { /* already released */ }
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = SignerName.Trim();
        if (name.Length == 0)
        {
            Saved?.Invoke(this, new SignatureCapturedEventArgs(null, name, "Enter the signer's name."));
            return;
        }

        if (_strokeCount == 0 || Pad.Children.Count == 0)
        {
            Saved?.Invoke(this, new SignatureCapturedEventArgs(null, name, "Sign in the box before saving."));
            return;
        }

        try
        {
            var dataUrl = await ExportPngDataUrlAsync();
            if (dataUrl is null)
            {
                Saved?.Invoke(this, new SignatureCapturedEventArgs(null, name, "Could not export the signature image."));
                return;
            }

            Saved?.Invoke(this, new SignatureCapturedEventArgs(dataUrl, name, null));
        }
        catch (Exception ex)
        {
            Saved?.Invoke(this, new SignatureCapturedEventArgs(null, name, ex.Message));
        }
    }

    private async Task<string?> ExportPngDataUrlAsync()
    {
        const int width = 640;
        const int height = 160;
        var render = new RenderTargetBitmap();
        await render.RenderAsync(Pad, width, height);
        var pixels = await render.GetPixelsAsync();
        var buffer = pixels.ToArray();
        if (buffer.Length == 0) return null;

        using var stream = new InMemoryRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied,
            (uint)render.PixelWidth,
            (uint)render.PixelHeight,
            96,
            96,
            buffer);
        await encoder.FlushAsync();

        stream.Seek(0);
        var outBytes = new byte[stream.Size];
        await stream.AsStream().ReadExactlyAsync(outBytes, 0, (int)stream.Size);
        return "data:image/png;base64," + Convert.ToBase64String(outBytes);
    }
}

public sealed class SignatureCapturedEventArgs : EventArgs
{
    public SignatureCapturedEventArgs(string? imageDataUrl, string signerName, string? error)
    {
        ImageDataUrl = imageDataUrl;
        SignerName = signerName;
        Error = error;
    }

    public string? ImageDataUrl { get; }
    public string SignerName { get; }
    public string? Error { get; }
}
