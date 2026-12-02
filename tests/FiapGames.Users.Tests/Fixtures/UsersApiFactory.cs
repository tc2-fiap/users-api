using System.Net.Http.Headers;
using System.Security.Cryptography;
using FiapGames.Shared.Infrastructure.Auth;
using FiapGames.Shared.Infrastructure.Settings;
using FiapGames.Users.Api.Application.Abstractions;
using FiapGames.Users.Api.Consumers;
using MassTransit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FiapGames.Users.Tests.Fixtures;

/// <summary>
/// The real users-api (Program.cs, endpoints, authentication, migrations, the Admin/Player seed) in memory against the
/// fixture's Postgres. RabbitMQ is replaced by MassTransit's in-memory harness and Google's token check by a fake.
/// </summary>
public sealed class UsersApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "Admin-Test-2026!xyz";
    public const string PlayerEmail = "player@test.local";
    public const string PlayerPassword = "Player-Test-2026!xyz";

    private readonly PostgresFixture _postgres;
    private readonly string _privatePem;
    private readonly string _publicPem;

    public IGoogleTokenVerifier Google { get; } = Substitute.For<IGoogleTokenVerifier>();

    public UsersApiFactory(PostgresFixture postgres)
    {
        _postgres = postgres;
        using var rsa = RSA.Create(2048);
        _privatePem = rsa.ExportPkcs8PrivateKeyPem();
        _publicPem = rsa.ExportSubjectPublicKeyInfoPem();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("Postgres:Host", _postgres.Host);
        builder.UseSetting("Postgres:Port", _postgres.Port.ToString());
        builder.UseSetting("Postgres:Database", "postgres");
        builder.UseSetting("Postgres:Username", "postgres");
        builder.UseSetting("Postgres:Password", "postgres");
        builder.UseSetting("Postgres:SearchPath", "public");
        builder.UseSetting("Jwt:PublicKeyPem", _publicPem);
        builder.UseSetting("Jwt:PrivateKeyPem", _privatePem);
        builder.UseSetting("Jwt:Issuer", "FiapGames");
        builder.UseSetting("Jwt:Audience", "FiapGames.Client");
        builder.UseSetting("Admin:Email", AdminEmail);
        builder.UseSetting("Admin:Password", AdminPassword);
        builder.UseSetting("Player:Email", PlayerEmail);
        builder.UseSetting("Player:Password", PlayerPassword);
        builder.UseSetting("Google:ClientId", "test-client-id");

        builder.ConfigureTestServices(services =>
        {
            RemoveRabbitMqBus(services);
            services.AddMassTransitTestHarness(x => x.AddConsumer<TokenRevokedConsumer>());

            services.RemoveAll<IGoogleTokenVerifier>();
            services.AddSingleton(Google);
        });
    }

    // MassTransit 8.3 has no public "remove my registration": drop every descriptor it added so the harness can register
    // the same consumer on an in-memory bus instead of RabbitMQ.
    private static void RemoveRabbitMqBus(IServiceCollection services)
    {
        var mt = services.Where(d =>
            (d.ServiceType.Assembly.GetName().Name?.StartsWith("MassTransit", StringComparison.Ordinal) ?? false)
            || (d.ImplementationType?.Assembly.GetName().Name?.StartsWith("MassTransit", StringComparison.Ordinal) ?? false)).ToList();
        foreach (var descriptor in mt)
            services.Remove(descriptor);
    }

    public string Token(Guid userId, string role = "Player")
    {
        var settings = Options.Create(new JwtSettings
        {
            PrivateKeyPem = _privatePem, PublicKeyPem = _publicPem, Issuer = "FiapGames", Audience = "FiapGames.Client", ExpiryMinutes = 30
        });
        return new JwtTokenService(settings).GenerateToken(userId, $"{userId:N}@test.local", role);
    }

    public HttpClient ClientFor(Guid userId, string role = "Player")
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(userId, role));
        return client;
    }
}
