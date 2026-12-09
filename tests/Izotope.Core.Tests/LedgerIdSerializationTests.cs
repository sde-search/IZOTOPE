using System.Text.Json;
using Izotope.Core.Constants;

namespace Izotope.Core.Tests;

/// <summary>
/// LedgerId пишется строкой, но читается и из числа: файлы свойств правят руками,
/// и `"substances": [101]` не должен ронять старт сервера.
/// </summary>
public sealed class LedgerIdSerializationTests
{
    private sealed class Holder
    {
        public List<LedgerId> Substances { get; set; } = [];
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static List<LedgerId> ReadSubstances(string json) =>
        JsonSerializer.Deserialize<Holder>(json, Json)!.Substances;

    [Fact]
    public void Number_token_reads_as_ledger_id()
    {
        var result = ReadSubstances("""{"substances":[101]}""");

        Assert.Equal(new[] { new LedgerId(101) }, result);
    }

    [Fact]
    public void String_token_reads_as_ledger_id()
    {
        var result = ReadSubstances("""{"substances":["101"]}""");

        Assert.Equal(new[] { new LedgerId(101) }, result);
    }

    [Fact]
    public void Number_and_string_read_identically()
    {
        var numbers = ReadSubstances("""{"substances":[101,5]}""");
        var strings = ReadSubstances("""{"substances":["101","5"]}""");

        Assert.Equal(numbers, strings);
    }

    [Fact]
    public void Write_stays_strings()
    {
        var json = JsonSerializer.Serialize(new Holder { Substances = [new LedgerId(101)] }, Json);

        Assert.Equal("""{"substances":["101"]}""", json);
    }
}
