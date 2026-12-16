namespace DentaClinicHub.Contracts.Clinical;

/// <param name="Code">healthy, caries, fracture, missing, filling, crown, implant, rootCanal, bridge or other.</param>
/// <param name="Surfaces">mesial, distal, occlusal, incisal, buccal, labial, lingual, palatal; empty = the whole tooth.</param>
public sealed record ToothConditionDto(string Code, IReadOnlyList<string> Surfaces);

/// <param name="BasedOnVersion">The tooth's version the form was opened with (0 = no record yet); a newer one gives 409 CONCURRENT_CHANGE.</param>
/// <param name="Conditions">The whole state of the tooth; empty means "no data".</param>
/// <param name="EncounterId">The open visit at which this is recorded, if any.</param>
/// <param name="Reason">Optional: why an earlier record is corrected.</param>
public sealed record SaveToothRequest(int BasedOnVersion, IReadOnlyList<ToothConditionDto> Conditions, string? Note, Guid? EncounterId, string? Reason);

/// <summary>A version of one tooth.</summary>
public sealed record ToothRecordDto(
    int Tooth,
    int Version,
    IReadOnlyList<ToothConditionDto> Conditions,
    string? Note,
    Guid? EncounterId,
    string? Reason,
    string? RecordedBy,
    DateTimeOffset RecordedAtUtc);

/// <param name="AtUtc">The moment the chart shows (now when not asked for a date).</param>
/// <param name="Teeth">Only teeth with a record; any other tooth is "no data".</param>
public sealed record DentalChartResponse(DateTimeOffset AtUtc, IReadOnlyList<ToothRecordDto> Teeth);

public sealed record ConditionTypeDto(string Code, string Kind, bool OnSurfaces);

public sealed record ToothSurfacesDto(int Tooth, bool Primary, IReadOnlyList<string> Surfaces);

/// <summary>The dictionaries the chart is drawn from (a draft list, to be reviewed by a dentist).</summary>
public sealed record DentalChartCatalogResponse(IReadOnlyList<ConditionTypeDto> Conditions, IReadOnlyList<ToothSurfacesDto> Teeth);
