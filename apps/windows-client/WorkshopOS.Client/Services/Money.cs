namespace WorkshopOS.Client.Services;

public static class Money
{
    public static string Aud(long cents) => $"A${cents / 100m:0.00}";
}
