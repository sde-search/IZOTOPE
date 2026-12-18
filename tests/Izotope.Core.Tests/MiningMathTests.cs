using System.Globalization;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;

namespace Izotope.Core.Tests;

public class MiningMathTests
{
    private static MiningSettings Settings(
        int tier = 1,
        long rate = 60,
        long minDays = 1,
        long maxDays = 10,
        long unitsPerDay = 1000,
        uint? power = null,
        string target = "any",
        string pick = "lowest") =>
        new(
            rate,
            power ?? MiningSettings.DefaultPowerSubstance(tier),
            minDays,
            maxDays,
            unitsPerDay,
            target,
            pick);

    private static GameProperty Property(
        int tier,
        params LedgerId[] substances) =>
        new()
        {
            Id = "prop_mining",
            Title = "Добыча",
            Reader = MiningSettings.KeyForTier(tier),
            Substances = substances,
        };

    [Fact]
    public void TransferAmount_is_zero_without_channel_or_rate()
    {
        var settings = Settings(rate: 100);
        var full = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);

        Assert.Equal(UInt128.Zero, MiningMath.TransferAmount(settings, PropertyChannel.Empty));
        Assert.Equal(
            UInt128.Zero,
            MiningMath.TransferAmount(
                settings,
                new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 0)));
        Assert.Equal(
            UInt128.Zero,
            MiningMath.TransferAmount(Settings(rate: 0), full));
        Assert.Equal(0, MiningMath.RatePerHour(Settings(rate: 0), full));
    }

    [Fact]
    public void TransferAmount_is_rate_times_efficiency_without_losses()
    {
        var full = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 1000);
        var half = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 500);
        var third = new PropertyChannel(new UInt128(0, 1000), new UInt128(0, 1000), 333);

        Assert.Equal(new UInt128(0, 100), MiningMath.TransferAmount(Settings(rate: 100), full));
        Assert.Equal(new UInt128(0, 50), MiningMath.TransferAmount(Settings(rate: 100), half));
        Assert.Equal(new UInt128(0, 33), MiningMath.TransferAmount(Settings(rate: 100), third));
        Assert.Equal(33, MiningMath.RatePerHour(Settings(rate: 100), third));
    }

    [Fact]
    public void RatePerHour_saturates_to_long_max()
    {
        var huge = new PropertyChannel(UInt128.MaxValue, UInt128.MaxValue, 2000);
        Assert.Equal(long.MaxValue, MiningMath.RatePerHour(Settings(rate: long.MaxValue), huge));
    }

    [Fact]
    public void PowerSharePermille_is_zero_without_feeding_power_cells()
    {
        var settings = Settings(power: 110);
        var property = Property(1, new LedgerId(110), new LedgerId(101));

        Assert.Equal(
            0,
            MiningMath.PowerSharePermille(settings, [], property));

        Assert.Equal(
            0,
            MiningMath.PowerSharePermille(
                settings,
                [new MaterialFill(new LedgerId(102), new UInt128(0, 1000))],
                property));

        var powerNotFeeding = Property(1, new LedgerId(101));
        Assert.Equal(
            0,
            MiningMath.PowerSharePermille(
                settings,
                [
                    new MaterialFill(new LedgerId(110), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(101), new UInt128(0, 500)),
                ],
                powerNotFeeding));
    }

    [Fact]
    public void PowerSharePermille_counts_power_mass_among_feeding_cells()
    {
        var settings = Settings(power: 110);
        var property = Property(1, new LedgerId(110), new LedgerId(101));

        Assert.Equal(
            1000,
            MiningMath.PowerSharePermille(
                settings,
                [new MaterialFill(new LedgerId(110), new UInt128(0, 1000))],
                property));

        Assert.Equal(
            500,
            MiningMath.PowerSharePermille(
                settings,
                [
                    new MaterialFill(new LedgerId(110), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(101), new UInt128(0, 500)),
                ],
                property));

        // Не кормящие свойство ячейки не входят в знаменатель.
        Assert.Equal(
            500,
            MiningMath.PowerSharePermille(
                settings,
                [
                    new MaterialFill(new LedgerId(110), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(101), new UInt128(0, 500)),
                    new MaterialFill(new LedgerId(102), new UInt128(0, 9000)),
                ],
                property));
    }

    [Fact]
    public void PowerSharePermille_feeds_by_recipe_content()
    {
        // T2 206 содержит T1 101 с долей 300‰ (≥ 1%).
        var settings = Settings(power: 110);
        var property = Property(1, new LedgerId(110), new LedgerId(101));

        Assert.Equal(
            500,
            MiningMath.PowerSharePermille(
                settings,
                [
                    new MaterialFill(new LedgerId(110), new UInt128(0, 1000)),
                    new MaterialFill(new LedgerId(206), new UInt128(0, 1000)),
                ],
                property));
    }

    [Fact]
    public void PowerSharePermille_is_zero_for_unknown_power_substance()
    {
        var settings = Settings(power: 999);
        var property = Property(1, new LedgerId(110));

        Assert.Equal(
            0,
            MiningMath.PowerSharePermille(
                settings,
                [new MaterialFill(new LedgerId(110), new UInt128(0, 1000))],
                property));
    }

    [Fact]
    public void PowerSharePermille_handles_huge_masses_without_overflow()
    {
        var settings = Settings(power: 110);
        var property = Property(1, new LedgerId(110), new LedgerId(101));
        var half = UInt128.MaxValue / 2;

        Assert.Equal(
            1000,
            MiningMath.PowerSharePermille(
                settings,
                [new MaterialFill(new LedgerId(110), UInt128.MaxValue)],
                property));

        var share = MiningMath.PowerSharePermille(
            settings,
            [
                new MaterialFill(new LedgerId(110), half),
                new MaterialFill(new LedgerId(101), half),
            ],
            property);
        Assert.InRange(share, 499, 500);
    }

    [Fact]
    public void StarRadiusDays_interpolates_and_clamps()
    {
        var settings = Settings(minDays: 1, maxDays: 10);

        Assert.Equal(1, MiningMath.StarRadiusDays(settings, 0));
        Assert.Equal(10, MiningMath.StarRadiusDays(settings, 1000));
        Assert.Equal(5, MiningMath.StarRadiusDays(settings, 500));
        Assert.Equal(1, MiningMath.StarRadiusDays(settings, -100));
        Assert.Equal(10, MiningMath.StarRadiusDays(settings, 5000));

        var inverted = Settings(minDays: 5, maxDays: 2);
        Assert.Equal(5, MiningMath.StarRadiusDays(inverted, 0));
        Assert.Equal(5, MiningMath.StarRadiusDays(inverted, 1000));

        var negativeMin = Settings(minDays: -3, maxDays: 5);
        Assert.Equal(0, MiningMath.StarRadiusDays(negativeMin, 0));
    }

    [Fact]
    public void StarRadiusUnits_multiplies_days_by_units_per_day_and_saturates()
    {
        var settings = Settings(minDays: 1, maxDays: 10, unitsPerDay: 1000);

        Assert.Equal(1000, MiningMath.StarRadiusUnits(settings, 0));
        Assert.Equal(5000, MiningMath.StarRadiusUnits(settings, 500));
        Assert.Equal(10000, MiningMath.StarRadiusUnits(settings, 1000));

        var huge = Settings(minDays: 10, maxDays: 10, unitsPerDay: long.MaxValue);
        Assert.Equal(long.MaxValue / 4, MiningMath.StarRadiusUnits(huge, 1000));

        var zeroDays = Settings(minDays: 0, maxDays: 0);
        Assert.Equal(0, MiningMath.StarRadiusUnits(zeroDays, 1000));
    }

    [Fact]
    public void TargetKindAllowed_filters_player_ships_and_target_kind()
    {
        Assert.False(MiningMath.TargetKindAllowed("any", EntityTemplates.PlayerShip));
        Assert.False(MiningMath.TargetKindAllowed("any", EntityTemplates.Ship));
        Assert.False(MiningMath.TargetKindAllowed("star", EntityTemplates.PlayerShip));
        Assert.False(MiningMath.TargetKindAllowed("planet", EntityTemplates.Ship));

        Assert.True(MiningMath.TargetKindAllowed("star", EntityTemplates.Star));
        Assert.False(MiningMath.TargetKindAllowed("star", EntityTemplates.RockyPlanet));
        Assert.False(MiningMath.TargetKindAllowed("star", EntityTemplates.Base));

        Assert.True(MiningMath.TargetKindAllowed("planet", EntityTemplates.Planet));
        Assert.True(MiningMath.TargetKindAllowed("planet", EntityTemplates.RockyPlanet));
        Assert.True(MiningMath.TargetKindAllowed("planet", EntityTemplates.GasPlanet));
        Assert.False(MiningMath.TargetKindAllowed("planet", EntityTemplates.Star));
        Assert.False(MiningMath.TargetKindAllowed("planet", EntityTemplates.Base));

        Assert.True(MiningMath.TargetKindAllowed("any", EntityTemplates.Star));
        Assert.True(MiningMath.TargetKindAllowed("any", EntityTemplates.RockyPlanet));
        Assert.True(MiningMath.TargetKindAllowed("any", EntityTemplates.Base));
    }

    [Fact]
    public void InReach_uses_radius_for_stars_and_exact_position_for_others()
    {
        Assert.True(MiningMath.InReach(EntityTemplates.Star, 100, 200, 100, 200, 0));
        Assert.True(MiningMath.InReach(EntityTemplates.Star, 100, 200, 100, 5200, 5000));
        Assert.False(MiningMath.InReach(EntityTemplates.Star, 100, 200, 100, 5201, 5000));
        Assert.False(MiningMath.InReach(EntityTemplates.Star, 100, 200, 4000, 4200, 5000));

        Assert.True(MiningMath.InReach(EntityTemplates.RockyPlanet, 100, 200, 100, 200, 0));
        Assert.False(MiningMath.InReach(EntityTemplates.RockyPlanet, 100, 200, 101, 200, 10_000));
        Assert.True(MiningMath.InReach(EntityTemplates.GasPlanet, 100, 200, 100, 200, 0));
        Assert.False(MiningMath.InReach(EntityTemplates.GasPlanet, 100, 200, 100, 201, 10_000));
    }

    [Fact]
    public void PickSubstance_chooses_only_own_tier_with_lowest_highest_or_richest()
    {
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(101)] = new UInt128(0, 10),
            [new LedgerId(102)] = new UInt128(0, 500),
            [new LedgerId(110)] = new UInt128(0, 500),
            [new LedgerId(206)] = new UInt128(0, 900),
            [new LedgerId(301)] = new UInt128(0, 900),
        };

        Assert.Equal(new LedgerId(101), MiningMath.PickSubstance(1, balances, "lowest"));
        Assert.Equal(new LedgerId(110), MiningMath.PickSubstance(1, balances, "highest"));
        Assert.Equal(new LedgerId(102), MiningMath.PickSubstance(1, balances, "richest"));
        Assert.Equal(new LedgerId(101), MiningMath.PickSubstance(1, balances, "unknown"));
        Assert.Equal(new LedgerId(206), MiningMath.PickSubstance(2, balances, "lowest"));
        Assert.Equal(new LedgerId(301), MiningMath.PickSubstance(3, balances, "lowest"));
    }

    [Fact]
    public void PickSubstance_skips_zero_foreign_and_unknown_entries_and_returns_null()
    {
        var balances = new Dictionary<LedgerId, UInt128>
        {
            [new LedgerId(101)] = UInt128.Zero,
            [new LedgerId(201)] = new UInt128(0, 100),
            [new LedgerId(999)] = new UInt128(0, 100),
        };

        Assert.Null(MiningMath.PickSubstance(1, balances, "lowest"));
        Assert.Null(MiningMath.PickSubstance(1, new Dictionary<LedgerId, UInt128>(), "lowest"));
        Assert.Equal(
            new LedgerId(201),
            MiningMath.PickSubstance(2, balances, "highest"));
    }

    [Fact]
    public void Defaults_are_available_for_settings_factory()
    {
        var settings = MiningSettings.From(
            1,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["rate"] = 100L.ToString(CultureInfo.InvariantCulture),
            });

        Assert.Equal(100, settings.RatePerHour);
        Assert.Equal(110u, settings.PowerSubstance);
    }
}
