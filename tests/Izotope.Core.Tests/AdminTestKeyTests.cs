namespace Izotope.Core.Tests;

public sealed class AdminTestKeyTests
{
    [Fact]
    public void Env_file_prefers_ConnectionStrings_over_IZOTOPE_CONNECTION_STRING()
    {
        var text = """
            # comment
            IZOTOPE_CONNECTION_STRING=Host=old;Database=izotope
            ConnectionStrings__Izotope="Host=127.0.0.1;Database=izotope_test"
            IZOTOPE_ADMIN_KEY=secret
            """;
        Assert.Equal(
            "Host=127.0.0.1;Database=izotope_test",
            Izotope.Server.Features.Admin.TestEnvConnectionString.FromFileContent(text));
    }

    [Fact]
    public void Env_file_falls_back_to_IZOTOPE_CONNECTION_STRING()
    {
        var cs = Izotope.Server.Features.Admin.TestEnvConnectionString.FromFileContent(
            "IZOTOPE_CONNECTION_STRING=Host=x;Database=izotope_test\n");
        Assert.Equal("Host=x;Database=izotope_test", cs);
    }

    [Fact]
    public void Env_var_overrides_file()
    {
        var previous = Environment.GetEnvironmentVariable(
            Izotope.Server.Features.Admin.TestEnvConnectionString.EnvVar);
        var file = Path.Combine(Path.GetTempPath(), "izo-test-env-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(file, "ConnectionStrings__Izotope=from-file\n");
            Environment.SetEnvironmentVariable(
                Izotope.Server.Features.Admin.TestEnvConnectionString.EnvVar, "from-env");
            Assert.Equal(
                "from-env",
                Izotope.Server.Features.Admin.TestEnvConnectionString.Resolve(file));
        }
        finally
        {
            Environment.SetEnvironmentVariable(
                Izotope.Server.Features.Admin.TestEnvConnectionString.EnvVar, previous);
            if (File.Exists(file)) File.Delete(file);
        }
    }
}
