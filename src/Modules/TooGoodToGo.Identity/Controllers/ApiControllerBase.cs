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
}
