using Microsoft.Extensions.DependencyInjection;

namespace Bible2PPT.Services.ObsService;

public static class DependencyInjection
{
    public static IServiceCollection AddObsService(this IServiceCollection services, string stylePath)
    {
        services.AddSingleton<VerseLookupService>();
        services.AddSingleton(provider => new ObsOverlayServer(provider.GetRequiredService<VerseLookupService>(), stylePath));

        return services;
    }
}
