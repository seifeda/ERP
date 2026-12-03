using ERP.BuildingBlocks;
using ERP.Modules.Finance.Application.Abstractions;
using ERP.Modules.Finance.Contracts;
using ERP.Modules.Finance.Domain.Accounts;
using ERP.Modules.Finance.Infrastructure;
using ERP.SharedKernel.Primitives;
using NetArchTest.Rules;
using Shouldly;
using Xunit;

namespace ERP.ArchitectureTests;

public sealed class ModuleBoundaryTests
{
    [Fact]
    public void SharedKernel_ShouldNotDependOn_HigherLayers()
    {
        var result = Types.InAssembly(typeof(Entity).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.BuildingBlocks",
                "ERP.Host",
                "ERP.UI",
                "ERP.Modules",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void FinanceDomain_ShouldNotDependOn_InfrastructureOrFrameworks()
    {
        var result = Types.InAssembly(typeof(Account).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Finance.Application",
                "ERP.Modules.Finance.Infrastructure",
                "ERP.Modules.Finance.UI",
                "ERP.Modules.Finance.Contracts",
                "ERP.BuildingBlocks",
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void FinanceContracts_ShouldOnlyDependOn_SharedKernel()
    {
        var result = Types.InAssembly(typeof(FinancePermissions).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Finance.Domain",
                "ERP.Modules.Finance.Application",
                "ERP.Modules.Finance.Infrastructure",
                "ERP.Modules.Finance.UI",
                "ERP.BuildingBlocks")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void FinanceApplication_ShouldNotDependOn_InfrastructureOrUI()
    {
        var result = Types.InAssembly(typeof(IFinanceDbContext).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Finance.Infrastructure",
                "ERP.Modules.Finance.UI",
                "ERP.Host")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void BuildingBlocks_ShouldNotDependOn_AnyBusinessModule()
    {
        var result = Types.InAssembly(typeof(DependencyInjection).Assembly)
            .ShouldNot()
            .HaveDependencyOn("ERP.Modules")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void FinanceModule_ShouldImplement_IModule()
    {
        typeof(FinanceModule).IsAssignableTo(typeof(ERP.BuildingBlocks.Modules.IModule)).ShouldBeTrue();
    }

    [Fact]
    public void Finance_ShouldNotReference_IdentityInternals()
    {
        var result = Types.InAssembly(typeof(FinanceModule).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Identity.Domain",
                "ERP.Modules.Identity.Application",
                "ERP.Modules.Identity.Infrastructure",
                "ERP.Modules.Identity.UI")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void Identity_ShouldNotReference_FinanceInternals()
    {
        var result = Types.InAssembly(typeof(ERP.Modules.Identity.Infrastructure.IdentityModule).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Finance.Domain",
                "ERP.Modules.Finance.Application",
                "ERP.Modules.Finance.Infrastructure",
                "ERP.Modules.Finance.UI")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void Inventory_ShouldNotReference_FinanceOrIdentityInternals()
    {
        var result = Types.InAssembly(typeof(ERP.Modules.Inventory.Infrastructure.InventoryModule).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Finance.Domain",
                "ERP.Modules.Finance.Application",
                "ERP.Modules.Finance.Infrastructure",
                "ERP.Modules.Finance.UI",
                "ERP.Modules.Identity.Domain",
                "ERP.Modules.Identity.Application",
                "ERP.Modules.Identity.Infrastructure",
                "ERP.Modules.Identity.UI")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void ProcurementAndSales_ShouldNotReference_InventoryInternals()
    {
        var procResult = Types.InAssembly(typeof(ERP.Modules.Procurement.Infrastructure.ProcurementModule).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Inventory.Domain",
                "ERP.Modules.Inventory.Application",
                "ERP.Modules.Inventory.Infrastructure",
                "ERP.Modules.Sales.Domain",
                "ERP.Modules.Sales.Application",
                "ERP.Modules.Sales.Infrastructure")
            .GetResult();

        var salesResult = Types.InAssembly(typeof(ERP.Modules.Sales.Infrastructure.SalesModule).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                "ERP.Modules.Inventory.Domain",
                "ERP.Modules.Inventory.Application",
                "ERP.Modules.Inventory.Infrastructure",
                "ERP.Modules.Procurement.Domain",
                "ERP.Modules.Procurement.Application",
                "ERP.Modules.Procurement.Infrastructure")
            .GetResult();

        procResult.IsSuccessful.ShouldBeTrue();
        salesResult.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void Phase3OperationsModules_ShouldRemainIsolatedFromEachOther()
    {
        var mfg = Types.InAssembly(typeof(ERP.Modules.Manufacturing.Infrastructure.ManufacturingModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Quality", "ERP.Modules.SupplyChain", "ERP.Modules.Finance", "ERP.Modules.Inventory.Infrastructure")
            .GetResult();

        var qual = Types.InAssembly(typeof(ERP.Modules.Quality.Infrastructure.QualityModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Manufacturing", "ERP.Modules.SupplyChain", "ERP.Modules.Finance")
            .GetResult();

        var sc = Types.InAssembly(typeof(ERP.Modules.SupplyChain.Infrastructure.SupplyChainModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Manufacturing", "ERP.Modules.Quality", "ERP.Modules.Finance")
            .GetResult();

        mfg.IsSuccessful.ShouldBeTrue();
        qual.IsSuccessful.ShouldBeTrue();
        sc.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void Phase4PeopleAndServicesModules_ShouldRemainIsolated()
    {
        var hr = Types.InAssembly(typeof(ERP.Modules.HR.Infrastructure.HrModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Projects", "ERP.Modules.Support", "ERP.Modules.Assets", "ERP.Modules.Finance")
            .GetResult();
        var prj = Types.InAssembly(typeof(ERP.Modules.Projects.Infrastructure.ProjectsModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.HR", "ERP.Modules.Support", "ERP.Modules.Assets", "ERP.Modules.Finance")
            .GetResult();
        var sup = Types.InAssembly(typeof(ERP.Modules.Support.Infrastructure.SupportModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.HR", "ERP.Modules.Projects", "ERP.Modules.Assets", "ERP.Modules.Finance")
            .GetResult();
        var ast = Types.InAssembly(typeof(ERP.Modules.Assets.Infrastructure.AssetsModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.HR", "ERP.Modules.Projects", "ERP.Modules.Support", "ERP.Modules.Finance")
            .GetResult();

        hr.IsSuccessful.ShouldBeTrue();
        prj.IsSuccessful.ShouldBeTrue();
        sup.IsSuccessful.ShouldBeTrue();
        ast.IsSuccessful.ShouldBeTrue();
    }

    [Fact]
    public void Phase5GovernanceAnalyticsPlatformModules_ShouldRemainIsolated()
    {
        var comp = Types.InAssembly(typeof(ERP.Modules.Compliance.Infrastructure.ComplianceModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Analytics", "ERP.Modules.Platform", "ERP.Modules.Integrations", "ERP.Modules.Finance")
            .GetResult();
        var ana = Types.InAssembly(typeof(ERP.Modules.Analytics.Infrastructure.AnalyticsModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Compliance", "ERP.Modules.Platform", "ERP.Modules.Integrations", "ERP.Modules.Finance")
            .GetResult();
        var plat = Types.InAssembly(typeof(ERP.Modules.Platform.Infrastructure.PlatformModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Compliance", "ERP.Modules.Analytics", "ERP.Modules.Integrations", "ERP.Modules.Finance")
            .GetResult();
        var intg = Types.InAssembly(typeof(ERP.Modules.Integrations.Infrastructure.IntegrationsModule).Assembly)
            .ShouldNot().HaveDependencyOnAny("ERP.Modules.Compliance", "ERP.Modules.Analytics", "ERP.Modules.Platform", "ERP.Modules.Finance")
            .GetResult();

        comp.IsSuccessful.ShouldBeTrue();
        ana.IsSuccessful.ShouldBeTrue();
        plat.IsSuccessful.ShouldBeTrue();
        intg.IsSuccessful.ShouldBeTrue();
    }
}
