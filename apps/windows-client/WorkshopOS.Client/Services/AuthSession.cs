using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

public sealed class AuthSession
{
    public UserDto? User { get; private set; }
    public bool IsSignedIn => User is not null;

    public void SetUser(UserDto? user) => User = user;
    public void Clear() => User = null;
}
