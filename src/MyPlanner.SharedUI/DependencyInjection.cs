using Microsoft.Extensions.DependencyInjection;
using MyPlanner.SharedUI.State;

namespace MyPlanner.SharedUI;

public static class DependencyInjection
{
    public static IServiceCollection AddSharedUI(this IServiceCollection services)
    {
        services.AddScoped<AppearanceState>();
        return services;
    }
}
