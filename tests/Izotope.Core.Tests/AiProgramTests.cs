using Izotope.Core.Constants;
using Izotope.Core.Mechanics;
using Izotope.Core.Mechanics.Ai;

namespace Izotope.Core.Tests;

public class AiProgramTests
{
    [Fact]
    public void Validate_rejects_null_and_empty_program()
    {
        Assert.Contains(AiProgramRules.Validate(null), error => error.Contains("не задана", StringComparison.Ordinal));

        var empty = new AiProgram { Name = "Пустая", Steps = [] };
        Assert.Contains(AiProgramRules.Validate(empty), error => error.Contains("от 1 до 20", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_accepts_valid_program_with_all_step_types()
    {
        var program = new AiProgram
        {
            Name = "Буровой бот",
            Repeat = true,
            Steps =
            [
                new AiStep { Type = "fly_to", Glyph = "⟨g-target⟩" },
                new AiStep { Type = "mine", Property = "  Mining.T1 " },
                new AiStep { Type = "wait", Hours = 720 },
            ],
        };

        Assert.Empty(AiProgramRules.Validate(program));
    }

    [Fact]
    public void Validate_checks_step_limits_name_and_types()
    {
        var tooMany = new AiProgram
        {
            Name = new string('а', 81),
            Steps = Enumerable.Range(0, 21)
                .Select(_ => new AiStep { Type = "fly_to", Glyph = "⟨g⟩" })
                .ToList(),
        };
        var errors = AiProgramRules.Validate(tooMany);
        Assert.Contains(errors, error => error.Contains("80", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.Contains("от 1 до 20", StringComparison.Ordinal));

        var badSteps = new AiProgram
        {
            Name = "Ошибки",
            Steps =
            [
                new AiStep { Type = "explode" },
                new AiStep { Type = "fly_to", Glyph = "" },
                new AiStep { Type = "wait", Hours = 0 },
                new AiStep { Type = "wait", Hours = 721 },
                new AiStep { Type = "mine", Property = "speed" },
                new AiStep { Type = "mine", Property = "mining." },
                new AiStep { Type = "mine", Property = "mining.Плохо" },
            ],
        };
        var stepErrors = AiProgramRules.Validate(badSteps);
        Assert.Contains(stepErrors, error => error.Contains("неизвестный тип", StringComparison.Ordinal));
        Assert.Equal(2, stepErrors.Count(error => error.Contains("часы", StringComparison.Ordinal)));
        Assert.Contains(stepErrors, error => error.Contains("начинаться с mining.", StringComparison.Ordinal));
        Assert.Contains(stepErrors, error => error.Contains("ключом из", StringComparison.Ordinal));
        Assert.Contains(stepErrors, error => error.Contains("нужен глиф", StringComparison.Ordinal));
    }

    [Fact]
    public void Wait_hours_boundaries_are_inclusive()
    {
        var min = new AiProgram { Steps = [new AiStep { Type = "wait", Hours = 1 }] };
        var max = new AiProgram { Steps = [new AiStep { Type = "wait", Hours = 720 }] };

        Assert.Empty(AiProgramRules.Validate(min));
        Assert.Empty(AiProgramRules.Validate(max));
    }

    [Fact]
    public void Normalize_trims_name_and_lowercases_type_and_property()
    {
        var program = new AiProgram
        {
            Name = "  Бот  ",
            Steps =
            [
                new AiStep { Type = " FLY_TO ", Glyph = " ⟨g⟩ " },
                new AiStep { Type = " Mine ", Property = " MINING.T3 " },
            ],
        };

        var normalized = AiProgramRules.Normalize(program)!;

        Assert.Equal("Бот", normalized.Name);
        Assert.Equal("fly_to", normalized.Steps[0].Type);
        Assert.Equal("⟨g⟩", normalized.Steps[0].Glyph);
        Assert.Equal("mine", normalized.Steps[1].Type);
        Assert.Equal("mining.t3", normalized.Steps[1].Property);
    }

    [Fact]
    public void Parse_and_serialize_round_trip_camel_case()
    {
        var json = """
            {"name":" Бот ","repeat":true,"steps":[
              {"type":"fly_to","glyph":"⟨g1⟩","hours":0,"property":""},
              {"type":"mine","glyph":"","hours":0,"property":" MINING.T2 "},
              {"type":"wait","glyph":"","hours":12,"property":""}
            ]}
            """;

        var parsed = AiProgramRules.Parse(json);
        Assert.NotNull(parsed);
        Assert.Equal("Бот", parsed!.Name);
        Assert.True(parsed.Repeat);
        Assert.Equal(3, parsed.Steps.Count);
        Assert.Equal("mining.t2", parsed.Steps[1].Property);
        Assert.Equal("⟨g1⟩", parsed.Steps[0].Glyph);

        var serialized = AiProgramRules.Serialize(parsed);
        Assert.Contains("\"name\":\"Бот\"", serialized, StringComparison.Ordinal);
        Assert.Contains("\"repeat\":true", serialized, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"fly_to\"", serialized, StringComparison.Ordinal);
        Assert.Contains("\"glyph\":\"⟨g1⟩\"", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"x\":", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"y\":", serialized, StringComparison.Ordinal);
        Assert.Contains("\"hours\":12", serialized, StringComparison.Ordinal);
        Assert.Equal(parsed.Steps[2].Hours, AiProgramRules.Parse(serialized)!.Steps[2].Hours);
    }

    [Fact]
    public void Legacy_fly_to_xy_is_migrated_to_glyph_when_delegate_given()
    {
        var json = """
            {"name":"Старая","steps":[{"type":"fly_to","x":10,"y":-20}]}
            """;

        var without = AiProgramRules.Parse(json);
        Assert.NotNull(without);
        Assert.Equal("", without!.Steps[0].Glyph);

        var migrated = AiProgramRules.Parse(json, (x, y) => $"⟨{x},{y}⟩");
        Assert.NotNull(migrated);
        Assert.Equal("⟨10,-20⟩", migrated!.Steps[0].Glyph);

        var serialized = AiProgramRules.Serialize(migrated);
        Assert.DoesNotContain("\"x\":", serialized, StringComparison.Ordinal);
        Assert.DoesNotContain("\"y\":", serialized, StringComparison.Ordinal);
        Assert.Contains("\"glyph\":\"⟨10,-20⟩\"", serialized, StringComparison.Ordinal);
    }

    [Fact]
    public void State_json_migrates_legacy_fly_to_xy_with_delegate()
    {
        var json = """
            {"program":{"name":"Старая","steps":[{"type":"fly_to","x":7,"y":8}]},"enabled":true}
            """;

        var state = AiStateJson.Parse(json, (x, y) => $"⟨{x}:{y}⟩");

        Assert.NotNull(state.Program);
        Assert.True(state.Enabled);
        Assert.Equal("⟨7:8⟩", state.Program!.Steps[0].Glyph);
    }

    [Fact]
    public void Parse_returns_null_for_null_empty_and_broken_json()
    {
        Assert.Null(AiProgramRules.Parse(null));
        Assert.Null(AiProgramRules.Parse(""));
        Assert.Null(AiProgramRules.Parse("not json"));
        Assert.Null(AiProgramRules.Parse("{\"steps\":123}"));
    }

    [Fact]
    public void State_json_parse_is_tolerant_and_round_trips()
    {
        var empty = AiStateJson.Parse(AiStateJson.Empty);
        Assert.Null(empty.Program);
        Assert.False(empty.Enabled);
        Assert.Equal(0, empty.StepIndex);
        Assert.Equal("idle", empty.Status);
        Assert.Equal("", empty.Message);

        var legacy = AiStateJson.Parse("{}");
        Assert.Equal("idle", legacy.Status);
        Assert.Null(legacy.Program);

        var broken = AiStateJson.Parse("not json");
        Assert.Equal("idle", broken.Status);

        var state = new AiState
        {
            Program = new AiProgram
            {
                Name = "Бот",
                Repeat = true,
                Steps = [new AiStep { Type = "mine", Property = "mining.t1" }],
            },
            Enabled = true,
            StepIndex = 3,
            WaitTurns = 2,
            Status = "mining",
            Message = "Добыча: mining.t1",
            LastTickTurn = 42,
            LastPositionGlyph = "⟨g-pos⟩",
            StuckTicks = 1,
        };

        var json = AiStateJson.Serialize(state);
        Assert.Contains("\"program\":{", json, StringComparison.Ordinal);
        Assert.Contains("\"lastTickTurn\":42", json, StringComparison.Ordinal);

        var parsed = AiStateJson.Parse(json);
        Assert.NotNull(parsed.Program);
        Assert.Equal("Бот", parsed.Program!.Name);
        Assert.True(parsed.Enabled);
        Assert.Equal(3, parsed.StepIndex);
        Assert.Equal(2, parsed.WaitTurns);
        Assert.Equal("mining", parsed.Status);
        Assert.Equal(42, parsed.LastTickTurn);
        Assert.Equal("⟨g-pos⟩", parsed.LastPositionGlyph);
        Assert.Equal(1, parsed.StuckTicks);
        Assert.Equal("mining.t1", parsed.Program.Steps[0].Property);
    }

    [Fact]
    public void Legacy_state_with_lastX_lastY_parses_without_throwing()
    {
        var legacy = AiStateJson.Parse(
            "{\"program\":null,\"enabled\":true,\"lastTickTurn\":5,\"lastX\":-10,\"lastY\":20}");

        Assert.True(legacy.Enabled);
        Assert.Equal(5, legacy.LastTickTurn);
        Assert.Equal("", legacy.LastPositionGlyph);
    }

    [Fact]
    public void Set_course_effect_has_default_speed()
    {
        var effect = new SetCourseEffect(new EntityId(10), 100, 200);

        Assert.Equal(new EntityId(10), effect.Entity);
        Assert.Equal(100, effect.TargetX);
        Assert.Equal(200, effect.TargetY);
        Assert.Equal(42, effect.Speed);
        Assert.IsAssignableFrom<MechanicEffect>(effect);
    }
}
