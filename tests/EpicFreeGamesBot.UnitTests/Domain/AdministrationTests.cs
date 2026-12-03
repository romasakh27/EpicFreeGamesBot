using EpicFreeGamesBot.Domain.SeedWork;
using EpicFreeGamesBot.Domain.Settings;
using EpicFreeGamesBot.Domain.Users;

namespace EpicFreeGamesBot.UnitTests.Domain;

/// <summary>Правила админ-панели (DESIGN.md §3.1, §3.2, §6.2).</summary>
public class UserAdministrationTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Pending", "Approved")]
    [InlineData("Pending", "Rejected")]
    [InlineData("Pending", "Blocked")]
    [InlineData("Approved", "Blocked")]
    [InlineData("Rejected", "Approved")]
    [InlineData("Rejected", "Blocked")]
    [InlineData("Blocked", "Approved")]
    public void Admin_can_make_allowed_status_transitions(string from, string to)
    {
        var target = UserWithStatus(from);
        var status = Enumeration.FromName<UserStatus>(to);

        Assert.Equal(UserChangeResult.Changed, target.ChangeStatus(Admin(), status, Now.AddHours(1)));
        Assert.Equal(status, target.Status);
        Assert.Equal(Now.AddHours(1), target.StatusChangedAt);
    }

    [Theory]
    [InlineData("Approved", "Rejected")]
    [InlineData("Blocked", "Rejected")]
    [InlineData("Approved", "Pending")]
    [InlineData("Blocked", "Pending")]
    public void Unsupported_status_transitions_are_refused(string from, string to)
    {
        var target = UserWithStatus(from);

        Assert.Equal(UserChangeResult.InvalidTransition, target.ChangeStatus(Admin(), Enumeration.FromName<UserStatus>(to), Now));
        Assert.Equal(from, target.Status.Name);
        Assert.Empty(target.DomainEvents);
    }

    [Fact]
    public void Status_change_raises_event_for_user_notification()
    {
        var approved = UserWithStatus("Pending");
        approved.ChangeStatus(Admin(), UserStatus.Approved, Now);
        Assert.IsType<UserApproved>(Assert.Single(approved.DomainEvents));

        var rejected = UserWithStatus("Pending");
        rejected.ChangeStatus(Admin(), UserStatus.Rejected, Now);
        Assert.IsType<UserRejected>(Assert.Single(rejected.DomainEvents));

        // Разблокировка — своё событие: «доступ восстановлен», а не «заявка одобрена».
        var unblocked = UserWithStatus("Blocked");
        unblocked.ChangeStatus(Admin(), UserStatus.Approved, Now);
        Assert.IsType<UserUnblocked>(Assert.Single(unblocked.DomainEvents));

        var blocked = UserWithStatus("Approved");
        blocked.ChangeStatus(Admin(), UserStatus.Blocked, Now);
        Assert.Empty(blocked.DomainEvents);
    }

    [Fact]
    public void Same_status_is_unchanged_and_silent()
    {
        var target = UserWithStatus("Approved");

        Assert.Equal(UserChangeResult.Unchanged, target.ChangeStatus(Admin(), UserStatus.Approved, Now.AddDays(1)));
        Assert.Equal(Now, target.StatusChangedAt);
        Assert.Empty(target.DomainEvents);
    }

    [Fact]
    public void Status_rules_who_can_act_on_whom()
    {
        var owner = Owner();
        var admin = Admin(owner);
        var regular = UserWithStatus("Approved");

        // Обычный пользователь и заблокированный админ не модерируют.
        Assert.Equal(UserChangeResult.Forbidden, UserWithStatus("Pending").ChangeStatus(regular, UserStatus.Approved, Now));
        var blockedAdmin = Admin(owner);
        blockedAdmin.ChangeStatus(owner, UserStatus.Blocked, Now);
        Assert.Equal(UserChangeResult.Forbidden, UserWithStatus("Pending").ChangeStatus(blockedAdmin, UserStatus.Approved, Now));

        // Нельзя над собой и над Owner — ни админу, ни самому Owner.
        Assert.Equal(UserChangeResult.Forbidden, admin.ChangeStatus(admin, UserStatus.Blocked, Now));
        Assert.Equal(UserChangeResult.Forbidden, owner.ChangeStatus(admin, UserStatus.Blocked, Now));
        Assert.Equal(UserChangeResult.Forbidden, owner.ChangeStatus(owner, UserStatus.Blocked, Now));

        // Owner может заблокировать админа, админ — другого админа.
        Assert.Equal(UserChangeResult.Changed, Admin(owner).ChangeStatus(admin, UserStatus.Blocked, Now));
        Assert.Equal(UserChangeResult.Changed, admin.ChangeStatus(owner, UserStatus.Blocked, Now));
    }

    [Fact]
    public void Only_owner_grants_and_revokes_admin()
    {
        var owner = Owner();
        var target = UserWithStatus("Approved");

        Assert.Equal(UserChangeResult.Changed, target.ChangeRole(owner, UserRole.Admin));
        Assert.Equal(UserRole.Admin, target.Role);
        Assert.True(target.IsAdmin);
        var granted = Assert.IsType<UserRoleChanged>(Assert.Single(target.DomainEvents));
        Assert.Equal(UserRole.Admin, granted.Role);

        Assert.Equal(UserChangeResult.Unchanged, target.ChangeRole(owner, UserRole.Admin));

        // Админ не меняет роли — ни чужие, ни свою.
        var other = UserWithStatus("Approved");
        Assert.Equal(UserChangeResult.Forbidden, other.ChangeRole(target, UserRole.Admin));
        Assert.Equal(UserChangeResult.Forbidden, target.ChangeRole(target, UserRole.User));

        target.ClearDomainEvents();
        Assert.Equal(UserChangeResult.Changed, target.ChangeRole(owner, UserRole.User));
        Assert.False(target.IsAdmin);
        Assert.Equal(UserRole.User, Assert.IsType<UserRoleChanged>(Assert.Single(target.DomainEvents)).Role);
    }

    [Fact]
    public void Owner_role_is_never_transferred_or_removed_from_the_panel()
    {
        var owner = Owner();

        Assert.Equal(UserChangeResult.Forbidden, UserWithStatus("Approved").ChangeRole(owner, UserRole.Owner));
        Assert.Equal(UserChangeResult.Forbidden, owner.ChangeRole(owner, UserRole.User));
        Assert.True(owner.IsOwner);
    }

    [Fact]
    public void Only_approved_users_become_admins_but_role_can_be_revoked_from_anyone()
    {
        var owner = Owner();

        Assert.Equal(UserChangeResult.InvalidTransition, UserWithStatus("Pending").ChangeRole(owner, UserRole.Admin));
        Assert.Equal(UserChangeResult.InvalidTransition, UserWithStatus("Blocked").ChangeRole(owner, UserRole.Admin));

        var admin = Admin(owner);
        admin.ChangeStatus(owner, UserStatus.Blocked, Now);
        Assert.Equal(UserChangeResult.Changed, admin.ChangeRole(owner, UserRole.User));
    }

    private static User Owner()
    {
        var owner = User.Register(1, "Owner", "owner", Now);
        owner.BecomeOwner(Now);
        owner.ClearDomainEvents();
        return owner;
    }

    private static User Admin(User? owner = null)
    {
        var admin = UserWithStatus("Approved");
        Assert.Equal(UserChangeResult.Changed, admin.ChangeRole(owner ?? Owner(), UserRole.Admin));
        admin.ClearDomainEvents();
        return admin;
    }

    private static User UserWithStatus(string status)
    {
        var user = User.Register(Random.Shared.NextInt64(100, long.MaxValue), "User", null, Now);
        var owner = User.Register(2, "Setup owner", null, Now);
        owner.BecomeOwner(Now);

        switch (status)
        {
            case "Pending":
                break;
            case "Approved":
                user.Approve(Now);
                break;
            case "Rejected":
                user.Reject(Now);
                break;
            case "Blocked":
                user.ChangeStatus(owner, UserStatus.Blocked, Now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(status), status, null);
        }

        user.ClearDomainEvents();
        return user;
    }
}

public class BotSettingsTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Update_changes_values_and_reports_interval_change()
    {
        var settings = BotSettings.CreateDefault(Now);
        var values = settings.ToValues() with { EpicCheckInterval = TimeSpan.FromMinutes(30), EpicCountry = " kz " };

        Assert.True(settings.Update(values, Now.AddHours(1)));

        Assert.Equal(TimeSpan.FromMinutes(30), settings.EpicCheckInterval);
        Assert.Equal("KZ", settings.EpicCountry);
        Assert.Equal(Now.AddHours(1), settings.UpdatedAt);
        var changed = Assert.IsType<SettingsChanged>(Assert.Single(settings.DomainEvents));
        Assert.True(changed.IntervalChanged);
        Assert.Equal(BotSettings.DefaultEpicCheckInterval, changed.PreviousEpicCheckInterval);
        Assert.Equal(TimeSpan.FromMinutes(30), changed.EpicCheckInterval);
    }

    [Fact]
    public void Update_without_interval_change_and_noop_update()
    {
        var settings = BotSettings.CreateDefault(Now);

        Assert.False(settings.Update(settings.ToValues(), Now.AddHours(1)));
        Assert.Equal(Now, settings.UpdatedAt);
        Assert.Empty(settings.DomainEvents);

        Assert.True(settings.Update(settings.ToValues() with { MaintenanceMode = true }, Now));
        Assert.True(settings.MaintenanceMode);
        Assert.False(Assert.IsType<SettingsChanged>(Assert.Single(settings.DomainEvents)).IntervalChanged);
    }

    [Fact]
    public void Validate_reports_each_invalid_field()
    {
        var valid = BotSettings.CreateDefault(Now).ToValues();
        Assert.Empty(BotSettings.Validate(valid));
        Assert.Empty(BotSettings.Validate(valid with { EpicLocale = "en-US", TimeZoneId = "Europe/Moscow" }));

        var errors = BotSettings.Validate(new BotSettingsValues(
            TimeSpan.FromMinutes(5), "UZB", "Russian", "Mars/Olympus", RegistrationOpen: true, MaintenanceMode: false));
        Assert.Equal(["epicCheckInterval", "epicCountry", "epicLocale", "timeZoneId"], errors.Keys.Order());

        Assert.Contains("epicCheckInterval", BotSettings.Validate(valid with { EpicCheckInterval = TimeSpan.FromDays(2) }).Keys);
        Assert.Empty(BotSettings.Validate(valid with { EpicCheckInterval = BotSettings.MinEpicCheckInterval }));
        Assert.Empty(BotSettings.Validate(valid with { EpicCheckInterval = BotSettings.MaxEpicCheckInterval }));
    }

    [Fact]
    public void Update_with_invalid_values_throws_and_keeps_settings()
    {
        var settings = BotSettings.CreateDefault(Now);

        Assert.Throws<DomainException>(() => settings.Update(settings.ToValues() with { EpicCountry = "1" }, Now));
        Assert.Equal("UZ", settings.EpicCountry);
        Assert.Empty(settings.DomainEvents);
    }
}
