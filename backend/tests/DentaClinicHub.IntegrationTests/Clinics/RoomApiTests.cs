using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DentaClinicHub.Contracts.Clinics;
using DentaClinicHub.Domain.Clinics;
using DentaClinicHub.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.IntegrationTests.Clinics;

/// <summary>Task 2.2: rooms and dental chairs of a branch, archive rules, order, permissions and isolation.</summary>
[Collection(DatabaseTestGroup.Name)]
public sealed class RoomApiTests(SqlServerFixture sql) : IAsyncLifetime
{
    private readonly TwoClinicsDatabase _data = new(sql);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => _data.InitializeAsync();

    public ValueTask DisposeAsync() => _data.DisposeAsync();

    private async Task<(HttpClient Client, Guid BranchId)> OwnerAAsync()
    {
        var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);
        var branch = Assert.Single((await client.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantA, "/branches"), Ct))!);
        return (client, branch.Id);
    }

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> request)
    {
        var response = await request;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString();

    [Fact]
    public async Task Owner_adds_rooms_and_chairs_and_sees_them_in_order()
    {
        var (client, branchId) = await OwnerAAsync();
        using var _ = client;

        var xray = await ReadAsync<RoomResponse>(client.PostAsJsonAsync(Url(_data.TenantA, $"/branches/{branchId}/rooms"), new SaveRoomRequest("X-ray", "XRay"), Ct));
        var chair = await ReadAsync<ChairResponse>(client.PostAsJsonAsync(Url(_data.TenantA, $"/rooms/{xray.Id}/chairs"), new SaveChairRequest("Chair 2"), Ct));
        var rooms = (await client.GetFromJsonAsync<List<RoomResponse>>(Url(_data.TenantA, $"/branches/{branchId}/rooms"), Ct))!;

        Assert.Equal(["Room 1", "X-ray"], rooms.Select(r => r.Name));
        Assert.Equal("XRay", rooms[1].Kind);
        Assert.Equal([chair.Id], rooms[1].Chairs.Select(c => c.Id));

        var reorder = await client.PutAsJsonAsync(Url(_data.TenantA, $"/branches/{branchId}/rooms/order"), new ReorderRequest([xray.Id, rooms[0].Id]), Ct);
        Assert.Equal(HttpStatusCode.NoContent, reorder.StatusCode);
        rooms = (await client.GetFromJsonAsync<List<RoomResponse>>(Url(_data.TenantA, $"/branches/{branchId}/rooms"), Ct))!;
        Assert.Equal(["X-ray", "Room 1"], rooms.Select(r => r.Name));
    }

    [Fact]
    public async Task Names_are_unique_in_the_branch_and_kind_must_be_known()
    {
        var (client, branchId) = await OwnerAAsync();
        using var _ = client;
        var room = (await client.GetFromJsonAsync<List<RoomResponse>>(Url(_data.TenantA, $"/branches/{branchId}/rooms"), Ct))![0];

        var sameRoom = await client.PostAsJsonAsync(Url(_data.TenantA, $"/branches/{branchId}/rooms"), new SaveRoomRequest("Room 1", "Treatment"), Ct);
        var sameChair = await client.PostAsJsonAsync(Url(_data.TenantA, $"/rooms/{room.Id}/chairs"), new SaveChairRequest("Chair 1"), Ct);
        var badKind = await client.PostAsJsonAsync(Url(_data.TenantA, $"/branches/{branchId}/rooms"), new SaveRoomRequest("Room 9", "Kitchen"), Ct);

        Assert.Equal("duplicate", await CodeAsync(sameRoom));
        Assert.Equal("duplicate", await CodeAsync(sameChair));
        Assert.Equal("invalid", await CodeAsync(badKind));
    }

    [Fact]
    public async Task Room_with_active_chairs_cannot_be_archived_and_archived_room_takes_no_chairs()
    {
        var (client, branchId) = await OwnerAAsync();
        using var _ = client;
        var room = (await client.GetFromJsonAsync<List<RoomResponse>>(Url(_data.TenantA, $"/branches/{branchId}/rooms"), Ct))![0];

        var refused = await client.PostAsync(Url(_data.TenantA, $"/rooms/{room.Id}/archive"), null, Ct);
        Assert.Equal("hasActiveChairs", await CodeAsync(refused));

        await ReadAsync<ChairResponse>(client.PostAsync(Url(_data.TenantA, $"/chairs/{room.Chairs[0].Id}/archive"), null, Ct));
        var archived = await ReadAsync<RoomResponse>(client.PostAsync(Url(_data.TenantA, $"/rooms/{room.Id}/archive"), null, Ct));
        Assert.True(archived.IsArchived);

        var newChair = await client.PostAsJsonAsync(Url(_data.TenantA, $"/rooms/{room.Id}/chairs"), new SaveChairRequest("Chair 3"), Ct);
        var restoreChair = await client.PostAsync(Url(_data.TenantA, $"/chairs/{room.Chairs[0].Id}/restore"), null, Ct);
        Assert.Equal("archived", await CodeAsync(newChair));
        Assert.Equal("archived", await CodeAsync(restoreChair));
    }

    [Fact]
    public async Task Receptionist_reads_rooms_but_cannot_change_them()
    {
        var (owner, branchId) = await OwnerAAsync();
        owner.Dispose();
        using var client = _data.Factory.CreateClientAs(TwoClinicsDatabase.ReceptionistA);

        var read = await client.GetAsync(Url(_data.TenantA, $"/branches/{branchId}/rooms"), Ct);
        var create = await client.PostAsJsonAsync(Url(_data.TenantA, $"/branches/{branchId}/rooms"), new SaveRoomRequest("Room 2", "Treatment"), Ct);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Rooms_and_chairs_of_another_clinic_are_404()
    {
        using var ownerB = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerB);
        var branchB = Assert.Single((await ownerB.GetFromJsonAsync<List<BranchResponse>>(Url(_data.TenantB, "/branches"), Ct))!);
        var roomB = Assert.Single((await ownerB.GetFromJsonAsync<List<RoomResponse>>(Url(_data.TenantB, $"/branches/{branchB.Id}/rooms"), Ct))!);
        var chairB = Assert.Single(roomB.Chairs);
        using var ownerA = _data.Factory.CreateClientAs(TwoClinicsDatabase.OwnerA);

        HttpResponseMessage[] responses =
        [
            await ownerA.GetAsync(Url(_data.TenantA, $"/branches/{branchB.Id}/rooms"), Ct),
            await ownerA.PostAsJsonAsync(Url(_data.TenantA, $"/branches/{branchB.Id}/rooms"), new SaveRoomRequest("Intruder", "Other"), Ct),
            await ownerA.PutAsJsonAsync(Url(_data.TenantA, $"/rooms/{roomB.Id}"), new SaveRoomRequest("Taken", "Other"), Ct),
            await ownerA.PostAsJsonAsync(Url(_data.TenantA, $"/rooms/{roomB.Id}/chairs"), new SaveChairRequest("Intruder"), Ct),
            await ownerA.PutAsJsonAsync(Url(_data.TenantA, $"/chairs/{chairB.Id}"), new SaveChairRequest("Taken"), Ct),
            await ownerA.PostAsync(Url(_data.TenantA, $"/chairs/{chairB.Id}/archive"), null, Ct),
        ];

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        var stillB = Assert.Single((await ownerB.GetFromJsonAsync<List<RoomResponse>>(Url(_data.TenantB, $"/branches/{branchB.Id}/rooms"), Ct))!);
        Assert.Equal(("Room B", "Chair B", false), (stillB.Name, stillB.Chairs[0].Name, stillB.Chairs[0].IsArchived));
    }

    [Fact]
    public async Task Database_refuses_a_chair_whose_branch_differs_from_its_room()
    {
        var (client, _) = await OwnerAAsync();
        client.Dispose();
        await using var scope = _data.CreateScope(_data.TenantA, out var db);
        var room = await db.Rooms.FirstAsync(Ct);
        var otherBranch = new Branch(_data.TenantA, new BranchDetails("Other", null, null, null, null), null, DateTimeOffset.UtcNow);
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync(Ct);

        db.DentalChairs.Add(new DentalChair(_data.TenantA, otherBranch.Id, room.Id, "Mismatch", 9));

        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        Assert.IsType<SqlException>(error.InnerException);
    }

    private static Uri Url(Guid tenantId, string path) => new($"/api/v1/tenants/{tenantId}{path}", UriKind.Relative);
}
