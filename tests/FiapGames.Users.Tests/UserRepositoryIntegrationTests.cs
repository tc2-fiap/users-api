using FiapGames.Shared.Kernel.Pagination;
using FiapGames.Users.Api.Domain;
using FiapGames.Users.Api.Infrastructure.Persistence;
using FiapGames.Users.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FiapGames.Users.Tests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public class UserRepositoryIntegrationTests(PostgresFixture postgres)
{
    private static string Email() => $"u{Guid.NewGuid():N}@test.local";

    private async Task Save(User user)
    {
        await using var db = postgres.NewContext();
        var repo = new UserRepository(db);
        await repo.AddAsync(user);
        await repo.SaveChangesAsync();
    }

    [SkippableFact]
    public async Task Migrations_apply_from_scratch()
    {
        postgres.SkipIfUnavailable();
        await using var db = postgres.NewContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    [SkippableFact]
    public async Task A_user_round_trips_by_id_email_and_google_subject()
    {
        postgres.SkipIfUnavailable();
        var email = Email();
        var user = new User("Ana Souza", email, "hash");
        var google = User.CreateFromGoogle("Gui Lima", Email(), "sub-" + Guid.NewGuid());
        await Save(user);
        await Save(google);

        await using var db = postgres.NewContext();
        var repo = new UserRepository(db);

        Assert.Equal(user.Id, (await repo.GetByIdAsync(user.Id))!.Id);
        Assert.Equal(user.Id, (await repo.GetByEmailAsync(email))!.Id);
        Assert.Equal(google.Id, (await repo.GetByGoogleSubjectIdAsync(google.GoogleSubjectId!))!.Id);
        Assert.Equal(2, (await repo.GetByIdsAsync([user.Id, google.Id, Guid.NewGuid()])).Count);
    }

    [SkippableFact]
    public async Task The_database_refuses_two_users_with_the_same_email()
    {
        postgres.SkipIfUnavailable();
        var email = Email();
        await Save(new User("First", email, "hash"));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => Save(new User("Second", email, "hash")));

        Assert.Equal("23505", (ex.InnerException as PostgresException)?.SqlState);
    }

    [SkippableFact]
    public async Task Lockout_columns_and_role_changes_are_persisted()
    {
        postgres.SkipIfUnavailable();
        var user = new User("Lock Me", Email(), "hash");
        await Save(user);

        await using (var db = postgres.NewContext())
        {
            var repo = new UserRepository(db);
            var loaded = (await repo.GetByIdAsync(user.Id))!;
            for (var i = 0; i < 5; i++) loaded.RegisterFailedLogin(DateTime.UtcNow);
            loaded.ChangeRole(UserRole.Admin);
            repo.Update(loaded);
            await repo.SaveChangesAsync();
        }

        await using var check = postgres.NewContext();
        var again = (await new UserRepository(check).GetByIdAsync(user.Id))!;
        Assert.True(again.IsLockedOut(DateTime.UtcNow));
        Assert.Equal(UserRole.Admin, again.Role);
    }

    [SkippableFact]
    public async Task Search_paging_and_audit_events_work_against_the_real_schema()
    {
        postgres.SkipIfUnavailable();
        var marker = "Zzmarker" + Guid.NewGuid().ToString("N")[..6];
        var user = new User(marker + " Person", Email(), "hash");
        await Save(user);

        await using var db = postgres.NewContext();
        var repo = new UserRepository(db);
        await repo.AddEventAsync(new UserEvent(user.Id, "UserCreatedEvent", "{}"));
        await repo.SaveChangesAsync();

        var found = await repo.SearchAdminAsync(new PagedRequest(), marker);
        Assert.Equal(1, found.TotalCount);
        Assert.True((await repo.GetPagedAsync(new PagedRequest())).TotalCount >= 1);
        var events = await repo.GetAllEventsAdminAsync(new PagedRequest(), "UserCreatedEvent", DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
        Assert.True(events.TotalCount >= 1);
    }

    [SkippableFact]
    public async Task Removing_a_user_deletes_the_row()
    {
        postgres.SkipIfUnavailable();
        var user = new User("Gone", Email(), "hash");
        await Save(user);

        await using (var db = postgres.NewContext())
        {
            var repo = new UserRepository(db);
            repo.Remove((await repo.GetByIdAsync(user.Id))!);
            await repo.SaveChangesAsync();
        }

        await using var check = postgres.NewContext();
        Assert.Null(await new UserRepository(check).GetByIdAsync(user.Id));
    }
}
