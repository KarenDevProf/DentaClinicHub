namespace DentaClinicHub.Worker;

public sealed class WorkerOptions
{
    public const string Section = "Worker";

    /// <summary>Runs the Hangfire server and the outbox loop. Tests turn it off and drive the jobs by hand.</summary>
    public bool ProcessingEnabled { get; set; } = true;

    public int HangfireWorkerCount { get; set; } = 2;

    /// <summary>How long startup waits for the database to be created and migrated (by the API) before giving up.</summary>
    public TimeSpan DatabaseWaitTimeout { get; set; } = TimeSpan.FromMinutes(5);

    public DashboardOptions Dashboard { get; set; } = new();

    /// <summary>Sign-in for the Hangfire dashboard: confidential Keycloak client, code flow with PKCE.</summary>
    public sealed class DashboardOptions
    {
        public string Authority { get; set; } = string.Empty;

        public string ClientId { get; set; } = "dentaclinichub-worker";

        public string ClientSecret { get; set; } = string.Empty;

        public bool RequireHttpsMetadata { get; set; } = true;
    }
}
