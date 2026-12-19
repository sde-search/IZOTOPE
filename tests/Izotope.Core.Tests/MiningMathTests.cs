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
    public void PickSubstance_skips_slag()
    {
        var slagOnly = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Slag] = new UInt128(0, 1000),
        };
        Assert.Null(MiningMath.PickSubstance(2, slagOnly, "lowest"));
        Assert.Null(MiningMath.PickSubstance(2, slagOnly, "highest"));
        Assert.Null(MiningMath.PickSubstance(2, slagOnly, "richest"));

        var mixed = new Dictionary<LedgerId, UInt128>
        {
            [SubstanceLedgers.Slag] = new UInt128(0, 9000),
            [new LedgerId(206)] = new UInt128(0, 20),
        };
        Assert.Equal(new LedgerId(206), MiningMath.PickSubstance(2, mixed, "lowest"));
        Assert.Equal(new LedgerId(206), MiningMath.PickSubstance(2, mixed, "highest"));
        Assert.Equal(new LedgerId(206), MiningMath.PickSubstance(2, mixed, "richest"));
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

    [Fact]
    public void DistanceUnits_is_integer_floor_sqrt_and_saturates()
    {
        Assert.Equal(UInt128.Zero, MiningMath.DistanceSquared(0, 0, 0, 0));
        Assert.Equal(new UInt128(0, 25), MiningMath.DistanceSquared(0, 0, 3, 4));
        Assert.Equal(new UInt128(0, 25), MiningMath.DistanceSquared(long.MaxValue - 3, 0, long.MaxValue, 4));
        Assert.Equal(
            UInt128.MaxValue,
            MiningMath.DistanceSquared(long.MinValue, long.MinValue, long.MaxValue, long.MaxValue));

        Assert.Equal(0, MiningMath.DistanceUnits(0, 0, 0, 0));
        Assert.Equal(5, MiningMath.DistanceUnits(0, 0, 3, 4));
        Assert.Equal(5, MiningMath.DistanceUnits(10, 20, 13, 24));
        Assert.Equal(long.MaxValue, MiningMath.DistanceUnits(0, 0, long.MaxValue, 0));

        // Большие координаты: разница без переполнения long и корень без переполнения.
        Assert.Equal(5, MiningMath.DistanceUnits(long.MaxValue - 3, 0, long.MaxValue, 4));
        Assert.Equal(4, MiningMath.DistanceUnits(long.MinValue, 0, long.MinValue + 4, 0));
        Assert.Equal(
            long.MaxValue,
            MiningMath.DistanceUnits(long.MinValue, long.MinValue, long.MaxValue, long.MaxValue));
    }

    [Fact]
    public void DistanceFactorPermille_is_one_at_zero_and_zero_at_radius_or_beyond()
    {
        Assert.Equal(1000, MiningMath.DistanceFactorPermille(0, 1000));
        Assert.Equal(500, MiningMath.DistanceFactorPermille(500, 1000));
        Assert.Equal(1, MiningMath.DistanceFactorPermille(999, 1000));
        Assert.Equal(0, MiningMath.DistanceFactorPermille(1000, 1000));
        Assert.Equal(0, MiningMath.DistanceFactorPermille(1001, 1000));
        Assert.Equal(0, MiningMath.DistanceFactorPermille(0, 0));
        Assert.Equal(0, MiningMath.DistanceFactorPermille(100, -5));

        // Отрицательная дистанция трактуется как ноль.
        Assert.Equal(1000, MiningMath.DistanceFactorPermille(-10, 1000));

        // Большой радиус не переполняет при умножении на 1000.
        Assert.Equal(1000, MiningMath.DistanceFactorPermille(0, long.MaxValue));
        var halfRadius = long.MaxValue / 2;
        var expected = (UInt128)(long.MaxValue - halfRadius)
            * (UInt128)1000
            / (UInt128)long.MaxValue;
        Assert.Equal((int)expected, MiningMath.DistanceFactorPermille(halfRadius, long.MaxValue));
    }

    [Fact]
    public void EffectiveNumerator_multiplies_and_clamps_permille_factors()
    {
        Assert.Equal(UInt128.Zero, MiningMath.EffectiveNumerator(0, 1000, 1000));
        Assert.Equal(UInt128.Zero, MiningMath.EffectiveNumerator(-5, 1000, 1000));
        Assert.Equal(UInt128.Zero, MiningMath.EffectiveNumerator(100, 0, 1000));
        Assert.Equal(UInt128.Zero, MiningMath.EffectiveNumerator(100, 1000, 0));

        Assert.Equal(new UInt128(0, 100_000_000), MiningMath.EffectiveNumerator(100, 1000, 1000));
        Assert.Equal(new UInt128(0, 25_000_000), MiningMath.EffectiveNumerator(100, 500, 500));
        Assert.Equal(new UInt128(0, 10_000_000), MiningMath.EffectiveNumerator(100, 1000, 100));

        // Кламп множителей 0..1000.
        Assert.Equal(new UInt128(0, 100_000_000), MiningMath.EffectiveNumerator(100, 2000, 1000));
        Assert.Equal(new UInt128(0, 100_000_000), MiningMath.EffectiveNumerator(100, 1000, 2000));
        Assert.Equal(UInt128.Zero, MiningMath.EffectiveNumerator(100, -1, 1000));

        // Большой rate не переполняет UInt128.
        var huge = MiningMath.EffectiveNumerator(long.MaxValue, 1000, 1000);
        Assert.Equal((UInt128)long.MaxValue * (UInt128)1_000_000, huge);
    }

    [Fact]
    public void Accumulate_splits_whole_quanta_and_keeps_remainder()
    {
        Assert.Equal((UInt128.Zero, UInt128.Zero), MiningMath.Accumulate(UInt128.Zero, UInt128.Zero));
        Assert.Equal(
            (UInt128.Zero, new UInt128(0, 999_999)),
            MiningMath.Accumulate(UInt128.Zero, new UInt128(0, 999_999)));
        Assert.Equal(
            (new UInt128(0, 1), UInt128.Zero),
            MiningMath.Accumulate(UInt128.Zero, new UInt128(0, 1_000_000)));
        Assert.Equal(
            (new UInt128(0, 1), new UInt128(0, 100_000)),
            MiningMath.Accumulate(new UInt128(0, 500_000), new UInt128(0, 600_000)));

        // Прогресс >= D нормализуется (не превращается в лишний квант).
        Assert.Equal(
            (UInt128.Zero, new UInt128(0, 500_000)),
            MiningMath.Accumulate(new UInt128(0, 1_500_000), UInt128.Zero));

        // Переполнение UInt128 насыщается.
        Assert.Equal(
            (UInt128.MaxValue / (UInt128)1_000_000, UInt128.MaxValue % (UInt128)1_000_000),
            MiningMath.Accumulate(UInt128.MaxValue, UInt128.MaxValue));
    }

    [Fact]
    public void IsAllowedTarget_rejects_ships_and_foreign_structures_but_allows_celestial_bodies()
    {
        Assert.False(MiningMath.IsAllowedTarget("any", EntityTemplates.PlayerShip, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("any", EntityTemplates.Ship, 1001, 1001));
        Assert.False(MiningMath.IsAllowedTarget("star", EntityTemplates.Ship, null, 1001));

        // Чужая постройка запрещена, своя и нейтральная — разрешены.
        Assert.False(MiningMath.IsAllowedTarget("any", EntityTemplates.Base, 1002, 1001));
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.Base, 1001, 1001));
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.Base, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("any", EntityTemplates.ShipModule, 1002, 1001));
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.ShipModule, 1001, 1001));

        // Чужие и свои звёзды/планеты разрешены при любом контроллере.
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.Star, 1002, 1001));
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.RockyPlanet, 1002, 1001));
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.GasPlanet, 1001, 1001));
        Assert.True(MiningMath.IsAllowedTarget("any", EntityTemplates.Planet, null, 1001));
    }

    [Fact]
    public void IsAllowedTarget_applies_star_planet_filter_and_treats_unknown_as_any()
    {
        Assert.True(MiningMath.IsAllowedTarget("star", EntityTemplates.Star, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("star", EntityTemplates.RockyPlanet, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("star", EntityTemplates.Base, null, 1001));

        Assert.True(MiningMath.IsAllowedTarget("planet", EntityTemplates.Planet, 1002, 1001));
        Assert.True(MiningMath.IsAllowedTarget("planet", EntityTemplates.RockyPlanet, null, 1001));
        Assert.True(MiningMath.IsAllowedTarget("planet", EntityTemplates.GasPlanet, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("planet", EntityTemplates.Star, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("planet", EntityTemplates.Base, null, 1001));

        // Неизвестный фильтр трактуется как any.
        Assert.True(MiningMath.IsAllowedTarget("moon", EntityTemplates.Base, null, 1001));
        Assert.True(MiningMath.IsAllowedTarget("moon", EntityTemplates.Star, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("moon", EntityTemplates.PlayerShip, null, 1001));
        Assert.False(MiningMath.IsAllowedTarget("moon", EntityTemplates.Base, 1002, 1001));
    }
}
