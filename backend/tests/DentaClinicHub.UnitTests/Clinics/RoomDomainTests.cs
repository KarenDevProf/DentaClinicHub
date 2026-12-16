using DentaClinicHub.Domain;
using DentaClinicHub.Domain.Clinics;

namespace DentaClinicHub.UnitTests.Clinics;

public class RoomDomainTests
{
    [Fact]
    public void Room_and_chair_names_are_trimmed_and_required()
    {
        var room = new Room(Guid.CreateVersion7(), Guid.CreateVersion7(), "  Room 1 ", RoomKind.Treatment, 0);
        Assert.Equal("Room 1", room.Name);

        Assert.Equal("name", Assert.Throws<DomainValidationException>(() => room.Update(" ", RoomKind.Other)).Field);
        Assert.Equal(ValidationCodes.TooLong, Assert.Throws<DomainValidationException>(() =>
            new DentalChair(Guid.CreateVersion7(), Guid.CreateVersion7(), room.Id, new string('x', 101), 0)).Code);
    }

    [Fact]
    public void Unknown_room_kind_is_rejected()
    {
        var error = Assert.Throws<DomainValidationException>(() =>
            new Room(Guid.CreateVersion7(), Guid.CreateVersion7(), "Room", (RoomKind)42, 0));

        Assert.Equal("kind", error.Field);
    }
}
