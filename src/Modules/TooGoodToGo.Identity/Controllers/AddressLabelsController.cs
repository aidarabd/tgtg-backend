using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Contracts;
using TooGoodToGo.Identity.Persistence;

namespace TooGoodToGo.Identity.Controllers;

[Route("api/address-labels")]
[Authorize]
public class AddressLabelsController(IdentityDbContext db) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await db.AddressLabels.AsNoTracking()
            .Where(x => x.IsActive).OrderBy(x => x.SortOrder)
            .Select(x => new AddressLabelDto(x.Id, x.Code, x.Name))
            .ToListAsync(ct));
}
