using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;

namespace WorkshopOS.Client.Services;

/// <summary>Lightweight Win32 tray tip for ready jobs / low stock / offline.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly DispatcherQueue? _queue = DispatcherQueue.GetForCurrentThread();
    private NOTIFYICONDATA _data;
    private bool _added;
    private IntPtr _hwnd;

    public void Attach(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = hwnd,
            uID = 1,
            uFlags = NIF_ICON | NIF_TIP | NIF_MESSAGE,
            uCallbackMessage = 0x8001,
            szTip = "Workshop OS",
            hIcon = LoadIcon(IntPtr.Zero, (IntPtr)32512),
        };
        if (Shell_NotifyIcon(NIM_ADD, ref _data)) _added = true;
    }

    public void UpdateTip(string tip)
    {
        if (!_added) return;
        _data.szTip = tip.Length > 120 ? tip[..120] : tip;
        _data.uFlags = NIF_TIP;
        Shell_NotifyIcon(NIM_MODIFY, ref _data);
    }

    public void Balloon(string title, string body)
    {
        if (!_added) return;
        void show()
        {
            _data.uFlags = NIF_INFO;
            _data.szInfoTitle = title.Length > 60 ? title[..60] : title;
            _data.szInfo = body.Length > 250 ? body[..250] : body;
            _data.dwInfoFlags = 1;
            Shell_NotifyIcon(NIM_MODIFY, ref _data);
        }
        if (_queue is null || _queue.HasThreadAccess) show();
        else _queue.TryEnqueue(show);
    }

    public void Dispose()
    {
        if (!_added) return;
        Shell_NotifyIcon(NIM_DELETE, ref _data);
        _added = false;
    }

    private const uint NIM_ADD = 0;
    private const uint NIM_MODIFY = 1;
    private const uint NIM_DELETE = 2;
    private const uint NIF_MESSAGE = 0x01;
    private const uint NIF_ICON = 0x02;
    private const uint NIF_TIP = 0x04;
    private const uint NIF_INFO = 0x10;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIcon(IntPtr hInstance, IntPtr lpIconName);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }
}
