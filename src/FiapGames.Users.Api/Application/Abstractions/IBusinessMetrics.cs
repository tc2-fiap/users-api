namespace FiapGames.Users.Api.Application.Abstractions;

/// <summary>
/// What the service counts for the "business" Grafana dashboard. The labels are a closed set (never an e-mail or a user id),
/// so the number of time series stays fixed. The Prometheus implementation lives in Infrastructure.
/// </summary>
public interface IBusinessMetrics
{
    void LoginAttempted(LoginOutcome outcome);

    void RegistrationAttempted(RegistrationOutcome outcome);
}

public enum LoginOutcome
{
    Success,
    InvalidCredentials,
    Locked,
    GoogleAccountWithoutPassword,
    GoogleSuccess,
    GoogleRejected
}

public enum RegistrationOutcome
{
    Success,
    EmailAlreadyRegistered
}
