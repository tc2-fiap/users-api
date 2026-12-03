using FiapGames.Users.Api.Application.Abstractions;
using Prometheus;

namespace FiapGames.Users.Api.Infrastructure.Telemetry;

/// <summary>Counters exposed on /metrics (scraped by Prometheus, shown on the Grafana business dashboard).</summary>
public sealed class PrometheusBusinessMetrics : IBusinessMetrics
{
    private readonly Counter _logins;
    private readonly Counter _registrations;

    // A registry can be passed in so tests read their own counters; the application uses the default one (the one /metrics serves).
    public PrometheusBusinessMetrics(IMetricFactory? factory = null)
    {
        factory ??= Metrics.DefaultFactory;

        _logins = factory.CreateCounter(
            "fiapgames_users_logins_total",
            "Login attempts by outcome.",
            new CounterConfiguration { LabelNames = ["result"] });
        _registrations = factory.CreateCounter(
            "fiapgames_users_registrations_total",
            "Registration attempts by outcome.",
            new CounterConfiguration { LabelNames = ["result"] });

        // Every series exists from the first scrape, at zero, so rate() and "no logins yet" both work.
        foreach (var outcome in Enum.GetValues<LoginOutcome>()) _logins.WithLabels(Label(outcome)).Publish();
        foreach (var outcome in Enum.GetValues<RegistrationOutcome>()) _registrations.WithLabels(Label(outcome)).Publish();
    }

    public void LoginAttempted(LoginOutcome outcome) => _logins.WithLabels(Label(outcome)).Inc();

    public void RegistrationAttempted(RegistrationOutcome outcome) => _registrations.WithLabels(Label(outcome)).Inc();

    public static string Label(LoginOutcome outcome) => outcome switch
    {
        LoginOutcome.Success => "success",
        LoginOutcome.InvalidCredentials => "invalid_credentials",
        LoginOutcome.Locked => "locked",
        LoginOutcome.GoogleAccountWithoutPassword => "google_account_without_password",
        LoginOutcome.GoogleSuccess => "google_success",
        LoginOutcome.GoogleRejected => "google_rejected",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
    };

    public static string Label(RegistrationOutcome outcome) => outcome switch
    {
        RegistrationOutcome.Success => "success",
        RegistrationOutcome.EmailAlreadyRegistered => "email_already_registered",
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null)
    };
}
