using System.Net.Mail;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

namespace TooGoodToGo.Identity.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Id of the authenticated user (the "sub" claim).</summary>
    protected Guid CurrentUserId => Guid.Parse(User.FindFirstValue("sub")!);

    /// <summary>Problem response with a stable machine-readable "code" for the client.</summary>
    protected ObjectResult Fail(int status, string code, string detail)
    {
        var problem = new ProblemDetails { Status = status, Title = code, Detail = detail };
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status };
    }

    protected static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Checks cleaned profile fields; returns the error response, or null when they are valid.</summary>
    protected ObjectResult? ValidateProfile(string? firstName, string? lastName, string? email)
    {
        if (firstName is { Length: > 100 } || lastName is { Length: > 100 })
            return Fail(400, "invalid_name", "Name is longer than 100 characters");
        if (email is not null && (email.Length > 256 || !IsEmail(email)))
            return Fail(400, "invalid_email", "Email is invalid");
        return null;
    }

    private static bool IsEmail(string s) =>
        MailAddress.TryCreate(s, out var m) && m.Address == s && s.Contains('.', StringComparison.Ordinal);
}
