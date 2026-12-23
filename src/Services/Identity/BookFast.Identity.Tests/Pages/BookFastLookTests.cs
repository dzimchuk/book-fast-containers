using BookFast.Identity.Tests.Registration;
using System.Net;

namespace BookFast.Identity.Tests.Pages
{
    public class LookFixture(IdentityApiFixture fixture) : RegistrationFixture(fixture, requireConfirmedAccount: null, useIdentityCookie: true);

    public class BookFastLookTests(LookFixture fixture) : IClassFixture<LookFixture>
    {
        private const string TokenStylesheet = "/_content/BookFast.Web.UI/css/bookfast-tokens.css";
        private const string ControlsStylesheet = "/_content/BookFast.Web.UI/css/bookfast-controls.css";
        private const string FluentWebComponents = "/_content/Microsoft.FluentUI.AspNetCore.Components/Microsoft.FluentUI.AspNetCore.Components.lib.module.js";

        public static TheoryData<string> AnonymousPages =>
        [
            "/Identity/Account/Login",
            "/Identity/Account/Register",
            "/Identity/Account/RegisterConfirmation?email=a%40registration.test",
            "/Identity/Account/ResendEmailConfirmation",
            "/Identity/Account/ForgotPassword",
            "/Identity/Account/ForgotPasswordConfirmation",
            "/Identity/Account/ResetPassword?code=Zm9v",
            "/Identity/Account/ResetPasswordConfirmation",
            "/Identity/Account/Logout",
            "/",
        ];

        public static TheoryData<string> ManagePages =>
        [
            "/Identity/Account/Manage",
            "/Identity/Account/Manage/Email",
            "/Identity/Account/Manage/ChangePassword",
            "/Identity/Account/Manage/TwoFactorAuthentication",
            "/Identity/Account/Manage/PersonalData",
            "/Identity/Account/Manage/DeletePersonalData",
        ];

        [Theory]
        [MemberData(nameof(AnonymousPages))]
        public async Task AnonymousPagesWearTheBookFastLook(string url)
        {
            var html = await GetOkAsync(url);

            AssertBookFastLook(html);
        }

        [Fact]
        public async Task ConfirmEmailPageWearsTheBookFastLook()
        {
            const string email = "look1@registration.test";
            await fixture.SignUpAndSignInAsync(email);

            var html = await GetOkAsync($"/Identity/Account/ConfirmEmail?userId={await fixture.GetUserIdAsync(email)}&code=Zm9v");

            AssertBookFastLook(html);
            Assert.Contains("<fluent-message-bar intent=\"error\"", html);
            Assert.Contains("Error confirming your email.", html);
        }

        [Theory]
        [InlineData("/Identity/Account/Login", "login-submit")]
        [InlineData("/Identity/Account/Register", "registerSubmit")]
        public async Task FormPagesUseBookFastControlsAndKeepTheirForm(string url, string submitId)
        {
            var html = await GetOkAsync(url);

            Assert.Contains("bf-input", html);
            Assert.Contains("bf-btn bf-btn--primary", html);
            Assert.Contains($"id=\"{submitId}\"", html);
            Assert.Contains("name=\"__RequestVerificationToken\"", html);
        }

        [Fact]
        public async Task FailedSignInShowsTheErrorInTheBookFastLook()
        {
            var response = await fixture.SubmitAsync(fixture.CreateBrowser(), "/Identity/Account/Login", new Dictionary<string, string>
            {
                ["Input.Email"] = "nobody@registration.test",
                ["Input.Password"] = "Wr0ng-password",
                ["Input.RememberMe"] = "false"
            });
            var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Invalid login attempt.", html);
            AssertBookFastLook(html);
        }

        [Theory]
        [MemberData(nameof(ManagePages))]
        public async Task ManagePagesRenderInTheBookFastLayout(string url)
        {
            var browser = await fixture.SignUpAndSignInAsync($"manage{Math.Abs(url.GetHashCode())}@registration.test");

            var response = await fixture.GetPageAsync(url, browser);
            var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            AssertBookFastLook(html);
            Assert.Contains("id=\"change-password\"", html);
        }

        [Fact]
        public async Task ManageActionsStillWork()
        {
            var browser = await fixture.SignUpAndSignInAsync("look3@registration.test");

            var response = await fixture.SubmitAsync(browser, "/Identity/Account/Manage/ChangePassword", new Dictionary<string, string>
            {
                ["Input.OldPassword"] = RegistrationFixture.Password,
                ["Input.NewPassword"] = "N3w-P@ssw0rd",
                ["Input.ConfirmPassword"] = "N3w-P@ssw0rd"
            });

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

            var page = await fixture.GetPageAsync("/Identity/Account/Manage/ChangePassword", browser);
            var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains("<fluent-message-bar intent=\"success\"", html);
            Assert.Contains("Your password has been changed.", html);
        }

        [Theory]
        [InlineData(TokenStylesheet, "text/css")]
        [InlineData(ControlsStylesheet, "text/css")]
        [InlineData(FluentWebComponents, "javascript")]
        public async Task SharedAssetsAreServedByIdentity(string url, string contentType)
        {
            var response = await fixture.GetPageAsync(url);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains(contentType, response.Content.Headers.ContentType.ToString());
        }

        private async Task<string> GetOkAsync(string url)
        {
            var response = await fixture.GetPageAsync(url);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        }

        private static void AssertBookFastLook(string html)
        {
            Assert.Contains(TokenStylesheet, html);
            Assert.Contains(ControlsStylesheet, html);
            Assert.Contains(FluentWebComponents, html);
            Assert.Contains("<body class=\"bf-body\"", html);
            Assert.Contains("class=\"bf-header", html);
        }
    }
}
