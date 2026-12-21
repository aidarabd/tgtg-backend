using Microsoft.EntityFrameworkCore;
using TooGoodToGo.Identity.Domain;
using TooGoodToGo.Identity.Persistence;
using TooGoodToGo.Identity.Users;
using TooGoodToGo.Partners.Application;
using TooGoodToGo.Partners.Contracts;
using TooGoodToGo.Partners.Domain;
using TooGoodToGo.Partners.Persistence;

namespace TooGoodToGo.Partners.Tests;

/// <summary>Partner applications, review, stores and staff on the in-memory provider; a new context per call, like a request.</summary>
public sealed class PartnersTests
{
    private const string OwnerPhone = "+996555000001";
    private const string StaffPhone = "+996555000002";

    private readonly string _identityStore = Guid.NewGuid().ToString();
    private readonly string _partnersStore = Guid.NewGuid().ToString();
    private readonly TimeProvider _time = TimeProvider.System;
    private readonly Guid _admin = Guid.NewGuid();
    private Guid _owner;

    private IdentityDbContext IdentityDb() =>
        new(new DbContextOptionsBuilder<IdentityDbContext>().UseInMemoryDatabase(_identityStore).Options);

    private PartnersDbContext PartnersDb() =>
        new(new DbContextOptionsBuilder<PartnersDbContext>().UseInMemoryDatabase(_partnersStore).Options);

    private UserAccounts Users() => new(IdentityDb(), _time);
    private PartnerService Partners() => new(PartnersDb(), Users(), _time);
    private StoreService Stores() => new(PartnersDb(), Users(), _time);

    private async Task<Guid> NewSeller(string phone = OwnerPhone) =>
        (await Users().EnsureWithRoleAsync(phone, UserRole.Seller)).Id;

    private async Task<PartnerDto> Applied()
    {
        _owner = await NewSeller();
        return Ok(await Partners().ApplyAsync(_owner, new SavePartnerDto("Нан ОсОО", "01234567890123")));
    }

    private async Task<PartnerDto> Approved()
    {
        var p = await Applied();
        Ok(await Partners().ApproveAsync(p.Id, _admin));
        return p;
    }

    private static SaveStoreDto StoreDto(string name = "Нан на Чуй", bool? active = null) =>
        new(name, "Свежий хлеб", "пр. Чуй, 1", "Бишкек", "Первомайский", 42.8746m, 74.5698m, "+996 312 123456", 120, active);

    private async Task<StoreDto> NewStore(string name = "Нан на Чуй") => Ok(await Stores().CreateAsync(_owner, StoreDto(name)));

    private static T Ok<T>(Result<T> r)
    {
        Assert.True(r.IsOk, r.Error?.Code);
        return r.Value!;
    }

    private static void Fails<T>(Result<T> r, string code) => Assert.Equal(code, r.Error?.Code);

    // ---- application

    [Fact]
    public async Task Seller_applies_once_and_waits_for_review()
    {
        var p = await Applied();
        Assert.Equal(PartnerStatus.Pending, p.Status);
        Assert.Equal("Нан ОсОО", p.LegalName);

        Fails(await Partners().ApplyAsync(_owner, new SavePartnerDto("Другое", null)), "partner_exists");
        Assert.Equal(p.Id, Ok(await Partners().GetMineAsync(_owner)).Id);
    }

    [Fact]
    public async Task Application_needs_a_legal_name()
    {
        _owner = await NewSeller();
        Fails(await Partners().ApplyAsync(_owner, new SavePartnerDto("  ", null)), "invalid_legal_name");
        Fails(await Partners().GetMineAsync(_owner), "partner_not_found");
    }

    [Fact]
    public async Task Rejected_application_can_be_fixed_and_sent_again()
    {
        var p = await Applied();
        Fails(await Partners().RejectAsync(p.Id, _admin, " "), "reason_required");

        var rejected = Ok(await Partners().RejectAsync(p.Id, _admin, "Нет ИНН"));
        Assert.Equal(PartnerStatus.Rejected, rejected.Status);
        Assert.Equal("Нет ИНН", Ok(await Partners().GetMineAsync(_owner)).StatusReason);

        var resent = Ok(await Partners().UpdateMineAsync(_owner, new SavePartnerDto("Нан ОсОО", "99999999999999")));
        Assert.Equal(PartnerStatus.Pending, resent.Status);
        Assert.Null(resent.StatusReason);
    }

    [Fact]
    public async Task Approved_partner_details_are_locked_for_the_seller()
    {
        await Approved();
        Fails(await Partners().UpdateMineAsync(_owner, new SavePartnerDto("Новое имя", null)), "partner_locked");
    }

    // ---- admin review

    [Fact]
    public async Task Admin_moves_partner_only_along_allowed_transitions()
    {
        var p = await Applied();

        Fails(await Partners().BlockAsync(p.Id, _admin, "x"), "invalid_status");    // not approved yet
        Fails(await Partners().UnblockAsync(p.Id, _admin), "invalid_status");

        var approved = Ok(await Partners().ApproveAsync(p.Id, _admin));
        Assert.Equal(PartnerStatus.Approved, approved.Status);
        Assert.Equal(_admin, approved.ReviewedBy);
        Fails(await Partners().ApproveAsync(p.Id, _admin), "invalid_status");      // twice
        Fails(await Partners().RejectAsync(p.Id, _admin, "x"), "invalid_status");

        Assert.Equal(PartnerStatus.Blocked, Ok(await Partners().BlockAsync(p.Id, _admin, "Жалобы")).Status);
        var unblocked = Ok(await Partners().UnblockAsync(p.Id, _admin));
        Assert.Equal(PartnerStatus.Approved, unblocked.Status);
        Assert.Null(unblocked.StatusReason);

        Fails(await Partners().ApproveAsync(Guid.NewGuid(), _admin), "partner_not_found");
    }

    [Fact]
    public async Task Admin_queue_filters_by_status_and_shows_the_owner()
    {
        var first = await Applied();
        var other = await NewSeller("+996555000009");
        Ok(await Partners().ApplyAsync(other, new SavePartnerDto("Кафе", null)));
        Ok(await Partners().ApproveAsync(first.Id, _admin));

        var pending = await Partners().ListAsync(PartnerStatus.Pending, 0, 50);
        Assert.Equal(1, pending.Total);
        Assert.Equal("Кафе", pending.Items.Single().LegalName);
        Assert.Equal("+996555000009", pending.Items.Single().Owner.Phone);

        var all = await Partners().ListAsync(null, 0, 1);
        Assert.Equal(2, all.Total);
        Assert.Single(all.Items); // page size
    }

    // ---- stores

    [Fact]
    public async Task Stores_can_be_prepared_before_approval_but_buyers_see_them_only_after()
    {
        var p = await Applied();
        var store = await NewStore();
        Assert.Equal("Бишкек", store.City);
        Assert.True(store.IsActive);
        Fails(await Stores().GetPublicAsync(store.Id), "store_not_found");

        Ok(await Partners().ApproveAsync(p.Id, _admin));
        Assert.Equal("Нан на Чуй", Ok(await Stores().GetPublicAsync(store.Id)).Name);

        Ok(await Stores().UpdateAsync(_owner, store.Id, StoreDto(active: false)));
        Fails(await Stores().GetPublicAsync(store.Id), "store_not_found");

        var reactivated = Ok(await Stores().UpdateAsync(_owner, store.Id, StoreDto("Нан", active: null)));
        Assert.False(reactivated.IsActive); // null keeps the current value
    }

    [Fact]
    public async Task Blocked_partner_is_hidden_and_cannot_change_stores()
    {
        var p = await Approved();
        var store = await NewStore();
        Ok(await Partners().BlockAsync(p.Id, _admin, "Жалобы"));

        Fails(await Stores().GetPublicAsync(store.Id), "store_not_found");
        Fails(await Stores().CreateAsync(_owner, StoreDto("Ещё одна")), "partner_blocked");
        Fails(await Stores().UpdateAsync(_owner, store.Id, StoreDto()), "partner_blocked");
        Assert.Single(Ok(await Stores().ListAsync(_owner))); // reading still works
    }

    [Fact]
    public async Task Owner_cannot_touch_another_partners_store()
    {
        await Applied();
        var store = await NewStore();

        var stranger = await NewSeller("+996555000009");
        Ok(await Partners().ApplyAsync(stranger, new SavePartnerDto("Кафе", null)));
        Fails(await Stores().GetAsync(stranger, store.Id), "store_not_found");
        Fails(await Stores().UpdateAsync(stranger, store.Id, StoreDto()), "store_not_found");

        Fails(await Stores().ListAsync(Guid.NewGuid()), "partner_not_found"); // no application
    }

    [Theory]
    [InlineData(null, 74.5, "invalid_location")]
    [InlineData(91.0, 74.5, "invalid_location")]
    [InlineData(42.8, 181.0, "invalid_location")]
    public async Task Store_needs_a_valid_location(double? lat, double lng, string code)
    {
        await Applied();
        var dto = StoreDto() with { Lat = (decimal?)lat, Lng = (decimal)lng };
        Fails(await Stores().CreateAsync(_owner, dto), code);
    }

    [Fact]
    public async Task Store_fields_are_validated()
    {
        await Applied();
        Fails(await Stores().CreateAsync(_owner, StoreDto() with { Name = "" }), "invalid_name");
        Fails(await Stores().CreateAsync(_owner, StoreDto() with { City = null }), "invalid_city");
        Fails(await Stores().CreateAsync(_owner, StoreDto() with { Phone = "call me" }), "invalid_phone");
        Fails(await Stores().CreateAsync(_owner, StoreDto() with { PickupRetentionMinutes = 0 }), "invalid_retention");
    }

    [Fact]
    public async Task Working_hours_replace_the_week()
    {
        await Applied();
        var store = await NewStore();

        var week = Ok(await Stores().SetWorkingHoursAsync(_owner, store.Id,
        [
            new(1, new TimeOnly(14, 0), new TimeOnly(20, 0)),
            new(1, new TimeOnly(9, 0), new TimeOnly(13, 0)), // lunch break
            new(6, new TimeOnly(10, 0), new TimeOnly(16, 0)),
        ]));
        Assert.Equal(3, week.WorkingHours.Count);
        Assert.Equal(new TimeOnly(9, 0), week.WorkingHours[0].Open); // sorted

        var replaced = Ok(await Stores().SetWorkingHoursAsync(_owner, store.Id, [new(7, new TimeOnly(10, 0), new TimeOnly(12, 0))]));
        Assert.Single(replaced.WorkingHours);
        await using var db = PartnersDb();
        Assert.Single(db.StoreWorkingHours);
    }

    [Theory]
    [InlineData(0, 9, 18)]  // weekday
    [InlineData(8, 9, 18)]
    [InlineData(1, 18, 9)]  // closes before it opens
    [InlineData(1, 9, 9)]
    public async Task Bad_working_hours_are_refused(short weekday, int open, int close)
    {
        await Applied();
        var store = await NewStore();
        Fails(await Stores().SetWorkingHoursAsync(_owner, store.Id,
            [new(weekday, new TimeOnly(open, 0), new TimeOnly(close, 0))]), "invalid_hours");
    }

    [Fact]
    public async Task Overlapping_hours_are_refused()
    {
        await Applied();
        var store = await NewStore();
        Fails(await Stores().SetWorkingHoursAsync(_owner, store.Id,
        [
            new(2, new TimeOnly(9, 0), new TimeOnly(14, 0)),
            new(2, new TimeOnly(13, 0), new TimeOnly(18, 0)),
        ]), "invalid_hours");
    }

    // ---- staff

    [Fact]
    public async Task Staff_added_by_phone_gets_an_account_and_the_role()
    {
        await Applied();
        var store = await NewStore();

        var staff = Ok(await Stores().AddStaffAsync(_owner, store.Id, "0555 000 002"));
        Assert.Equal(StaffPhone, staff.Phone);

        await using (var db = IdentityDb())
        {
            var roles = await db.UserRoles.Where(r => r.UserId == staff.UserId).Select(r => r.Role).ToListAsync();
            Assert.Equal([UserRole.SellerStaff], roles);
        }

        Fails(await Stores().AddStaffAsync(_owner, store.Id, StaffPhone), "already_staff");
        Fails(await Stores().AddStaffAsync(_owner, store.Id, OwnerPhone), "owner_not_staff");
        Fails(await Stores().AddStaffAsync(_owner, store.Id, "12345"), "invalid_phone");
        Assert.Single(Ok(await Stores().ListStaffAsync(_owner, store.Id)));
    }

    [Fact]
    public async Task Existing_user_keeps_their_roles_when_added_as_staff()
    {
        await Applied();
        var store = await NewStore();
        var buyer = await Users().EnsureWithRoleAsync(StaffPhone, UserRole.Buyer);

        var staff = Ok(await Stores().AddStaffAsync(_owner, store.Id, StaffPhone));
        Assert.Equal(buyer.Id, staff.UserId);

        await using var db = IdentityDb();
        var roles = await db.UserRoles.Where(r => r.UserId == buyer.Id).Select(r => r.Role).OrderBy(r => r).ToListAsync();
        Assert.Equal([UserRole.Buyer, UserRole.SellerStaff], roles);
    }

    [Fact]
    public async Task SellerStaff_role_goes_with_the_last_store()
    {
        await Applied();
        var a = await NewStore("A");
        var b = await NewStore("B");
        var staff = Ok(await Stores().AddStaffAsync(_owner, a.Id, StaffPhone));
        Ok(await Stores().AddStaffAsync(_owner, b.Id, StaffPhone));

        Ok(await Stores().RemoveStaffAsync(_owner, a.Id, staff.UserId));
        Assert.True(await HasRole(staff.UserId, UserRole.SellerStaff)); // still works at B

        Ok(await Stores().RemoveStaffAsync(_owner, b.Id, staff.UserId));
        Assert.False(await HasRole(staff.UserId, UserRole.SellerStaff));

        Fails(await Stores().RemoveStaffAsync(_owner, b.Id, staff.UserId), "staff_not_found");
    }

    [Fact]
    public async Task My_stores_lists_owned_and_staffed_stores()
    {
        await Applied();
        var store = await NewStore();
        var staff = Ok(await Stores().AddStaffAsync(_owner, store.Id, StaffPhone));

        var asOwner = Assert.Single(await Stores().MyStoresAsync(_owner));
        Assert.Equal(StoreRelation.Owner, asOwner.Relation);
        Assert.Equal(PartnerStatus.Pending, asOwner.PartnerStatus);

        var asStaff = Assert.Single(await Stores().MyStoresAsync(staff.UserId));
        Assert.Equal(StoreRelation.Staff, asStaff.Relation);
        Assert.True(await Stores().CanWorkAtAsync(staff.UserId, store.Id));
        Assert.False(await Stores().CanWorkAtAsync(Guid.NewGuid(), store.Id));
    }

    // ---- first admins

    [Fact]
    public void Admin_phones_are_parsed_and_checked()
    {
        Assert.Equal(["+996555123456", "+996700111222"], AdminSeeder.ParsePhones(" 0555123456 ; +996700111222,"));
        Assert.Empty(AdminSeeder.ParsePhones(null));
        Assert.Throws<InvalidOperationException>(() => AdminSeeder.ParsePhones("+7 701 000 00 00"));
    }

    private async Task<bool> HasRole(Guid userId, UserRole role)
    {
        await using var db = IdentityDb();
        return await db.UserRoles.AnyAsync(r => r.UserId == userId && r.Role == role);
    }
}
