using System.Runtime.InteropServices;

namespace WorkshopOS.Client.Services;

public static class SoundCues
{
    [DllImport("user32.dll")]
    private static extern bool MessageBeep(uint type);

    public static void Ready() => MessageBeep(0x00000040); // MB_ICONASTERISK
    public static void WalkIn() => MessageBeep(0x00000010); // MB_ICONHAND soft-ish
    public static void Alert() => MessageBeep(0x00000030);
}
