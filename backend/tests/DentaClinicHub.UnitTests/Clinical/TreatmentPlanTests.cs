using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;

namespace DentaClinicHub.UnitTests.Clinical;

public sealed class TreatmentPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();

    private static TreatmentPlan Plan() => new(Tenant, Guid.NewGuid(), null, "protected", null, Now);

    private static TreatmentPlanItem Item(TreatmentPlan plan, int sequence = 1, int? tooth = 36) =>
        new(Tenant, plan, Guid.NewGuid(), tooth, tooth is null ? null : ["occlusal"], 20000m, sequence);

    private static TreatmentPlan Approved(out List<TreatmentPlanItem> items)
    {
        var plan = Plan();
        items = [Item(plan), Item(plan, 2, 46)];
        plan.Propose(items);
        plan.Approve(null, Now);
        return plan;
    }

    [Fact]
    public void Draft_is_proposed_only_with_an_item_and_approved_only_when_proposed()
    {
        var plan = Plan();
        Assert.Equal("items", Assert.Throws<DomainValidationException>(() => plan.Propose([])).Field);
        Assert.Equal(ValidationCodes.InvalidTransition, Assert.Throws<DomainValidationException>(() => plan.Approve(null, Now)).Code);

        var item = Item(plan);
        item.Cancel("Not needed");
        Assert.Throws<DomainValidationException>(() => plan.Propose([item])); // only cancelled items

        plan.Propose([item, Item(plan, 2)]);
        plan.ReturnToDraft();
        plan.Propose([Item(plan)]);
        plan.Approve(null, Now);
        Assert.Equal((TreatmentPlanStatus.Approved, Now), (plan.Status, plan.ApprovedAtUtc!.Value));
        Assert.Throws<DomainValidationException>(plan.EnsureEditable);
    }

    [Fact]
    public void An_approved_plan_starts_completes_and_reopens_with_its_items()
    {
        var plan = Approved(out var items);
        Assert.Null(plan.Refresh(items));

        items[0].Schedule(Guid.NewGuid());
        Assert.Equal(TreatmentPlanStatus.InProgress, plan.Refresh(items));

        var procedure = Guid.NewGuid();
        items[0].Complete(procedure, Now);
        Assert.Null(plan.Refresh(items));
        items[1].Cancel("Patient declined");
        Assert.Equal(TreatmentPlanStatus.Completed, plan.Refresh(items)); // every item left is done

        items[0].Reopen();
        Assert.Equal(TreatmentPlanItemStatus.Scheduled, items[0].Status); // it still has its visit
        Assert.Equal(TreatmentPlanStatus.InProgress, plan.Refresh(items));
    }

    [Fact]
    public void A_draft_plan_is_not_moved_by_its_items_and_a_cancelled_plan_is_closed()
    {
        var plan = Plan();
        List<TreatmentPlanItem> items = [Item(plan)];
        Assert.Null(plan.Refresh(items));

        Assert.Equal("reason", Assert.Throws<DomainValidationException>(() => plan.Cancel(" ")).Field);
        plan.Cancel("Moved abroad");
        Assert.Equal(TreatmentPlanStatus.Cancelled, plan.Status);
        Assert.Empty(plan.AllowedActions());
        Assert.Throws<DomainValidationException>(() => plan.Cancel("Again"));
        Assert.Throws<DomainValidationException>(() => plan.SetContent("new"));
    }

    [Fact]
    public void Item_price_is_whole_drams_and_the_discount_at_most_the_price()
    {
        var item = Item(Plan());
        item.SetPrice(15000m, 1500m);
        Assert.Equal(13500m, item.Total);
        Assert.Equal("price", Assert.Throws<DomainValidationException>(() => item.SetPrice(100.5m, 0)).Field);
        Assert.Equal("price", Assert.Throws<DomainValidationException>(() => item.SetPrice(-1m, 0)).Field);
        Assert.Equal("discount", Assert.Throws<DomainValidationException>(() => item.SetPrice(1000m, 1001m)).Field);
    }

    [Fact]
    public void Item_surfaces_need_a_tooth_and_follow_its_order()
    {
        var plan = Plan();
        var item = new TreatmentPlanItem(Tenant, plan, Guid.NewGuid(), 16, ["occlusal", "mesial", "occlusal"], 0m, 1);
        Assert.Equal(["mesial", "occlusal"], item.SurfaceList);
        Assert.Equal("surfaces", Assert.Throws<DomainValidationException>(() => new TreatmentPlanItem(Tenant, plan, Guid.NewGuid(), null, ["mesial"], 0m, 1)).Field);
        Assert.Equal("surfaces", Assert.Throws<DomainValidationException>(() => new TreatmentPlanItem(Tenant, plan, Guid.NewGuid(), 11, ["occlusal"], 0m, 1)).Field);
        Assert.Equal("recallIntervalMonths", Assert.Throws<DomainValidationException>(() => item.SetDetails(null, null, 0)).Field);
    }

    [Fact]
    public void A_done_or_cancelled_item_cannot_be_booked_done_again_or_cancelled()
    {
        var plan = Approved(out var items);
        items[0].Complete(Guid.NewGuid(), Now);
        Assert.Throws<DomainValidationException>(() => items[0].Schedule(Guid.NewGuid()));
        Assert.Throws<DomainValidationException>(() => items[0].Complete(Guid.NewGuid(), Now));
        Assert.Throws<DomainValidationException>(() => items[0].Cancel("x"));
        items[1].Cancel("x");
        Assert.Throws<DomainValidationException>(items[1].Reopen);
        Assert.Throws<DomainValidationException>(() => items[1].SetDetails(null, null, null));
        Assert.Equal(TreatmentPlanStatus.Approved, plan.Status);
    }
}
