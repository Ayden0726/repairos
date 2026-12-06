using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI.Core;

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
        Loaded += (_, _) =>
        {
            // WinUI 3 InkPresenter uses Windows.UI.Core.CoreInputDeviceTypes
            Pad.InkPresenter.InputDeviceTypes =
                CoreInputDeviceTypes.Pen |
                CoreInputDeviceTypes.Touch |
                CoreInputDeviceTypes.Mouse;
        };
    }

    private static void OnBriefChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is SignatureCapturePanel panel && e.NewValue is string text)
            panel.BriefText.Text = string.IsNullOrWhiteSpace(text) ? "Sign in the box below." : text;
    }

    public void ClearPad()
    {
        Pad.InkPresenter.StrokeContainer.Clear();
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => ClearPad();

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var name = SignerName.Trim();
        if (name.Length == 0)
        {
            Saved?.Invoke(this, new SignatureCapturedEventArgs(null, name, "Enter the signer's name."));
            return;
        }

        if (Pad.InkPresenter.StrokeContainer.GetStrokes().Count == 0)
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
