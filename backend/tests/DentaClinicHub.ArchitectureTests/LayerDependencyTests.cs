using System.Reflection;
using DentaClinicHub.Application;
using DentaClinicHub.Contracts.System;
using DentaClinicHub.Domain;
using DentaClinicHub.Infrastructure;
using DentaClinicHub.SharedKernel;
using NetArchTest.Rules;

namespace DentaClinicHub.ArchitectureTests;

/// <summary>Dependency rules from docs/spec/04-solution-layers.md.</summary>
public class LayerDependencyTests
{
    private static readonly Assembly SharedKernel = typeof(Entity).Assembly;
    private static readonly Assembly Domain = typeof(DomainAssembly).Assembly;
    private static readonly Assembly Application = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly Contracts = typeof(ApiInfoResponse).Assembly;
    private static readonly Assembly Infrastructure = typeof(Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly Worker = typeof(Worker.WorkerMarker).Assembly;

    private const string Ns = "DentaClinicHub.";

    [Fact]
    public void SharedKernel_depends_on_no_other_project_or_framework()
    {
        AssertNoDependencies(SharedKernel,
            Ns + "Domain", Ns + "Application", Ns + "Infrastructure", Ns + "Api", Ns + "Bff", Ns + "Contracts",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore");
    }

    [Fact]
    public void Domain_does_not_depend_on_outer_layers_or_frameworks()
    {
        AssertNoDependencies(Domain,
            Ns + "Application", Ns + "Infrastructure", Ns + "Api", Ns + "Bff", Ns + "Contracts",
            "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Microsoft.Data.SqlClient");
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_web()
    {
        // EF Core abstractions (DbSet, LINQ) are allowed in Application; providers and SQL are not.
        AssertNoDependencies(Application,
            Ns + "Infrastructure", Ns + "Api", Ns + "Bff",
            "Microsoft.EntityFrameworkCore.SqlServer", "Microsoft.AspNetCore", "Microsoft.Data.SqlClient");
    }

    [Fact]
    public void Contracts_are_plain_dtos_without_domain_or_ef()
    {
        AssertNoDependencies(Contracts,
            Ns + "Domain", Ns + "Application", Ns + "Infrastructure", Ns + "Api",
            "Microsoft.EntityFrameworkCore");
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_web_hosts()
    {
        AssertNoDependencies(Infrastructure, Ns + "Api", Ns + "Bff");
    }

    [Fact]
    public void Worker_is_a_host_that_does_not_depend_on_other_hosts()
    {
        AssertNoDependencies(Worker, Ns + "Api", Ns + "Bff");
    }

    [Fact]
    public void Only_the_worker_knows_hangfire()
    {
        // Jobs and outbox handlers stay plain classes; Hangfire can be replaced without touching business code (ADR 0018).
        AssertNoDependencies(Domain, "Hangfire");
        AssertNoDependencies(Application, "Hangfire");
        AssertNoDependencies(Infrastructure, "Hangfire");
    }

    [Fact]
    public void Infrastructure_implementations_are_not_public_by_default()
    {
        var result = Types.InAssembly(Infrastructure)
            .That().ImplementInterface(typeof(Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck))
            .Should().NotBePublic()
            .GetResult();

        Assert.True(result.IsSuccessful, Failing(result));
    }

    private static void AssertNoDependencies(Assembly assembly, params string[] forbidden)
    {
        var result = Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult();
        Assert.True(result.IsSuccessful, Failing(result));
    }

    private static string Failing(NetArchTest.Rules.TestResult result) =>
        "Violating types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
