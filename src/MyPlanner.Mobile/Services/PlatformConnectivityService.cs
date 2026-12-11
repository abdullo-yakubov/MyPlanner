using MyPlanner.Application.Abstractions;

namespace MyPlanner.Mobile.Services;

internal sealed class PlatformConnectivityService : IConnectivityService
{
    public bool IsOnline => Connectivity.Current.NetworkAccess == NetworkAccess.Internet;
}
