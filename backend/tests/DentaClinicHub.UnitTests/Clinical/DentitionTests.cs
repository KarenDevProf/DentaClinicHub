using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinical;

namespace DentaClinicHub.UnitTests.Clinical;

public sealed class DentitionTests
{
    [Fact]
    public void Fdi_has_32_permanent_and_20_primary_teeth()
    {
        Assert.Equal(32, Fdi.PermanentTeeth.Count);
        Assert.Equal(20, Fdi.PrimaryTeeth.Count);
        Assert.All(Fdi.PermanentTeeth.Concat(Fdi.PrimaryTeeth), t => Assert.True(Fdi.IsValid(t)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(19)]
    [InlineData(56)]
    [InlineData(86)]
    [InlineData(91)]
    public void Numbers_outside_fdi_are_refused(int tooth)
    {
        Assert.False(Fdi.IsValid(tooth));
        Assert.Equal("tooth", Assert.Throws<DomainValidationException>(() => new ToothState(tooth, [], null)).Field);
    }

    [Theory]
    [InlineData(11, "mesial,distal,incisal,labial,palatal")]
    [InlineData(43, "mesial,distal,incisal,labial,lingual")]
    [InlineData(26, "mesial,distal,occlusal,buccal,palatal")]
    [InlineData(36, "mesial,distal,occlusal,buccal,lingual")]
    [InlineData(55, "mesial,distal,occlusal,buccal,palatal")]
    [InlineData(83, "mesial,distal,incisal,labial,lingual")]
    public void Surfaces_depend_on_tooth_type_and_jaw(int tooth, string surfaces)
    {
        Assert.Equal(surfaces.Split(','), Fdi.SurfacesOf(tooth));
    }

    [Fact]
    public void A_surface_the_tooth_does_not_have_is_refused()
    {
        var error = Assert.Throws<DomainValidationException>(() =>
            new ToothState(11, [new ToothCondition(ToothConditionType.Caries, [ToothSurfaces.Occlusal])], null));

        Assert.Equal("surfaces", error.Field);
    }

    [Fact]
    public void Whole_tooth_conditions_take_no_surfaces_and_codes_are_known()
    {
        Assert.Equal("surfaces", Assert.Throws<DomainValidationException>(() =>
            new ToothState(36, [new ToothCondition(ToothConditionType.Crown, [ToothSurfaces.Mesial])], null)).Field);
        Assert.Equal("conditions", Assert.Throws<DomainValidationException>(() =>
            new ToothState(36, [new ToothCondition("decay", [])], null)).Field);
    }

    [Fact]
    public void Healthy_excludes_others_and_missing_goes_only_with_a_bridge()
    {
        var healthy = Assert.Throws<DomainValidationException>(() => new ToothState(36,
            [new ToothCondition(ToothConditionType.Healthy, []), new ToothCondition(ToothConditionType.Caries, [ToothSurfaces.Occlusal])], null));
        Assert.Equal(ValidationCodes.Contradictory, healthy.Code);
        Assert.Equal(ValidationCodes.Contradictory, Assert.Throws<DomainValidationException>(() => new ToothState(36,
            [new ToothCondition(ToothConditionType.Missing, []), new ToothCondition(ToothConditionType.Filling, [ToothSurfaces.Occlusal])], null)).Code);

        var pontic = new ToothState(36, [new ToothCondition(ToothConditionType.Bridge, []), new ToothCondition(ToothConditionType.Missing, [])], null);
        Assert.Equal([ToothConditionType.Missing, ToothConditionType.Bridge], pontic.Conditions.Select(c => c.Code));
    }

    [Fact]
    public void Conditions_and_surfaces_are_kept_in_a_fixed_order_and_no_conditions_means_no_data()
    {
        var state = new ToothState(36,
        [
            new ToothCondition(ToothConditionType.Filling, [ToothSurfaces.Occlusal, ToothSurfaces.Mesial, ToothSurfaces.Mesial]),
            new ToothCondition(ToothConditionType.Caries, [ToothSurfaces.Distal]),
        ], "  Secondary caries  ");

        Assert.Equal([ToothConditionType.Caries, ToothConditionType.Filling], state.Conditions.Select(c => c.Code));
        Assert.Equal([ToothSurfaces.Mesial, ToothSurfaces.Occlusal], state.Conditions[1].Surfaces);
        Assert.Equal("Secondary caries", state.Note);
        Assert.True(new ToothState(36, [], null).IsNoData);
    }

    [Fact]
    public void A_condition_is_listed_once()
    {
        Assert.Equal(ValidationCodes.Duplicate, Assert.Throws<DomainValidationException>(() => new ToothState(36,
            [new ToothCondition(ToothConditionType.Caries, [ToothSurfaces.Distal]), new ToothCondition(ToothConditionType.Caries, [ToothSurfaces.Mesial])], null)).Code);
    }
}
