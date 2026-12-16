using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Catalog;
using DentaClinicHub.Domain.Clinical;

namespace DentaClinicHub.UnitTests.Clinical;

public sealed class TreatmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);

    private static ToothState State(int tooth, params ToothCondition[] conditions) => new(tooth, conditions, null);

    private static ToothCondition C(string code, params string[] surfaces) => new(code, surfaces);

    [Fact]
    public void A_filling_covers_caries_on_its_surfaces_and_keeps_the_rest()
    {
        var before = State(36, C(ToothConditionType.Caries, ToothSurfaces.Occlusal, ToothSurfaces.Distal));

        var after = before.AfterProcedure(ToothConditionType.Filling, [ToothSurfaces.Occlusal], null);

        Assert.Equal([C(ToothConditionType.Caries, ToothSurfaces.Distal), C(ToothConditionType.Filling, ToothSurfaces.Occlusal)], after.Conditions);
    }

    [Fact]
    public void A_second_filling_joins_the_first_and_healthy_is_no_longer_true()
    {
        var filled = State(36, C(ToothConditionType.Filling, ToothSurfaces.Mesial)).AfterProcedure(ToothConditionType.Filling, [ToothSurfaces.Occlusal], null);
        Assert.Equal([C(ToothConditionType.Filling, ToothSurfaces.Mesial, ToothSurfaces.Occlusal)], filled.Conditions);

        var crowned = State(11, C(ToothConditionType.Healthy)).AfterProcedure(ToothConditionType.Crown, [], "Zirconia");
        Assert.Equal([C(ToothConditionType.Crown)], crowned.Conditions);
        Assert.Equal("Zirconia", crowned.Note);
    }

    [Fact]
    public void An_extraction_leaves_only_missing_and_an_implant_replaces_missing()
    {
        var extracted = State(46, C(ToothConditionType.Caries, ToothSurfaces.Occlusal), C(ToothConditionType.Crown)).AfterProcedure(ToothConditionType.Missing, [], null);
        Assert.Equal([C(ToothConditionType.Missing)], extracted.Conditions);

        var implanted = extracted.AfterProcedure(ToothConditionType.Implant, [], null);
        Assert.Equal([C(ToothConditionType.Implant)], implanted.Conditions);
    }

    [Fact]
    public void Only_restorations_and_missing_are_procedure_effects()
    {
        Assert.Throws<DomainValidationException>(() => State(36).AfterProcedure(ToothConditionType.Caries, [], null));
        var service = new DentalService(Guid.NewGuid(), new ServiceDetails(Guid.NewGuid(), "Filling", null, 30, null, null));
        service.SetChartCondition("filling");
        Assert.Equal("filling", service.ChartCondition);
        Assert.Equal("chartCondition", Assert.Throws<DomainValidationException>(() => service.SetChartCondition("healthy")).Field);
        service.SetChartCondition(" ");
        Assert.Null(service.ChartCondition);
    }

    [Fact]
    public void A_diagnosis_needs_a_code_of_the_list_or_text()
    {
        Assert.Equal(("K02.1", null), Diagnosis.Validate(" K02.1 ", null));
        Assert.Equal((null, "Suspected crack"), Diagnosis.Validate(null, " Suspected crack "));
        Assert.Equal(ValidationCodes.Required, Assert.Throws<DomainValidationException>(() => Diagnosis.Validate(" ", "")).Code);
        Assert.Equal("code", Assert.Throws<DomainValidationException>(() => Diagnosis.Validate("J45", null)).Field);
    }

    [Fact]
    public void A_withdrawal_needs_a_reason_and_happens_once()
    {
        var diagnosis = new Diagnosis(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 36, "x", null, Now);

        Assert.Equal("reason", Assert.Throws<DomainValidationException>(() => diagnosis.Withdraw(" ", null, Now)).Field);
        diagnosis.Withdraw("Wrong tooth", null, Now);
        Assert.True(diagnosis.IsWithdrawn);
        Assert.Throws<DomainValidationException>(() => diagnosis.Withdraw("Again", null, Now));
    }

    [Fact]
    public void A_procedure_checks_surfaces_against_the_tooth()
    {
        Assert.Equal("surfaces", Assert.Throws<DomainValidationException>(() =>
            new Procedure(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 11, [ToothSurfaces.Occlusal], null, Now)).Field);
        Assert.Equal("surfaces", Assert.Throws<DomainValidationException>(() =>
            new Procedure(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, [ToothSurfaces.Mesial], null, Now)).Field);

        var procedure = new Procedure(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 36,
            [ToothSurfaces.Occlusal, ToothSurfaces.Mesial], null, Now);
        Assert.Equal([ToothSurfaces.Mesial, ToothSurfaces.Occlusal], procedure.SurfaceList);
        Assert.Equal("reason", Assert.Throws<DomainValidationException>(() => procedure.Void(null, null, Now)).Field);
        procedure.Void("Recorded twice", null, Now);
        Assert.True(procedure.IsVoided);
    }
}
