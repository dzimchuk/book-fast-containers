using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BookFast.Identity.Tests.Clients
{
    internal sealed partial class CodeFlowClient(
        WebApplicationFactory<Program> factory, string clientId, string clientSecret, string redirectUri, string scope)
    {
        public async Task<JsonElement> SignInAsync(string email, string password)
        {
            using var browser = CreateBrowser();
            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            var authorizeUrl = $"/connect/authorize?client_id={clientId}&response_type=code"
                + $"&redirect_uri={Uri.EscapeDataString(redirectUri)}"
                + $"&scope={Uri.EscapeDataString(scope)}"
                + $"&code_challenge={challenge}&code_challenge_method=S256&state=xyz";

            var toLogin = await browser.GetAsync(authorizeUrl, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, toLogin.StatusCode);
            var loginUrl = toLogin.Headers.Location!.OriginalString;

            var loginPage = await browser.GetStringAsync(loginUrl, TestContext.Current.CancellationToken);
            var antiforgery = AntiforgeryToken().Match(loginPage).Groups["token"].Value;
            var login = await browser.PostAsync(loginUrl, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = email,
                ["Input.Password"] = password,
                ["Input.RememberMe"] = "false",
                ["__RequestVerificationToken"] = antiforgery,
            }), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);

            var authorized = await browser.GetAsync(login.Headers.Location!.OriginalString, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, authorized.StatusCode);
            var redirect = authorized.Headers.Location!;
            Assert.StartsWith(redirectUri, redirect.ToString());
            var code = System.Web.HttpUtility.ParseQueryString(redirect.Query)["code"];
            Assert.False(string.IsNullOrEmpty(code));

            return await PostTokenAsync(browser, new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code!,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = redirectUri,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            });
        }

        public async Task<JsonElement> RefreshAsync(string refreshToken)
        {
            using var browser = CreateBrowser();
            return await PostTokenAsync(browser, new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            });
        }

        public static JsonElement Payload(string jwt)
        {
            var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            return JsonDocument.Parse(Convert.FromBase64String(payload)).RootElement;
        }

        private HttpClient CreateBrowser() =>
            factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        private static async Task<JsonElement> PostTokenAsync(HttpClient client, Dictionary<string, string> form)
        {
            var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(form), TestContext.Current.CancellationToken);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(response.IsSuccessStatusCode, body);
            return JsonDocument.Parse(body).RootElement;
        }

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"(?<token>[^\"]+)\"")]
        private static partial Regex AntiforgeryToken();
    }
}
