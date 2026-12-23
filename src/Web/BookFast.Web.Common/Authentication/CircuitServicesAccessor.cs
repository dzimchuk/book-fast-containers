using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace BookFast.Web.Common.Authentication;

/// <summary>
/// Gives code outside the circuit's DI scope (an <see cref="HttpClient"/>'s message handlers live in the factory's own
/// scope) a way to reach the services of the circuit that is running it, so a service call can find the signed-in user.
/// </summary>
internal sealed class CircuitServicesAccessor
{
    private static readonly AsyncLocal<IServiceProvider> Current = new();

    public IServiceProvider Services
    {
        get => Current.Value;
        set => Current.Value = value;
    }

    /// <summary>Makes each unit of work the circuit runs (events, renders, JS callbacks) see the circuit's services.</summary>
    internal sealed class Handler(IServiceProvider circuitServices, CircuitServicesAccessor accessor) : CircuitHandler
    {
        public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
            async context =>
            {
                accessor.Services = circuitServices;
                try
                {
                    await next(context);
                }
                finally
                {
                    accessor.Services = null;
                }
            };
    }
}

/// <summary>The signed-in user of whatever is making a service call: the circuit, or the HTTP request (prerendering).</summary>
internal sealed class CurrentUser(CircuitServicesAccessor circuit, IHttpContextAccessor httpContext)
{
    public async ValueTask<ClaimsPrincipal> GetAsync()
    {
        if (circuit.Services?.GetService<AuthenticationStateProvider>() is { } authenticationState)
        {
            return (await authenticationState.GetAuthenticationStateAsync()).User;
        }

        return httpContext.HttpContext?.User;
    }
}
