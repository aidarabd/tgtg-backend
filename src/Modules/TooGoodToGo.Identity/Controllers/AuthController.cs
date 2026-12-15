using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TooGoodToGo.Identity.Auth;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Contracts;
using TooGoodToGo.Identity.Sms;

namespace TooGoodToGo.Identity.Controllers;

[Route("api/auth")]
[AllowAnonymous]
public class AuthController(AuthService auth, OtpService otp, IOptions<OtpOptions> otpOptions) : ApiControllerBase
{
    /// <summary>Sends an SMS code to the phone (Kyrgyz mobile number, normalized to +996XXXXXXXXX).</summary>
    [HttpPost("otp/request")]
    public async Task<IActionResult> RequestOtp(RequestOtpDto dto, CancellationToken ct)
    {
        if (!PhoneNumber.TryNormalize(dto.Phone, out var phone)) return InvalidPhone();

        OtpRequestOutcome outcome;
        try
        {
            outcome = await otp.RequestAsync(phone, ct);
        }
        catch (SmsSendException)
        {
            return Fail(502, "sms_failed", "Could not send the SMS, try again later");
        }

        if (outcome.Result == OtpRequestResult.Sent)
            return Ok(new
            {
                expiresInSeconds = (int)otpOptions.Value.Ttl.TotalSeconds,
                resendAfterSeconds = outcome.RetryAfterSeconds,
            });

        Response.Headers.RetryAfter = outcome.RetryAfterSeconds.ToString();
        return Fail(429, "too_many_requests", "Too many codes requested, try later");
    }

    /// <summary>
    /// Logs in with the SMS code and the app's role. 404 "user_not_found" (no account) or "role_not_registered"
    /// (account without this role): the code stays valid, show sign-up and send the same code to /api/auth/register.
    /// </summary>
    [HttpPost("otp/verify")]
    public async Task<IActionResult> VerifyOtp(VerifyOtpDto dto, CancellationToken ct)
    {
        if (!PhoneNumber.TryNormalize(dto.Phone, out var phone)) return InvalidPhone();
        var code = Clean(dto.Code);
        if (code is null) return Fail(400, "invalid_code", "Code is required");

        if (dto.Role is not { } role || !Enum.IsDefined(role))
            return Fail(400, "invalid_role", "Role is required: Buyer, Seller or Courier");

        var outcome = await auth.LoginAsync(phone, code, role, Clean(dto.DeviceId), Clean(dto.DeviceName), ct);
        return outcome.Status == VerifyStatus.Success ? Ok(outcome.Response) : Failure(outcome.Status);
    }

    /// <summary>
    /// Signs up with a role (Buyer, Seller or Courier) and returns tokens. If the phone already has an account
    /// (from another app), the role is added to it and empty profile fields are filled; isNewUser is then false.
    /// Request a code with /api/auth/otp/request first.
    /// </summary>
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterDto dto, CancellationToken ct)
    {
        if (!PhoneNumber.TryNormalize(dto.Phone, out var phone)) return InvalidPhone();
        var code = Clean(dto.Code);
        if (code is null) return Fail(400, "invalid_code", "Code is required");
        if (dto.Role is not { } role || !Enum.IsDefined(role))
            return Fail(400, "invalid_role", "Role is required: Buyer, Seller or Courier");

        var first = Clean(dto.FirstName);
        var last = Clean(dto.LastName);
        var email = Clean(dto.Email);
        if (ValidateProfile(first, last, email) is { } error) return error;

        var outcome = await auth.RegisterAsync(
            new RegisterRequest(phone, code, role, first, last, email, Clean(dto.DeviceId), Clean(dto.DeviceName)), ct);
        return outcome.Status == VerifyStatus.Success ? StatusCode(201, outcome.Response) : Failure(outcome.Status);
    }

    /// <summary>Exchanges a refresh token for a new pair; the old refresh token stops working.</summary>
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshDto dto, CancellationToken ct)
    {
        var token = Clean(dto.RefreshToken);
        var response = token is null ? null : await auth.RefreshAsync(token, ct);
        return response is null
            ? Fail(401, "invalid_token", "Refresh token is invalid, expired or revoked")
            : Ok(response);
    }

    /// <summary>Ends the session of the refresh token. Anonymous: the access token may already be expired.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshDto dto, CancellationToken ct)
    {
        if (Clean(dto.RefreshToken) is { } token) await auth.LogoutAsync(token, ct);
        return NoContent();
    }

    private ObjectResult Failure(VerifyStatus status) => status switch
    {
        VerifyStatus.Expired => Fail(400, "code_expired", "Code has expired, request a new one"),
        VerifyStatus.TooManyAttempts => Fail(429, "too_many_attempts", "Too many wrong attempts, request a new code"),
        VerifyStatus.Blocked => Fail(403, "user_blocked", "Account is blocked"),
        VerifyStatus.UserNotFound => Fail(404, "user_not_found", "No account for this phone, register first"),
        VerifyStatus.RoleNotRegistered => Fail(404, "role_not_registered", "This account has no such role, register with it first"),
        VerifyStatus.AlreadyRegistered => Fail(409, "already_registered", "Already registered with this role, log in instead"),
        VerifyStatus.RoleNotAllowed => Fail(400, "role_not_allowed", "Only Buyer, Seller or Courier can sign up"),
        _ => Fail(400, "invalid_code", "Code is wrong"),
    };

    private ObjectResult InvalidPhone() =>
        Fail(400, "invalid_phone", "Phone must be a Kyrgyz mobile number, e.g. +996555123456");
}
