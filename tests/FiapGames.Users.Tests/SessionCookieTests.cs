using FiapGames.Shared.Infrastructure.Extensions;
using FiapGames.Shared.Infrastructure.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FiapGames.Users.Tests;

public class SessionCookieTests
{
    private static DefaultHttpContext Context(string method, Action<HttpRequest>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new JwtSettings()));
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        http.Request.Method = method;
        http.Response.Body = new MemoryStream();
        configure?.Invoke(http.Request);
        return http;
    }

    private static async Task<(int Status, bool Reached)> Run(DefaultHttpContext http)
    {
        var reached = false;
        var app = new ApplicationBuilder(http.RequestServices);
        app.UseCookieCsrfProtection();
        app.Run(_ => { reached = true; return Task.CompletedTask; });
        await app.Build()(http);
        return (http.Response.StatusCode, reached);
    }

    [Fact]
    public async Task Cookie_write_without_header_is_refused()
    {
        var (status, reached) = await Run(Context("POST", r => r.Headers.Cookie = "fiap_session=abc"));
        Assert.Equal(403, status);
        Assert.False(reached);
    }

    [Fact]
    public async Task Cookie_write_with_header_passes()
    {
        var (_, reached) = await Run(Context("POST", r => { r.Headers.Cookie = "fiap_session=abc"; r.Headers["X-Requested-With"] = "fiap-web"; }));
        Assert.True(reached);
    }

    [Fact]
    public async Task Cookie_write_flagged_cross_site_is_refused_even_with_header()
    {
        var (status, _) = await Run(Context("DELETE", r => { r.Headers.Cookie = "fiap_session=abc"; r.Headers["X-Requested-With"] = "x"; r.Headers["Sec-Fetch-Site"] = "cross-site"; }));
        Assert.Equal(403, status);
    }

    [Fact]
    public async Task Bearer_write_and_cookie_read_are_left_alone()
    {
        Assert.True((await Run(Context("POST", r => { r.Headers.Cookie = "fiap_session=abc"; r.Headers.Authorization = "Bearer t"; }))).Reached);
        Assert.True((await Run(Context("GET", r => r.Headers.Cookie = "fiap_session=abc"))).Reached);
    }

    [Fact]
    public void Access_token_prefers_header_then_cookie()
    {
        Assert.Equal("h", Context("GET", r => { r.Headers.Authorization = "Bearer h"; r.Headers.Cookie = "fiap_session=c"; }).GetAccessToken());
        Assert.Equal("c", Context("GET", r => r.Headers.Cookie = "fiap_session=c").GetAccessToken());
        Assert.Null(Context("GET").GetAccessToken());
    }
}
