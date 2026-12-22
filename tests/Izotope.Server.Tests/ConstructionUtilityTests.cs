using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Construction;

namespace Izotope.Server.Tests;

public sealed class ConstructionUtilityTests
{
    [Fact]
    public void Space_domain_allows_Utility_modules()
    {
        var allowed = ConstructionMath.AllowedCategories("space");

        Assert.Contains("Utility", allowed);
        Assert.Contains("Ship", allowed);
        Assert.Contains("Base", allowed);
        Assert.DoesNotContain("Utility", ConstructionMath.AllowedCategories("ground"));
    }

    [Fact]
    public void Construction_plan_for_Utility_has_no_domain_rejection_in_space()
    {
        var blueprint = new BlueprintInfo
        {
            Id = "bp_lab_n_16e638bb",
            Name = "Межзвездный сканер",
            Category = "Utility",
            Cells = [],
        };
        var settings = ConstructionSettings.From(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["domain"] = "space" });

        var plan = ConstructionPlanService.Build(
            entityId: 33720,
            blueprint: blueprint,
            settings: settings,
            expected: new Dictionary<uint, UInt128>(),
            balances: new Dictionary<LedgerId, UInt128>(),
            queueUsed: 0);

        Assert.DoesNotContain(plan.Reasons, reason => reason.Contains("Домен space", StringComparison.Ordinal));
        Assert.True(plan.CanBuild);
    }
}
