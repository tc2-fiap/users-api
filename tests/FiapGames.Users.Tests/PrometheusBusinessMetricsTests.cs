using System.Text;
using FiapGames.Users.Api.Application.Abstractions;
using FiapGames.Users.Api.Infrastructure.Telemetry;
using Prometheus;

namespace FiapGames.Users.Tests;

public class PrometheusBusinessMetricsTests
{
    private static async Task<string> Export(CollectorRegistry registry)
    {
        using var stream = new MemoryStream();
        await registry.CollectAndExportAsTextAsync(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static (PrometheusBusinessMetrics Metrics, CollectorRegistry Registry) Create()
    {
        var registry = Metrics.NewCustomRegistry();
        return (new PrometheusBusinessMetrics(Metrics.WithCustomRegistry(registry)), registry);
    }

    [Fact]
    public async Task Every_series_exists_at_zero_before_the_first_event()
    {
        var (_, registry) = Create();

        var text = await Export(registry);

        foreach (var outcome in Enum.GetValues<LoginOutcome>())
            Assert.Contains($"fiapgames_users_logins_total{{result=\"{PrometheusBusinessMetrics.Label(outcome)}\"}} 0", text);
        foreach (var outcome in Enum.GetValues<RegistrationOutcome>())
            Assert.Contains($"fiapgames_users_registrations_total{{result=\"{PrometheusBusinessMetrics.Label(outcome)}\"}} 0", text);
    }

    [Fact]
    public async Task An_event_increments_only_its_own_series()
    {
        var (metrics, registry) = Create();

        metrics.LoginAttempted(LoginOutcome.Success);
        metrics.LoginAttempted(LoginOutcome.Success);
        metrics.LoginAttempted(LoginOutcome.Locked);
        metrics.RegistrationAttempted(RegistrationOutcome.EmailAlreadyRegistered);

        var text = await Export(registry);
        Assert.Contains("fiapgames_users_logins_total{result=\"success\"} 2", text);
        Assert.Contains("fiapgames_users_logins_total{result=\"locked\"} 1", text);
        Assert.Contains("fiapgames_users_logins_total{result=\"invalid_credentials\"} 0", text);
        Assert.Contains("fiapgames_users_registrations_total{result=\"email_already_registered\"} 1", text);
        Assert.Contains("fiapgames_users_registrations_total{result=\"success\"} 0", text);
    }

    [Fact]
    public void Labels_are_distinct_snake_case_and_carry_no_user_data()
    {
        var labels = Enum.GetValues<LoginOutcome>().Select(PrometheusBusinessMetrics.Label)
            .Concat(Enum.GetValues<RegistrationOutcome>().Select(PrometheusBusinessMetrics.Label)).ToList();

        Assert.All(labels, l => Assert.Matches("^[a-z_]+$", l));
        Assert.Equal(Enum.GetValues<LoginOutcome>().Length, Enum.GetValues<LoginOutcome>().Select(PrometheusBusinessMetrics.Label).Distinct().Count());
    }
}
