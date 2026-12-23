using BookFast.Identity.Infrastructure;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace BookFast.Identity
{
    internal class OpenIddictConfiguration : IHostedService
    {
        private readonly IServiceProvider serviceProvider;

        public OpenIddictConfiguration(IServiceProvider serviceProvider)
        {
            this.serviceProvider = serviceProvider;
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            ApplyMigrations();

            using var scope = serviceProvider.CreateScope();

            await CreateApplicationAsync(scope, cancellationToken);
            await CreateScopesAsync(scope, cancellationToken);

            void ApplyMigrations()
            {
                using var scope = serviceProvider.CreateScope();
                MigrationExtensions.ApplyMigration(scope);
            }

            static async Task CreateApplicationAsync(IServiceScope scope, CancellationToken cancellationToken)
            {
                var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

                if (await manager.FindByClientIdAsync("swagger-ui", cancellationToken) is null)
                {
                    await manager.CreateAsync(new OpenIddictApplicationDescriptor
                    {
                        ClientId = "swagger-ui",
                        ConsentType = ConsentTypes.Implicit,
                        DisplayName = "Swagger UI client",
                        ClientType = ClientTypes.Public,
                        PostLogoutRedirectUris =
                        {
                            new Uri("https://localhost:5001"), // Identity
                            new Uri("https://localhost:5101"), // PropertyManagement
                            new Uri("https://localhost:5201"), // Search
                            new Uri("https://localhost:5301"), // Booking
                        },
                        RedirectUris =
                        {
                            new Uri("https://localhost:5001/swagger/oauth2-redirect.html"),
                            new Uri("https://localhost:5101/swagger/oauth2-redirect.html"),
                            new Uri("https://localhost:5201/swagger/oauth2-redirect.html"),
                            new Uri("https://localhost:5301/swagger/oauth2-redirect.html")
                        },
                        Permissions =
                        {
                            Permissions.Endpoints.Authorization,
                            Permissions.Endpoints.EndSession,
                            Permissions.Endpoints.Token,

                            Permissions.GrantTypes.AuthorizationCode,
                            Permissions.GrantTypes.RefreshToken,

                            Permissions.ResponseTypes.Code,

                            Permissions.Scopes.Email,
                            Permissions.Scopes.Profile,
                            Permissions.Scopes.Roles,
                            Permissions.Prefixes.Scope + "provider",
                            Permissions.Prefixes.Scope + "customer"
                        },
                        Requirements =
                        {
                            Requirements.Features.ProofKeyForCodeExchange
                        }
                    });
                }

                if (await manager.FindByClientIdAsync("postman", cancellationToken) is null)
                {
                    await manager.CreateAsync(new OpenIddictApplicationDescriptor
                    {
                        ClientId = "postman",
                        ConsentType = ConsentTypes.Implicit,
                        DisplayName = "Postman",
                        ClientType = ClientTypes.Public,
                        RedirectUris =
                        {
                            new Uri("https://oauth.pstmn.io/v1/callback")
                        },
                        Permissions =
                        {
                            Permissions.Endpoints.Authorization,
                            Permissions.Endpoints.EndSession,
                            Permissions.Endpoints.Token,

                            Permissions.GrantTypes.AuthorizationCode,
                            Permissions.GrantTypes.RefreshToken,

                            Permissions.ResponseTypes.Code,

                            Permissions.Scopes.Email,
                            Permissions.Scopes.Profile,
                            Permissions.Scopes.Roles,
                            Permissions.Prefixes.Scope + "provider",
                            Permissions.Prefixes.Scope + "customer"
                        },
                        Requirements =
                        {
                            Requirements.Features.ProofKeyForCodeExchange
                        }
                    }, cancellationToken);
                }

                // 5401/5501 are the docker-compose host ports, 6401/6501 are the ports `dotnet run` uses
                await CreateAppClientAsync(manager, "guest-app", "guest-app-development-secret", "BookFast Guest app", "customer", [5401, 6401], cancellationToken);
                await CreateAppClientAsync(manager, "provider-app", "provider-app-development-secret", "BookFast Provider app", "provider", [5501, 6501], cancellationToken);

                //if (await manager.FindByClientIdAsync("service-client", cancellationToken) is null)
                //{
                //    await manager.CreateAsync(new OpenIddictApplicationDescriptor
                //    {
                //        ClientId = "service-client",
                //        ClientSecret = "service-client-secret",
                //        DisplayName = "Backend service client",
                //        Permissions =
                //        {
                //            Permissions.Endpoints.Token,

                //            Permissions.GrantTypes.ClientCredentials,

                //            Permissions.Prefixes.Scope + "provider",

                //            Permissions.ResponseTypes.Token
                //        }
                //    }, cancellationToken);
                //}
            }

            static async Task CreateAppClientAsync(
                IOpenIddictApplicationManager manager, string clientId, string secret, string displayName, string appScope, int[] localPorts, CancellationToken cancellationToken)
            {
                if (await manager.FindByClientIdAsync(clientId, cancellationToken) is not null)
                {
                    return;
                }

                var descriptor = new OpenIddictApplicationDescriptor
                {
                    ClientId = clientId,
                    ClientSecret = secret,
                    ConsentType = ConsentTypes.Implicit,
                    DisplayName = displayName,
                    ClientType = ClientTypes.Confidential,
                    Permissions =
                    {
                        Permissions.Endpoints.Authorization,
                        Permissions.Endpoints.EndSession,
                        Permissions.Endpoints.Token,

                        Permissions.GrantTypes.AuthorizationCode,
                        Permissions.GrantTypes.RefreshToken,

                        Permissions.ResponseTypes.Code,

                        Permissions.Scopes.Email,
                        Permissions.Scopes.Profile,
                        Permissions.Scopes.Roles,
                        Permissions.Prefixes.Scope + Scopes.OfflineAccess,
                        Permissions.Prefixes.Scope + appScope
                    },
                    Requirements =
                    {
                        Requirements.Features.ProofKeyForCodeExchange
                    }
                };

                foreach (var port in localPorts)
                {
                    descriptor.RedirectUris.Add(new Uri($"http://localhost:{port}/signin-oidc"));
                    descriptor.PostLogoutRedirectUris.Add(new Uri($"http://localhost:{port}/signout-callback-oidc"));
                }

                await manager.CreateAsync(descriptor, cancellationToken);
            }
            static async Task CreateScopesAsync(IServiceScope scope, CancellationToken cancellationToken)
            {
                var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictScopeManager>();

                if (await manager.FindByNameAsync("provider", cancellationToken) is null)
                {
                    await manager.CreateAsync(new OpenIddictScopeDescriptor
                    {
                        Name = "provider",
                        Resources =
                        {
                            "Identity",
                            "PropertyManagement",
                            "Search",
                            "Booking"
                        }
                    }, cancellationToken);
                }

                if (await manager.FindByNameAsync("customer", cancellationToken) is null)
                {
                    await manager.CreateAsync(new OpenIddictScopeDescriptor
                    {
                        Name = "customer",
                        Resources =
                        {
                            "Booking",
                            "Search"
                        }
                    }, cancellationToken);
                }
            }
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
