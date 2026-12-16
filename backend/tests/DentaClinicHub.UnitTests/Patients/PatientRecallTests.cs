using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Patients;

namespace DentaClinicHub.UnitTests.Patients;

public sealed class PatientRecallTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly DateTimeOffset Visit = new(2026, 5, 10, 6, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static PatientRecall NewRecall(int months = 6) =>
        new(Tenant, Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Visit, months);

    [Fact]
    public void Due_date_is_the_last_visit_plus_the_interval()
    {
        var recall = NewRecall();
        Assert.Equal(new DateTimeOffset(2026, 11, 10, 6, 0, 0, TimeSpan.Zero), recall.DueAtUtc);
        Assert.Equal(RecallStatus.Open, recall.Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public void Interval_is_1_to_60_months(int months)
    {
        var error = Assert.Throws<DomainValidationException>(() => NewRecall(months));
        Assert.Equal("recallIntervalMonths", error.Field);

        var service = new DentalService(Tenant, new ServiceDetails(Guid.CreateVersion7(), "Cleaning", null, 30, null, null));
        Assert.Throws<DomainValidationException>(() => service.SetRecall(months));
        service.SetRecall(12);
        Assert.Equal(12, service.RecallIntervalMonths);
        service.SetRecall(null);
        Assert.Null(service.RecallIntervalMonths);
    }

    [Fact]
    public void Marks_keep_a_note_and_postpone_needs_a_future_date()
    {
        var recall = NewRecall();
        var user = Guid.CreateVersion7();

        recall.MarkContacted("  Will call back  ", user, Now);
        Assert.Equal(RecallStatus.Contacted, recall.Status);
        Assert.Equal("Will call back", recall.Note);
        Assert.Equal(user, recall.LastContactByUserId);

        Assert.Throws<DomainValidationException>(() => recall.Postpone(Now, null, user, Now));
        recall.Postpone(Now.AddMonths(1), "After holidays", user, Now);
        Assert.Equal(RecallStatus.Postponed, recall.Status);
        Assert.Equal(Now.AddMonths(1), recall.PostponedUntilUtc);

        recall.Decline(null, user, Now);
        Assert.Equal(RecallStatus.Declined, recall.Status);
        Assert.Null(recall.PostponedUntilUtc);

        recall.Reopen(user, Now);
        Assert.Equal(RecallStatus.Open, recall.Status);
    }

    [Fact]
    public void A_newer_visit_restarts_the_item_and_a_changed_interval_keeps_the_marks()
    {
        var recall = NewRecall();
        recall.Decline("Moved abroad", null, Now);

        recall.Sync(recall.LastAppointmentId, recall.LastVisitAtUtc, 12);
        Assert.Equal(RecallStatus.Declined, recall.Status);
        Assert.Equal(Visit.AddMonths(12), recall.DueAtUtc);

        var newer = Guid.CreateVersion7();
        recall.Sync(newer, Now, 12);
        Assert.Equal(RecallStatus.Open, recall.Status);
        Assert.Equal(newer, recall.LastAppointmentId);
        Assert.Equal(Now.AddMonths(12), recall.DueAtUtc);
        Assert.Null(recall.Note);
    }
}
