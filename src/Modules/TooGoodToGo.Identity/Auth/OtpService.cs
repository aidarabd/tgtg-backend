using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TooGoodToGo.Identity.Configuration;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;
using TooGoodToGo.Identity.Sms;

namespace TooGoodToGo.Identity.Auth;

public enum OtpRequestResult { Sent, TooSoon, RateLimited }

public enum OtpVerifyResult { Success, Invalid, Expired, TooManyAttempts }

public readonly record struct OtpRequestOutcome(OtpRequestResult Result, int RetryAfterSeconds = 0);

public sealed class OtpService(
    IdentityDbContext db,
    ISmsSender sms,
    IOptions<OtpOptions> options,
    TimeProvider clock)
{
    private readonly OtpOptions _o = options.Value;

    /// <param name="phone">Already normalized E.164 number.</param>
    public async Task<OtpRequestOutcome> RequestAsync(string phone, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();

        var last = await db.OtpCodes
            .Where(x => x.Phone == phone)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (last is not null && now - last.CreatedAt < _o.ResendInterval)
            return new(OtpRequestResult.TooSoon, (int)Math.Ceiling((_o.ResendInterval - (now - last.CreatedAt)).TotalSeconds));

        var hourAgo = now.AddHours(-1);
        var sentLastHour = await db.OtpCodes.CountAsync(x => x.Phone == phone && x.CreatedAt > hourAgo, ct);
        if (sentLastHour >= _o.MaxPerHour)
            return new(OtpRequestResult.RateLimited, 3600);

        // Only the newest code stays valid.
        var stale = await db.OtpCodes.Where(x => x.Phone == phone && x.ConsumedAt == null).ToListAsync(ct);
        foreach (var s in stale) s.ConsumedAt = now;

        var code = _o.FixedCode ?? GenerateCode(_o.CodeLength);
        var otp = new OtpCode
        {
            Phone = phone,
            CodeHash = Hash(phone, code),
            CreatedAt = now,
            ExpiresAt = now + _o.Ttl,
        };
        db.OtpCodes.Add(otp);
        await db.SaveChangesAsync(ct);

        try
        {
            await sms.SendAsync(phone, $"Ваш код: {code}", ct);
        }
        catch
        {
            db.OtpCodes.Remove(otp); // failed delivery must not count against the user's limits
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }

        return new(OtpRequestResult.Sent, (int)_o.ResendInterval.TotalSeconds);
    }

    /// <param name="consume">
    /// False checks the code but leaves it valid: login uses it for an unknown phone,
    /// so the app can pass the same code on to registration.
    /// </param>
    public async Task<OtpVerifyResult> VerifyAsync(
        string phone, string code, bool consume = true, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();

        var otp = await db.OtpCodes
            .Where(x => x.Phone == phone && x.ConsumedAt == null)
            .OrderByDescending(x => x.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (otp is null) return OtpVerifyResult.Invalid;
        if (otp.ExpiresAt <= now) return OtpVerifyResult.Expired;
        if (otp.Attempts >= _o.MaxAttempts) return OtpVerifyResult.TooManyAttempts;

        otp.Attempts++;

        var matches = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(otp.CodeHash),
            Encoding.UTF8.GetBytes(Hash(phone, code)));

        if (matches && consume) otp.ConsumedAt = now;
        await db.SaveChangesAsync(ct);

        return matches ? OtpVerifyResult.Success : OtpVerifyResult.Invalid;
    }

    private string Hash(string phone, string code)
    {
        var key = Encoding.UTF8.GetBytes(_o.Secret);
        return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{phone}:{code}")));
    }

    private static string GenerateCode(int length)
    {
        var max = (int)Math.Pow(10, length);
        return RandomNumberGenerator.GetInt32(max).ToString().PadLeft(length, '0');
    }
}
