namespace TooGoodToGo.Identity.Configuration;

public sealed class OtpOptions
{
    public const string Section = "Otp";

    public int CodeLength { get; set; } = 6;
    public TimeSpan Ttl { get; set; } = TimeSpan.FromMinutes(5);
    public int MaxAttempts { get; set; } = 5;
    public TimeSpan ResendInterval { get; set; } = TimeSpan.FromSeconds(60);
    public int MaxPerHour { get; set; } = 5;

    /// <summary>Key for HMAC hashing of codes. Must be set outside Development.</summary>
    public string Secret { get; set; } = "";

    /// <summary>Development only: always issue this code instead of a random one.</summary>
    public string? FixedCode { get; set; }
}

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "toogoodtogo";
    public string Audience { get; set; } = "toogoodtogo-clients";

    /// <summary>HS256 signing key, at least 32 characters.</summary>
    public string Secret { get; set; } = "";

    public int AccessMinutes { get; set; } = 30;
    public int RefreshDays { get; set; } = 30;
}

public sealed class SmsOptions
{
    public const string Section = "Sms";

    /// <summary>
    /// "Console" (logs the message, development), "Mock" (sends nothing, every code is <see cref="MockCode"/>;
    /// for test servers until Nikita is approved) or "Nikita".
    /// Empty: "Mock" in Development and Staging, "Console" elsewhere (see DependencyInjection).
    /// </summary>
    public string Provider { get; set; } = "";

    /// <summary>The code every login accepts when Provider is "Mock". Digits, Otp:CodeLength long.</summary>
    public string MockCode { get; set; } = "123456";

    public NikitaOptions Nikita { get; set; } = new();
}

public sealed class NikitaOptions
{
    public string Endpoint { get; set; } = "https://smspro.nikita.kg/api/message";
    public string Login { get; set; } = "";
    public string Password { get; set; } = "";

    /// <summary>Approved sender name (alphanumeric), registered with Nikita.</summary>
    public string Sender { get; set; } = "";

    /// <summary>Test mode: Nikita validates the request but does not send the SMS.</summary>
    public bool Test { get; set; }
}
