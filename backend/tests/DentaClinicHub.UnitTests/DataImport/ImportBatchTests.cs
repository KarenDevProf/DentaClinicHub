using DentaClinicHub.Domain;
using DentaClinicHub.Domain.DataImport;

namespace DentaClinicHub.UnitTests.DataImport;

public sealed class ImportBatchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static ImportBatch Draft() =>
        new(Guid.CreateVersion7(), ImportKind.Patients, "C:\\Users\\reception\\old list.csv", new string('a', 64), "[]", "{}", 3, null, Now);

    [Fact]
    public void File_name_is_kept_without_the_client_path()
    {
        Assert.Equal("old list.csv", Draft().FileName);
    }

    [Fact]
    public void A_finished_batch_cannot_be_committed_discarded_or_remapped()
    {
        var committed = Draft();
        committed.Commit(2, 1, Now);
        var discarded = Draft();
        discarded.Discard(Now);

        Assert.Equal((ImportStatus.Committed, 2, 1, Now), (committed.Status, committed.CreatedCount, committed.SkippedCount, committed.FinishedAtUtc));
        foreach (var batch in new[] { committed, discarded })
        {
            Assert.Equal(ValidationCodes.InvalidTransition, Assert.Throws<DomainValidationException>(() => batch.Commit(0, 0, Now)).Code);
            Assert.Throws<DomainValidationException>(() => batch.Discard(Now));
            Assert.Throws<DomainValidationException>(() => batch.SetMapping("{}"));
        }
    }

    [Fact]
    public void An_appointment_commit_is_marked_first_and_can_be_resumed_but_not_discarded()
    {
        var batch = Draft();

        batch.StartCommit();
        batch.StartCommit(); // an interrupted commit runs again

        Assert.Equal(ImportStatus.Committing, batch.Status);
        Assert.Throws<DomainValidationException>(() => batch.Discard(Now));
        batch.Commit(1, 0, Now);
        Assert.Equal(ImportStatus.Committed, batch.Status);
        Assert.Throws<DomainValidationException>(() => batch.StartCommit());
    }

    [Fact]
    public void Finishing_a_row_drops_its_cells()
    {
        var row = new ImportRow(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, "[\"Doe\",\"Jane\"]");
        var id = Guid.CreateVersion7();

        row.Finish(ImportRowOutcome.Created, id, new string('f', 64), null);

        Assert.Null(row.CellsJson);
        Assert.Equal((ImportRowOutcome.Created, id), (row.Outcome, row.EntityId));
    }
}
