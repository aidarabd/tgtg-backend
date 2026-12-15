using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TooGoodToGo.Identity.Auth;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;
using TooGoodToGo.Identity.Sms;

namespace TooGoodToGo.Identity.Tests;

/// <summary>Auth flow on the in-memory provider. Each call gets its own DbContext, like an HTTP request.</summary>
public sealed class AuthServiceTests
{
    private const string Phone = "+996555123456";

    private readonly string _store = Guid.NewGuid().ToString();
    private readonly FakeTime _time = new();
    private readonly FakeSms _sms = new();
    private readonly OtpOptions _otp = new() { Secret = "test-otp-secret-0123456789" };
    private readonly JwtOptions _jwt = new() { Secret = "test-jwt-secret-that-is-long-enough-0123" };

    private IdentityDbContext NewDb() =>
        new(new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(_store).Options);

    private OtpService NewOtp(IdentityDbContext db) => new(db, _sms, Options.Create(_otp), _time);

    private (AuthService Auth, IdentityDbContext Db) NewAuth()
    {
        var db = NewDb();
        return (new AuthService(db, NewOtp(db), new TokenService(Options.Create(_jwt), _time), _time), db);
    }

    private async Task<OtpRequestOutcome> RequestCode(string phone = Phone)
    {
        await using var db = NewDb();
        return await NewOtp(db).RequestAsync(phone);
    }

    /// <summary>Logs in with the role, registering it with the same code when the phone does not have it yet.</summary>
    private async Task<AuthResponse> Login(string phone = Phone, UserRole role = UserRole.Buyer)
    {
        Assert.Equal(OtpRequestResult.Sent, (await RequestCode(phone)).Result);
        var (auth, _) = NewAuth();
        var r = await auth.LoginAsync(phone, _sms.LastCode, role, "dev-1", "Pixel", default);
        if (r.Status is VerifyStatus.UserNotFound or VerifyStatus.RoleNotRegistered)
            r = await NewAuth().Auth.RegisterAsync(Reg(phone, _sms.LastCode, role));
        Assert.Equal(VerifyStatus.Success, r.Status);
        _time.Advance(_otp.ResendInterval + TimeSpan.FromSeconds(1));
        return r.Response!;
    }

    private static RegisterRequest Reg(string phone, string code, UserRole role, string? firstName = null) =>
        new(phone, code, role, firstName, null, null, "dev-1", "Pixel");

    private async Task SeedUser(string phone = Phone)
    {
        await using var db = NewDb();
        var user = new User { Phone = phone };
        user.Roles.Add(new UserRoleAssignment { UserId = user.Id, Role = UserRole.Buyer });
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    private static string[] RoleClaims(AuthResponse r) =>
        new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(r.AccessToken).Claims
            .Where(c => c.Type == "role").Select(c => c.Value).Order().ToArray();

    // ---- requesting codes

    [Fact]
    public async Task Request_respects_resend_interval_and_hourly_limit()
    {
        Assert.Equal(OtpRequestResult.Sent, (await RequestCode()).Result);

        var again = await RequestCode();
        Assert.Equal(OtpRequestResult.TooSoon, again.Result);
        Assert.InRange(again.RetryAfterSeconds, 1, 60);

        for (var i = 0; i < _otp.MaxPerHour - 1; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(61));
            Assert.Equal(OtpRequestResult.Sent, (await RequestCode()).Result);
        }

        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(OtpRequestResult.RateLimited, (await RequestCode()).Result);
    }

    [Fact]
    public async Task Stored_code_is_hashed()
    {
        await RequestCode();
        await using var db = NewDb();
        var stored = await db.OtpCodes.SingleAsync();
        Assert.DoesNotContain(_sms.LastCode, stored.CodeHash);
    }

    [Fact]
    public async Task Only_the_newest_code_is_valid()
    {
        await SeedUser();
        await RequestCode();
        var oldCode = _sms.LastCode;
        _time.Advance(TimeSpan.FromSeconds(61));
        await RequestCode();
        var newCode = _sms.LastCode;

        var (auth, _) = NewAuth();
        if (oldCode != newCode)
            Assert.Equal(VerifyStatus.Invalid, (await auth.LoginAsync(Phone, oldCode, UserRole.Buyer, null, null)).Status);
        Assert.Equal(VerifyStatus.Success, (await auth.LoginAsync(Phone, newCode, UserRole.Buyer, null, null)).Status);
    }

    [Fact]
    public async Task Failed_sms_delivery_does_not_count_against_the_limits()
    {
        _sms.Fail = true;
        await Assert.ThrowsAsync<SmsSendException>(() => RequestCode());

        _sms.Fail = false;
        Assert.Equal(OtpRequestResult.Sent, (await RequestCode()).Result);
    }

    [Fact]
    public async Task Fixed_code_is_used_when_configured()
    {
        _otp.FixedCode = "123456";
        await RequestCode();
        Assert.Equal("123456", _sms.LastCode);
    }

    // ---- verifying codes

    [Fact]
    public async Task Login_does_not_create_users_and_keeps_the_code_for_registration()
    {
        await RequestCode();
        var code = _sms.LastCode;

        Assert.Equal(VerifyStatus.UserNotFound, (await NewAuth().Auth.LoginAsync(Phone, code, UserRole.Buyer, null, null)).Status);
        await using (var db = NewDb()) Assert.Empty(db.Users);

        var reg = await NewAuth().Auth.RegisterAsync(Reg(Phone, code, UserRole.Courier, "Aidar"));
        Assert.Equal(VerifyStatus.Success, reg.Status);
        Assert.True(reg.Response!.IsNewUser);
        Assert.Equal([UserRole.Courier], reg.Response.User.Roles);
        Assert.Equal("Aidar", reg.Response.User.FirstName);
        Assert.Equal(Phone, reg.Response.User.Phone);

        // the code is used up by registration
        Assert.Equal(VerifyStatus.Invalid, (await NewAuth().Auth.LoginAsync(Phone, code, UserRole.Buyer, null, null)).Status);

        _time.Advance(_otp.ResendInterval + TimeSpan.FromSeconds(1));
        var next = await Login(role: UserRole.Courier);
        Assert.False(next.IsNewUser);
        Assert.Equal(reg.Response.User.Id, next.User.Id);
        Assert.Equal([UserRole.Courier], next.User.Roles);
    }

    [Fact]
    public async Task Unknown_phone_with_a_wrong_code_is_just_invalid()
    {
        await RequestCode();
        var wrong = _sms.LastCode == "000000" ? "111111" : "000000";
        Assert.Equal(VerifyStatus.Invalid, (await NewAuth().Auth.LoginAsync(Phone, wrong, UserRole.Buyer, null, null)).Status);
    }

    [Theory]
    [InlineData(UserRole.Buyer)]
    [InlineData(UserRole.Seller)]
    [InlineData(UserRole.Courier)]
    public async Task Register_creates_user_with_the_chosen_role(UserRole role)
    {
        await RequestCode();
        var r = await NewAuth().Auth.RegisterAsync(Reg(Phone, _sms.LastCode, role));
        Assert.Equal(VerifyStatus.Success, r.Status);

        Assert.Equal([role.ToString()], RoleClaims(r.Response!));
        await using var db = NewDb();
        Assert.Equal(role, (await db.UserRoles.SingleAsync()).Role);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.SellerStaff)]
    public async Task Register_refuses_roles_that_are_granted_not_chosen(UserRole role)
    {
        await RequestCode();
        var code = _sms.LastCode;
        Assert.Equal(VerifyStatus.RoleNotAllowed, (await NewAuth().Auth.RegisterAsync(Reg(Phone, code, role))).Status);
        await using (var db = NewDb()) Assert.Empty(db.Users);

        // the code was not spent
        Assert.Equal(VerifyStatus.Success,
            (await NewAuth().Auth.RegisterAsync(Reg(Phone, code, UserRole.Buyer))).Status);
    }

    [Fact]
    public async Task Registering_a_role_the_user_has_is_refused_and_keeps_the_code_for_login()
    {
        var existing = await Login();
        await RequestCode();
        var code = _sms.LastCode;

        Assert.Equal(VerifyStatus.AlreadyRegistered,
            (await NewAuth().Auth.RegisterAsync(Reg(Phone, code, UserRole.Buyer))).Status);

        var login = await NewAuth().Auth.LoginAsync(Phone, code, UserRole.Buyer, null, null);
        Assert.Equal(VerifyStatus.Success, login.Status);
        Assert.Equal(existing.User.Id, login.Response!.User.Id);
    }

    [Fact]
    public async Task One_phone_can_have_several_roles_on_one_account()
    {
        await RequestCode();
        var buyer = await NewAuth().Auth.RegisterAsync(Reg(Phone, _sms.LastCode, UserRole.Buyer, "Aidar"));
        Assert.Equal(VerifyStatus.Success, buyer.Status);

        // the courier app: no Courier role yet, the code is kept for sign-up
        _time.Advance(_otp.ResendInterval + TimeSpan.FromSeconds(1));
        await RequestCode();
        var code = _sms.LastCode;
        Assert.Equal(VerifyStatus.RoleNotRegistered,
            (await NewAuth().Auth.LoginAsync(Phone, code, UserRole.Courier, null, null)).Status);

        var courier = await NewAuth().Auth.RegisterAsync(Reg(Phone, code, UserRole.Courier, "Someone else"));
        Assert.Equal(VerifyStatus.Success, courier.Status);
        Assert.False(courier.Response!.IsNewUser);
        Assert.Equal(buyer.Response!.User.Id, courier.Response.User.Id);
        Assert.Equal([UserRole.Buyer, UserRole.Courier], courier.Response.User.Roles);
        Assert.Equal("Aidar", courier.Response.User.FirstName); // filled fields are not overwritten
        Assert.Equal(["Buyer", "Courier"], RoleClaims(courier.Response));

        // both apps log in to the same account
        _time.Advance(_otp.ResendInterval + TimeSpan.FromSeconds(1));
        var asBuyer = await Login(role: UserRole.Buyer);
        var asCourier = await Login(role: UserRole.Courier);
        Assert.Equal(asBuyer.User.Id, asCourier.User.Id);
        await using var db = NewDb();
        Assert.Single(db.Users);
        Assert.Equal(2, db.UserRoles.Count());
    }

    [Fact]
    public async Task Blocked_user_cannot_add_a_role()
    {
        await Login();
        await using (var db = NewDb())
        {
            (await db.Users.SingleAsync()).IsBlocked = true;
            await db.SaveChangesAsync();
        }

        await RequestCode();
        Assert.Equal(VerifyStatus.Blocked,
            (await NewAuth().Auth.RegisterAsync(Reg(Phone, _sms.LastCode, UserRole.Courier))).Status);
        await using var check = NewDb();
        Assert.Single(check.UserRoles);
    }

    [Fact]
    public async Task Register_with_a_wrong_code_creates_nothing()
    {
        await RequestCode();
        var wrong = _sms.LastCode == "000000" ? "111111" : "000000";
        Assert.Equal(VerifyStatus.Invalid,
            (await NewAuth().Auth.RegisterAsync(Reg(Phone, wrong, UserRole.Buyer))).Status);
        await using var db = NewDb();
        Assert.Empty(db.Users);
    }

    [Fact]
    public async Task Code_works_only_once()
    {
        await SeedUser();
        await RequestCode();
        var (auth, _) = NewAuth();
        Assert.Equal(VerifyStatus.Success, (await auth.LoginAsync(Phone, _sms.LastCode, UserRole.Buyer, null, null)).Status);
        Assert.Equal(VerifyStatus.Invalid, (await auth.LoginAsync(Phone, _sms.LastCode, UserRole.Buyer, null, null)).Status);
    }

    [Fact]
    public async Task Code_expires()
    {
        await RequestCode();
        _time.Advance(_otp.Ttl + TimeSpan.FromSeconds(1));
        var (auth, _) = NewAuth();
        Assert.Equal(VerifyStatus.Expired, (await auth.LoginAsync(Phone, _sms.LastCode, UserRole.Buyer, null, null)).Status);
    }

    [Fact]
    public async Task Code_is_locked_after_too_many_wrong_attempts()
    {
        await RequestCode();
        var wrong = _sms.LastCode == "000000" ? "111111" : "000000";
        var (auth, _) = NewAuth();
        for (var i = 0; i < _otp.MaxAttempts; i++)
            Assert.Equal(VerifyStatus.Invalid, (await auth.LoginAsync(Phone, wrong, UserRole.Buyer, null, null)).Status);

        // even the right code no longer works
        Assert.Equal(VerifyStatus.TooManyAttempts, (await auth.LoginAsync(Phone, _sms.LastCode, UserRole.Buyer, null, null)).Status);
    }

    [Fact]
    public async Task Verify_without_a_requested_code_is_invalid()
    {
        var (auth, _) = NewAuth();
        Assert.Equal(VerifyStatus.Invalid, (await auth.LoginAsync(Phone, "123456", UserRole.Buyer, null, null)).Status);
    }

    [Fact]
    public async Task Blocked_user_cannot_log_in_or_refresh()
    {
        var session = await Login();
        await using (var db = NewDb())
        {
            (await db.Users.SingleAsync()).IsBlocked = true;
            await db.SaveChangesAsync();
        }

        var (auth, _) = NewAuth();
        Assert.Null(await auth.RefreshAsync(session.RefreshToken));

        await RequestCode();
        Assert.Equal(VerifyStatus.Blocked, (await auth.LoginAsync(Phone, _sms.LastCode, UserRole.Buyer, null, null)).Status);
    }

    // ---- refresh tokens

    [Fact]
    public async Task Refresh_rotates_token_and_keeps_device()
    {
        var session = await Login();
        var (auth, db) = NewAuth();

        var next = await auth.RefreshAsync(session.RefreshToken);
        Assert.NotNull(next);
        Assert.NotEqual(session.RefreshToken, next.RefreshToken);

        var tokens = await db.RefreshTokens.OrderBy(t => t.CreatedAt).ToListAsync();
        Assert.Equal(2, tokens.Count);
        Assert.NotNull(tokens[0].RevokedAt);
        Assert.Equal(tokens[1].Id, tokens[0].ReplacedByTokenId);
        Assert.Equal("dev-1", tokens[1].DeviceId);
        Assert.Equal("Pixel", tokens[1].DeviceName);
        Assert.DoesNotContain(session.RefreshToken, tokens.Select(t => t.TokenHash)); // only hashes are stored
    }

    [Fact]
    public async Task Replaying_a_rotated_token_revokes_all_sessions()
    {
        var session = await Login();
        var other = await Login(); // second device of the same user
        var (auth, _) = NewAuth();
        var rotated = await auth.RefreshAsync(session.RefreshToken);
        Assert.NotNull(rotated);

        Assert.Null(await NewAuth().Auth.RefreshAsync(session.RefreshToken)); // replay

        // the legit new token and the other device are dead too
        Assert.Null(await NewAuth().Auth.RefreshAsync(rotated.RefreshToken));
        Assert.Null(await NewAuth().Auth.RefreshAsync(other.RefreshToken));
    }

    [Fact]
    public async Task Expired_and_unknown_refresh_tokens_are_rejected()
    {
        var session = await Login();
        var (auth, _) = NewAuth();
        Assert.Null(await auth.RefreshAsync("nope"));

        _time.Advance(TimeSpan.FromDays(_jwt.RefreshDays + 1));
        Assert.Null(await NewAuth().Auth.RefreshAsync(session.RefreshToken));
    }

    [Fact]
    public async Task Logout_revokes_only_that_session_and_is_idempotent()
    {
        var a = await Login();
        var b = await Login();

        await NewAuth().Auth.LogoutAsync(a.RefreshToken);
        await NewAuth().Auth.LogoutAsync(a.RefreshToken);
        await NewAuth().Auth.LogoutAsync("unknown");

        Assert.Null(await NewAuth().Auth.RefreshAsync(a.RefreshToken));
        Assert.NotNull(await NewAuth().Auth.RefreshAsync(b.RefreshToken));
    }

    [Fact]
    public async Task Access_token_carries_user_id_and_role()
    {
        var session = await Login();
        var jwt = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(session.AccessToken);
        Assert.Equal(session.User.Id.ToString(), jwt.Subject);
        Assert.Equal(["Buyer"], RoleClaims(session));
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddSeconds(-_otp.ResendInterval.TotalSeconds - 1).AddMinutes(_jwt.AccessMinutes),
            jwt.ValidTo, TimeSpan.FromSeconds(1));
    }

    private sealed class FakeSms : ISmsSender
    {
        public string LastCode { get; private set; } = "";
        public bool Fail { get; set; }

        public Task SendAsync(string phoneE164, string text, CancellationToken ct = default)
        {
            if (Fail) throw new SmsSendException("boom");
            LastCode = new string(text.Where(char.IsDigit).ToArray());
            return Task.CompletedTask;
        }
    }

    private sealed class FakeTime : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan d) => _now += d;
    }
}
