using System.Text.Json;
using Izotope.Core.Blueprints;
using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Server.Features.Mechanics.Construction;
using Izotope.Server.Features.Properties.Mechanics;

namespace Izotope.Server.Tests;

public class RandomParameterTests
{
    [Fact]
    public void Number_parameter_accepts_number_or_random_spec()
    {
        var schema = new[]
        {
            new MechanicParameter { Name = "rate", Title = "Скорость", Kind = MechanicParameterKind.Number },
        };
        var random = """{"rule":"range","min":"10","max":"20","step":"2"}""";

        Assert.Empty(PropertyRules.ValidateParameters(new Dictionary<string, string> { ["rate"] = "15" }, schema));
        Assert.Empty(PropertyRules.ValidateParameters(new Dictionary<string, string> { ["rate"] = random }, schema));
        Assert.NotEmpty(PropertyRules.ValidateParameters(
            new Dictionary<string, string> { ["rate"] = """{"rule":"range","min":"20","max":"10"}""" }, schema));
    }

    [Fact]
    public void Random_parameter_resolves_deterministically_by_seed()
    {
        var spec = new RandomSpec
        {
            Rule = "range",
            Min = new UInt128(0, 10),
            Max = new UInt128(0, 20),
            Step = new UInt128(0, 2),
        };
        var value = JsonSerializer.Serialize(spec, new JsonSerializerOptions
        {
            Converters = { new RandomSpecJsonConverter() },
        });

        Assert.True(RandomParameter.TryParse(value, out _));
        var first = RandomParameter.ResolveNumber(value, Randomizer.Default, 7);
        var again = RandomParameter.ResolveNumber(value, Randomizer.Default, 7);
        Assert.Equal(first, again);
        Assert.InRange(first, 10, 20);
    }

    [Fact]
    public void Speed_and_construction_settings_resolve_random_parameters()
    {
        var random = """{"rule":"range","min":"10","max":"20","step":"5"}""";
        var speed = SpeedSettings.From(
            new Dictionary<string, string> { ["base"] = random },
            Randomizer.Default,
            3);
        Assert.InRange(speed.Base, 10, 20);

        var construction = ConstructionSettings.From(
            new Dictionary<string, string> { ["rate"] = random },
            Randomizer.Default,
            3);
        Assert.InRange(construction.Rate, 10, 20);
    }

    [Fact]
    public void Speed_calculator_accepts_random_parameter_and_seed()
    {
        var request = new SpeedCalcRequest
        {
            Params = new Dictionary<string, string>
            {
                ["base"] = """{"rule":"range","min":"10","max":"20","step":"5"}""",
            },
            UsefulMass = JsonSerializer.SerializeToElement("1000"),
            Mass = JsonSerializer.SerializeToElement("1000"),
            TotalMass = JsonSerializer.SerializeToElement("1000"),
            CargoMass = JsonSerializer.SerializeToElement("0"),
            Seed = 5,
        };

        Assert.True(SpeedCalcEndpoint.TryCompute(request, out var speed, out var error));
        Assert.Null(error);
        Assert.InRange(speed, 10, 20);
    }
}
