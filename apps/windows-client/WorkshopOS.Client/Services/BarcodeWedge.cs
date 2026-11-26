using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;

namespace WorkshopOS.Client.Services;

/// <summary>Keyboard-wedge barcode scanners type fast then press Enter.</summary>
public sealed class BarcodeWedge
{
    private string _buffer = "";
    private DateTime _last = DateTime.MinValue;
    private readonly int _gapMs;

    public BarcodeWedge(int gapMs = 50) => _gapMs = gapMs;

    public event Action<string>? Scanned;

    public void Attach(UIElement root)
    {
        root.CharacterReceived += OnChar;
        root.KeyDown += OnKey;
    }

    private void OnChar(UIElement sender, CharacterReceivedRoutedEventArgs e)
    {
        var now = DateTime.UtcNow;
        if ((now - _last).TotalMilliseconds > _gapMs * 8) _buffer = "";
        _last = now;
        if (e.Character is >= ' ' and <= '~')
        {
            _buffer += e.Character;
            if (_buffer.Length > 64) _buffer = _buffer[^64..];
        }
    }

    private void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Enter) return;
        var text = _buffer.Trim();
        _buffer = "";
        if (text.Length >= 4) Scanned?.Invoke(text);
    }
}
