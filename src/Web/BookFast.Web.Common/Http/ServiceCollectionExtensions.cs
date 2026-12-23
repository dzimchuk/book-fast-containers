using BookFast.Web.Common.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Common.Http
{
    public static class ServiceCollectionExtensions
    {
        public static IHttpClientBuilder AddServiceClient<TClient>(this IServiceCollection services, string serviceName, IConfiguration configuration)
            where TClient : class
        {
            return services.AddHttpClient<TClient>(serviceName, configuration).AddHttpMessageHandler<AccessTokenHandler>();
        }

        public static IHttpClientBuilder AddAnonymousServiceClient<TClient>(this IServiceCollection services, string serviceName, IConfiguration configuration)
            where TClient : class
        {
            return services.AddHttpClient<TClient>(serviceName, configuration);
        }

        private static IHttpClientBuilder AddHttpClient<TClient>(this IServiceCollection services, string serviceName, IConfiguration configuration)
            where TClient : class
        {
            var baseUrl = configuration[$"Services:{serviceName}:BaseUrl"];
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var address) || address.Scheme is not ("http" or "https"))
            {
                throw new InvalidOperationException($"Configuration value 'Services:{serviceName}:BaseUrl' must be an absolute HTTP URL.");
            }

            return services.AddHttpClient<TClient>(client =>
            {
                // A trailing slash makes relative request URIs append to the path instead of replacing its last segment.
                client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
                client.Timeout = TimeSpan.FromSeconds(15);
            });
        }
    }
}
