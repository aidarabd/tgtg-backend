using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TooGoodToGo.Identity.Controllers;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Partners.Application;
using TooGoodToGo.Partners.Contracts;
using TooGoodToGo.Partners.Domain;

namespace TooGoodToGo.Partners.Controllers;

public abstract class PartnersControllerBase : ApiControllerBase
{
    /// <summary>The value as 200 (or what <paramref name="ok"/> makes of it), or the error as a problem response.</summary>
    protected IActionResult Reply<T>(Result<T> result, Func<T, IActionResult>? ok = null) =>
        result.IsOk
            ? ok?.Invoke(result.Value!) ?? Ok(result.Value)
            : Fail(result.Error!.Status, result.Error.Code, result.Error.Detail);
}

/// <summary>The seller's partner application (US-038). Seller web app.</summary>
[Route("api/partners/me")]
[Authorize(Roles = nameof(UserRole.Seller))]
public class PartnerApplicationController(PartnerService partners) : PartnersControllerBase
{
    /// <summary>The application and its status; 404 "partner_not_found" before applying.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        Reply(await partners.GetMineAsync(CurrentUserId, ct));

    /// <summary>Applies to sell on the platform. The application waits for an admin (status Pending).</summary>
    [HttpPost]
    public async Task<IActionResult> Apply(SavePartnerDto dto, CancellationToken ct) =>
        Reply(await partners.ApplyAsync(CurrentUserId, dto, ct), p => Created("/api/partners/me", p));

    /// <summary>Changes a pending or rejected application; a rejected one goes back to Pending.</summary>
    [HttpPut]
    public async Task<IActionResult> Update(SavePartnerDto dto, CancellationToken ct) =>
        Reply(await partners.UpdateMineAsync(CurrentUserId, dto, ct));
}

/// <summary>The owner's stores, their opening hours and staff (US-039, US-050). Seller web app.</summary>
[Route("api/partners/me/stores")]
[Authorize(Roles = nameof(UserRole.Seller))]
public class PartnerStoresController(StoreService stores) : PartnersControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Reply(await stores.ListAsync(CurrentUserId, ct));

    [HttpPost]
    public async Task<IActionResult> Create(SaveStoreDto dto, CancellationToken ct) =>
        Reply(await stores.CreateAsync(CurrentUserId, dto, ct), s => Created($"/api/partners/me/stores/{s.Id}", s));

    [HttpGet("{storeId:guid}")]
    public async Task<IActionResult> Get(Guid storeId, CancellationToken ct) =>
        Reply(await stores.GetAsync(CurrentUserId, storeId, ct));

    [HttpPut("{storeId:guid}")]
    public async Task<IActionResult> Update(Guid storeId, SaveStoreDto dto, CancellationToken ct) =>
        Reply(await stores.UpdateAsync(CurrentUserId, storeId, dto, ct));

    /// <summary>Replaces the whole week: [{ "weekday": 1, "open": "09:00:00", "close": "21:00:00" }, …].</summary>
    [HttpPut("{storeId:guid}/working-hours")]
    public async Task<IActionResult> SetWorkingHours(Guid storeId, List<WorkingHoursDto> hours, CancellationToken ct) =>
        Reply(await stores.SetWorkingHoursAsync(CurrentUserId, storeId, hours, ct));

    [HttpGet("{storeId:guid}/staff")]
    public async Task<IActionResult> ListStaff(Guid storeId, CancellationToken ct) =>
        Reply(await stores.ListStaffAsync(CurrentUserId, storeId, ct));

    /// <summary>Adds an employee by phone; they log in with the SMS code and role SellerStaff.</summary>
    [HttpPost("{storeId:guid}/staff")]
    public async Task<IActionResult> AddStaff(Guid storeId, AddStaffDto dto, CancellationToken ct) =>
        Reply(await stores.AddStaffAsync(CurrentUserId, storeId, dto.Phone, ct), s => StatusCode(201, s));

    [HttpDelete("{storeId:guid}/staff/{userId:guid}")]
    public async Task<IActionResult> RemoveStaff(Guid storeId, Guid userId, CancellationToken ct) =>
        Reply(await stores.RemoveStaffAsync(CurrentUserId, storeId, userId, ct), _ => NoContent());
}

/// <summary>Review of partner applications and partner accounts (US-051, US-052). Admin panel.</summary>
[Route("api/admin/partners")]
[Authorize(Roles = nameof(UserRole.Admin))]
public class AdminPartnersController(PartnerService partners) : PartnersControllerBase
{
    /// <summary>Partners, oldest application first. ?status=Pending gives the review queue.</summary>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] PartnerStatus? status, [FromQuery] int skip = 0, [FromQuery] int take = 50, CancellationToken ct = default) =>
        Ok(await partners.ListAsync(status, skip, take, ct));

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Reply(await partners.GetAsync(id, ct));

    /// <summary>Pending → Approved: the partner's active stores become visible to buyers.</summary>
    [HttpPost("{id:guid}/approve")]
    public async Task<IActionResult> Approve(Guid id, CancellationToken ct) =>
        Reply(await partners.ApproveAsync(id, CurrentUserId, ct));

    /// <summary>Pending → Rejected, with a reason the seller sees. The seller may fix and resend.</summary>
    [HttpPost("{id:guid}/reject")]
    public async Task<IActionResult> Reject(Guid id, ReasonDto dto, CancellationToken ct) =>
        Reply(await partners.RejectAsync(id, CurrentUserId, dto.Reason, ct));

    /// <summary>Approved → Blocked, with a reason: stores are hidden and the seller can change nothing.</summary>
    [HttpPost("{id:guid}/block")]
    public async Task<IActionResult> Block(Guid id, ReasonDto dto, CancellationToken ct) =>
        Reply(await partners.BlockAsync(id, CurrentUserId, dto.Reason, ct));

    /// <summary>Blocked → Approved.</summary>
    [HttpPost("{id:guid}/unblock")]
    public async Task<IActionResult> Unblock(Guid id, CancellationToken ct) =>
        Reply(await partners.UnblockAsync(id, CurrentUserId, ct));
}

[Route("api/stores")]
public class StoresController(StoreService stores) : PartnersControllerBase
{
    /// <summary>Stores the signed-in user owns or works at, with the partner's status.</summary>
    [HttpGet("mine")]
    [Authorize]
    public async Task<IActionResult> Mine(CancellationToken ct) =>
        Ok(await stores.MyStoresAsync(CurrentUserId, ct));

    /// <summary>A store as buyers see it: address, contacts, opening hours (US-018). No sign-in needed.</summary>
    [HttpGet("{storeId:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> Get(Guid storeId, CancellationToken ct) =>
        Reply(await stores.GetPublicAsync(storeId, ct));
}
