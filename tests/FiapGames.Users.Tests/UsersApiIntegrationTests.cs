using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FiapGames.Users.Api.Application.Abstractions;
using FiapGames.Users.Tests.Fixtures;
using NSubstitute;

namespace FiapGames.Users.Tests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public class UsersApiIntegrationTests : IDisposable
{
    private readonly UsersApiFactory? _factory;

    public UsersApiIntegrationTests(PostgresFixture postgres)
    {
        if (postgres.UnavailableReason is null)
            _factory = new UsersApiFactory(postgres);
    }

    public void Dispose() => _factory?.Dispose();

    private UsersApiFactory Factory => _factory ?? throw new Xunit.SkipException("Docker/Postgres is not available for the integration tests.");

    private const string StrongPassword = "Str0ng-Passw0rd!x";

    private static string NewEmail() => $"api{Guid.NewGuid():N}@test.local";

    private async Task<JsonElement> Register(string email, string password = StrongPassword)
    {
        var response = await Factory.CreateClient().PostAsJsonAsync("/api/users/register", new { name = "Api User", email, password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static HttpRequestMessage Login(string email, string password, bool returnToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/users/login") { Content = JsonContent.Create(new { email, password }) };
        if (returnToken) request.Headers.Add("X-Return-Token", "true");
        return request;
    }

    private async Task<string> LoginToken(string email, string password)
    {
        var response = await Factory.CreateClient().SendAsync(Login(email, password, true));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private HttpClient Bearer(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add("Authorization", "Bearer " + token);
        return client;
    }

    [SkippableFact]
    public async Task Metrics_count_registrations_and_logins_without_exposing_who()
    {
        var email = NewEmail();
        await Register(email);
        await LoginToken(email, StrongPassword);
        await Factory.CreateClient().SendAsync(Login(email, "wrong-Passw0rd!", false));

        var metrics = await (await Factory.CreateClient().GetAsync("/metrics")).Content.ReadAsStringAsync();

        Assert.Matches(@"fiapgames_users_registrations_total\{result=""success""\} [1-9]", metrics);
        Assert.Matches(@"fiapgames_users_logins_total\{result=""success""\} [1-9]", metrics);
        Assert.Matches(@"fiapgames_users_logins_total\{result=""invalid_credentials""\} [1-9]", metrics);
        Assert.DoesNotContain(email, metrics);
    }

    [SkippableFact]
    public async Task Health_version_and_config_are_public()
    {
        var client = Factory.CreateClient();

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/version")).StatusCode);
        var config = await client.GetFromJsonAsync<JsonElement>("/api/users/config");
        Assert.True(config.GetProperty("googleSignInEnabled").GetBoolean());
    }

    [SkippableFact]
    public async Task Registration_validates_rejects_duplicates_and_never_creates_an_admin()
    {
        var email = NewEmail();
        var created = await Register(email);
        Assert.Equal("Player", created.GetProperty("role").GetString());

        var duplicate = await Factory.CreateClient().PostAsJsonAsync("/api/users/register", new { name = "Dup", email, password = StrongPassword });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var weak = await Factory.CreateClient().PostAsJsonAsync("/api/users/register", new { name = "Weak", email = NewEmail(), password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
    }

    [SkippableFact]
    public async Task Login_sets_an_httponly_samesite_cookie_and_keeps_the_token_out_of_the_body()
    {
        var email = NewEmail();
        await Register(email);

        var response = await Factory.CreateClient().SendAsync(Login(email, StrongPassword, returnToken: false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("fiap_session=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Null((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString());
    }

    [SkippableFact]
    public async Task The_token_is_returned_only_when_asked_for_and_works_as_a_bearer()
    {
        var email = NewEmail();
        await Register(email);

        var token = await LoginToken(email, StrongPassword);
        var me = await Bearer(token).GetFromJsonAsync<JsonElement>("/api/users/me");

        Assert.Equal(email, me.GetProperty("email").GetString());
        Assert.Equal("Player", me.GetProperty("role").GetString());
    }

    [SkippableFact]
    public async Task Wrong_credentials_are_refused_and_five_failures_lock_the_account()
    {
        var email = NewEmail();
        await Register(email);

        Assert.Equal(HttpStatusCode.BadRequest, (await Factory.CreateClient().SendAsync(Login("", "", false))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Factory.CreateClient().SendAsync(Login("nobody@test.local", StrongPassword, false))).StatusCode);
        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await Factory.CreateClient().SendAsync(Login(email, "Wrong-Passw0rd!x", false))).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Factory.CreateClient().SendAsync(Login(email, StrongPassword, false))).StatusCode);
    }

    [SkippableFact]
    public async Task The_cookie_authenticates_reads_and_a_cookie_write_needs_the_csrf_header()
    {
        var email = NewEmail();
        await Register(email);
        var token = await LoginToken(email, StrongPassword);

        var read = new HttpRequestMessage(HttpMethod.Get, "/api/users/me");
        read.Headers.Add("Cookie", "fiap_session=" + token);
        Assert.Equal(HttpStatusCode.OK, (await Factory.CreateClient().SendAsync(read)).StatusCode);

        var forged = new HttpRequestMessage(HttpMethod.Post, "/api/users/logout");
        forged.Headers.Add("Cookie", "fiap_session=" + token);
        Assert.Equal(HttpStatusCode.Forbidden, (await Factory.CreateClient().SendAsync(forged)).StatusCode);
    }

    [SkippableFact]
    public async Task Logout_clears_the_cookie_and_revokes_the_token_everywhere()
    {
        var email = NewEmail();
        await Register(email);
        var token = await LoginToken(email, StrongPassword);

        var logout = new HttpRequestMessage(HttpMethod.Post, "/api/users/logout");
        logout.Headers.Add("Cookie", "fiap_session=" + token);
        logout.Headers.Add("X-Requested-With", "fiap-web");
        var response = await Factory.CreateClient().SendAsync(logout);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("fiap_session=;", StringComparison.Ordinal) || c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));

        // The revocation travels as an event; the in-memory bus delivers it to TokenRevokedConsumer shortly after.
        HttpStatusCode status = HttpStatusCode.OK;
        for (var i = 0; i < 50 && status != HttpStatusCode.Unauthorized; i++)
        {
            status = (await Bearer(token).GetAsync("/api/users/me")).StatusCode;
            if (status != HttpStatusCode.Unauthorized) await Task.Delay(100);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [SkippableFact]
    public async Task Anonymous_calls_are_401_and_a_player_is_403_on_admin_routes()
    {
        var email = NewEmail();
        await Register(email);
        var player = Bearer(await LoginToken(email, StrongPassword));
        var anonymous = Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/users/")).StatusCode);
        foreach (var path in new[] { "/api/users/", "/api/users/admin/events", "/api/users/admin/search", $"/api/users/{Guid.NewGuid()}", "/api/users/version" })
            Assert.Equal(HttpStatusCode.Forbidden, (await player.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.PutAsJsonAsync($"/api/users/{Guid.NewGuid()}/role", new { role = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await player.DeleteAsync($"/api/users/{Guid.NewGuid()}")).StatusCode);
    }

    [SkippableFact]
    public async Task The_seeded_admin_manages_users_and_cannot_demote_or_delete_itself()
    {
        var adminToken = await LoginToken(UsersApiFactory.AdminEmail, UsersApiFactory.AdminPassword);
        var admin = Bearer(adminToken);
        var email = NewEmail();
        var created = await Register(email);
        var id = created.GetProperty("id").GetGuid();
        var adminId = (await admin.GetFromJsonAsync<JsonElement>("/api/users/me")).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/users/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users/?pageSize=5")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users/admin/search?name=Api")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users/admin/events?eventType=UserCreatedEvent")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users/version")).StatusCode);

        var renamed = await admin.PutAsJsonAsync($"/api/users/{id}", new { name = "Renamed", email });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/users/{id}", new { name = "", email = "not-an-email" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/users/{id}/role", new { role = 1 })).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/users/{adminId}/role", new { role = 0 })).StatusCode);
        Assert.NotEqual(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/users/{adminId}")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/users/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/users/{id}")).StatusCode);
    }

    [SkippableFact]
    public async Task Names_endpoint_returns_masked_display_names_without_emails()
    {
        var email = NewEmail();
        var id = (await Register(email)).GetProperty("id").GetGuid();
        var player = Bearer(await LoginToken(email, StrongPassword));

        var body = await player.GetStringAsync($"/api/users/names?ids={id},not-a-guid,{id}");

        Assert.Contains(id.ToString(), body);
        Assert.DoesNotContain("@", body);
    }

    [SkippableFact]
    public async Task Google_sign_in_creates_then_reuses_the_account_and_refuses_a_bad_token()
    {
        var subject = "sub-" + Guid.NewGuid();
        var email = NewEmail();
        Factory.Google.VerifyAsync("good", Arg.Any<CancellationToken>()).Returns(new GoogleIdentity(subject, email, "Google Person"));
        Factory.Google.VerifyAsync("bad", Arg.Any<CancellationToken>()).Returns((GoogleIdentity?)null);

        var first = await Factory.CreateClient().PostAsJsonAsync("/api/users/login/google", new { idToken = "good" });
        var second = await Factory.CreateClient().PostAsJsonAsync("/api/users/login/google", new { idToken = "good" });
        var bad = await Factory.CreateClient().PostAsJsonAsync("/api/users/login/google", new { idToken = "bad" });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);
    }
}
