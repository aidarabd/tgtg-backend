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

    /// <summary>Checks the code and returns tokens. Creates a Buyer account on first login.</summary>
    [HttpPost("otp/verify")]
    public async Task<IActionResult> VerifyOtp(VerifyOtpDto dto, CancellationToken ct)
    {
        if (!PhoneNumber.TryNormalize(dto.Phone, out var phone)) return InvalidPhone();
        var code = Clean(dto.Code);
        if (code is null) return Fail(400, "invalid_code", "Code is required");

        var outcome = await auth.VerifyOtpAsync(phone, code, Clean(dto.DeviceId), Clean(dto.DeviceName), ct);
        return outcome.Status switch
        {
            VerifyStatus.Success => Ok(outcome.Response),
            VerifyStatus.Expired => Fail(400, "code_expired", "Code has expired, request a new one"),
            VerifyStatus.TooManyAttempts => Fail(429, "too_many_attempts", "Too many wrong attempts, request a new code"),
            VerifyStatus.Blocked => Fail(403, "user_blocked", "Account is blocked"),
            _ => Fail(400, "invalid_code", "Code is wrong"),
        };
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

    private ObjectResult InvalidPhone() =>
        Fail(400, "invalid_phone", "Phone must be a Kyrgyz mobile number, e.g. +996555123456");
}
