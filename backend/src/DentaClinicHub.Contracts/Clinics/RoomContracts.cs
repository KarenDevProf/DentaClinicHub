namespace DentaClinicHub.Contracts.Clinics;

/// <summary>Room kind: Treatment, Surgery, XRay or Other.</summary>
public sealed record RoomResponse(
    Guid Id,
    Guid BranchId,
    string Name,
    string Kind,
    bool IsArchived,
    IReadOnlyList<ChairResponse> Chairs);

public sealed record ChairResponse(Guid Id, Guid RoomId, string Name, bool IsArchived);

public sealed record SaveRoomRequest(string Name, string Kind);

public sealed record SaveChairRequest(string Name);

/// <summary>The full new order of ids (rooms of a branch or chairs of a room). Unknown or missing ids are rejected.</summary>
public sealed record ReorderRequest(IReadOnlyList<Guid> Ids);
