using System.Data;
using DentaClinicHub.Application.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DentaClinicHub.Infrastructure.Persistence;

/// <summary>One MERGE with HOLDLOCK: concurrent callers get distinct numbers, the first call starts at 1.</summary>
internal sealed class TenantCounters(AppDbContext db) : ITenantCounters
{
    private const string Sql = """
        DECLARE @result TABLE ([Value] int);
        MERGE [dbo].[TenantCounters] WITH (HOLDLOCK) AS t
        USING (SELECT @tenantId AS [TenantId], @name AS [Name]) AS s
            ON t.[TenantId] = s.[TenantId] AND t.[Name] = s.[Name]
        WHEN MATCHED THEN UPDATE SET [Value] = t.[Value] + 1
        WHEN NOT MATCHED THEN INSERT ([TenantId], [Name], [Value]) VALUES (s.[TenantId], s.[Name], 1)
        OUTPUT inserted.[Value] INTO @result;
        SELECT @next = [Value] FROM @result;
        """;

    public async Task<int> NextAsync(Guid tenantId, string name, CancellationToken cancellationToken)
    {
        var next = new SqlParameter("@next", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await db.Database.ExecuteSqlRawAsync(
            Sql,
            [new SqlParameter("@tenantId", tenantId), new SqlParameter("@name", name), next],
            cancellationToken).ConfigureAwait(false);
        return (int)next.Value;
    }
}
