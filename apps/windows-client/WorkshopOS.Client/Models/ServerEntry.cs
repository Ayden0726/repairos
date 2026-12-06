namespace WorkshopOS.Client.Models;

/// <summary>Typed server row for WinUI ListView binding (plain strings crash WinRT TextBlock casting).</summary>
public sealed class ServerEntry
{
    public string Label { get; init; } = "";
    public string Url { get; init; } = "";

    public override string ToString() => Label;
}
