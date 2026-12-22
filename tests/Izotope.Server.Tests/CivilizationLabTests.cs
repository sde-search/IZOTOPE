using System.Net;
using System.Text;
using System.Text.Json;
using Izotope.Core.Civilizations;
using Izotope.Server.Features.Civilizations;
using Izotope.Server.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Izotope.Server.Tests;

// Issue #114: тесты правил, файлового хранилища и HTTP-API лаборатории цивилизаций.
public sealed class CivilizationLabTests
{
    private static CivilizationDefinition Valid(string id = "") => new()
    {
        Id = id,
        Name = "Альфа",
        Kind = CivilizationDefinitionRules.KindSpace,
        Description = "Описание",
        SystemPrompt = "Системный промт",
        DevComment = "Заметка",
        Enabled = true,
        Greeting = "Привет",
        Attitude = CivilizationDefinitionRules.AttitudeNeutral,
        Tags = ["торговля", "наука"],
    };

    [Fact]
    public void Normalize_trims_fields_and_dedupes_tags_case_insensitively()
    {
        var source = new CivilizationDefinition
        {
            Id = " civ_n_abc12345 ",
            Name = "  Альфа  ",
            Kind = " planet ",
            Description = " d ",
            SystemPrompt = " p ",
            DevComment = " c ",
            Enabled = false,
            Greeting = " g ",
            Attitude = " friendly ",
            Tags = [" торговля ", "", "Наука", "наука", "торговля"],
            UpdatedAt = " t ",
        };

        var normalized = CivilizationDefinitionRules.Normalize(source);

        Assert.Equal("civ_n_abc12345", normalized.Id);
        Assert.Equal("Альфа", normalized.Name);
        Assert.Equal("planet", normalized.Kind);
        Assert.Equal("d", normalized.Description);
        Assert.Equal("p", normalized.SystemPrompt);
        Assert.Equal("c", normalized.DevComment);
        Assert.False(normalized.Enabled);
        Assert.Equal("g", normalized.Greeting);
        Assert.Equal("friendly", normalized.Attitude);
        Assert.Equal(new[] { "торговля", "Наука" }, normalized.Tags);
        Assert.Equal("t", normalized.UpdatedAt);
    }

    [Fact]
    public void Validate_accepts_valid_definitions_with_and_without_id()
    {
        Assert.Empty(CivilizationDefinitionRules.Validate(Valid()));
        Assert.Empty(CivilizationDefinitionRules.Validate(Valid("civ_n_a1b2c3d4")));
        Assert.True(CivilizationDefinitionRules.IsValidId("civ_n_a1b2c3d4"));
        Assert.False(CivilizationDefinitionRules.IsValidId(""));
        Assert.False(CivilizationDefinitionRules.IsValidId("civ_n_"));
        Assert.False(CivilizationDefinitionRules.IsValidId("civ_n_ABC"));
        Assert.False(CivilizationDefinitionRules.IsValidId("civ_n_" + new string('a', 40)));
        Assert.False(CivilizationDefinitionRules.IsValidId("bp_lab_1"));
    }

    [Fact]
    public void Validate_reports_field_errors()
    {
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), name: "   ")));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), name: new string('a', 81))));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), name: "A\nB")));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), kind: "ship")));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), description: new string('d', 2001))));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), systemPrompt: new string('p', 4001))));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), devComment: new string('c', 2001))));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), greeting: new string('g', 281))));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), greeting: "A\rB")));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), attitude: "angry")));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), tags: Enumerable.Range(0, 11).Select(i => "t" + i).ToList())));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), tags: [new string('t', 33)])));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Copy(Valid(), tags: ["a\nb"])));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Valid("bad_id")));
        Assert.NotEmpty(CivilizationDefinitionRules.Validate(Valid("civ_n_" + new string('a', 35))));
    }

    private static CivilizationDefinition Copy(
        CivilizationDefinition source,
        string? id = null,
        string? name = null,
        string? kind = null,
        string? description = null,
        string? systemPrompt = null,
        string? devComment = null,
        string? greeting = null,
        string? attitude = null,
        IReadOnlyList<string>? tags = null) => new()
    {
        Id = id ?? source.Id,
        Name = name ?? source.Name,
        Kind = kind ?? source.Kind,
        Description = description ?? source.Description,
        SystemPrompt = systemPrompt ?? source.SystemPrompt,
        DevComment = devComment ?? source.DevComment,
        Enabled = source.Enabled,
        Greeting = greeting ?? source.Greeting,
        Attitude = attitude ?? source.Attitude,
        Tags = tags ?? source.Tags,
        UpdatedAt = source.UpdatedAt,
    };

    [Fact]
    public void FileStore_crud_refresh_and_bad_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "izo-civ-store-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "civilizations.json");
        try
        {
            var store = new CivilizationLabFileStore(path);
            Assert.Empty(store.List());
            Assert.Null(store.Find("civ_n_1"));

            var first = Valid("civ_n_aaaaaaaa");
            store.Add(first);
            Assert.Single(store.List());
            Assert.Equal("Альфа", store.Find("civ_n_aaaaaaaa")?.Name);
            Assert.True(store.NameTaken("  альфа  "));
            Assert.False(store.NameTaken("альфа", excludeId: "civ_n_aaaaaaaa"));
            Assert.False(store.NameTaken("Бета"));
            Assert.False(store.NameTaken("   "));
            Assert.True(File.Exists(path));
            Assert.Contains("civ_n_aaaaaaaa", File.ReadAllText(path));

            Assert.Throws<InvalidOperationException>(() => store.Add(Valid("civ_n_aaaaaaaa")));
            Assert.Throws<InvalidOperationException>(() => store.Add(Valid("")));

            var renamed = Copy(Valid("civ_n_aaaaaaaa"), name: "Бета");
            Assert.NotNull(store.Update(renamed));
            Assert.Null(store.Update(Valid("civ_n_missing")));
            Assert.Equal("Бета", new CivilizationLabFileStore(path).Find("civ_n_aaaaaaaa")?.Name);

            Assert.True(store.Delete("civ_n_aaaaaaaa"));
            Assert.False(store.Delete("civ_n_aaaaaaaa"));
            Assert.Empty(new CivilizationLabFileStore(path).List());

            // Битый файл читается как пустой каталог и не роняет хранилище.
            File.WriteAllText(path, "{not valid json");
            var broken = new CivilizationLabFileStore(path);
            Assert.Empty(broken.List());
            broken.Add(Valid("civ_n_bbbbbbbb"));
            Assert.Single(broken.List());

            // Внешнее изменение файла подхватывается по метке/размеру.
            File.WriteAllText(path, JsonSerializer.Serialize(new[]
            {
                new CivilizationDefinition { Id = "civ_n_cccccccc", Name = "Гамма", Kind = "planet" },
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            var refreshed = broken.List();
            Assert.Single(refreshed);
            Assert.Equal("Гамма", refreshed[0].Name);
            Assert.Equal("planet", refreshed[0].Kind);
        }
        finally
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task Http_crud_flow_persists_file_and_validates_requests()
    {
        await RunWithApp(async (client, path) =>
        {
            var empty = await client.GetAsync("/api/dev/civilizations");
            Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
            using (var doc = JsonDocument.Parse(await empty.Content.ReadAsStringAsync()))
                Assert.Equal(0, doc.RootElement.GetProperty("civilizations").GetArrayLength());

            var noKey = await client.PostAsync("/api/dev/civilizations",
                new StringContent("{\"name\":\"Альфа\"}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
            Assert.Contains("Idempotency-Key", await noKey.Content.ReadAsStringAsync());

            var createBody = """
                {
                  "name": "  Альфа  ",
                  "kind": "planet",
                  "description": "Описание\nв две строки",
                  "systemPrompt": "Ты — голос планеты.\nОтвечай кратко.",
                  "devComment": "Только для разработчиков",
                  "enabled": true,
                  "greeting": "Привет, странник",
                  "attitude": "friendly",
                  "tags": ["торговля", " наука ", "Торговля"]
                }
                """;
            var created = await Send(client, HttpMethod.Post, "/api/dev/civilizations", createBody, "key-1");
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
            var createdJson = await created.Content.ReadAsStringAsync();
            using var createdDoc = JsonDocument.Parse(createdJson);
            var root = createdDoc.RootElement;
            var id = root.GetProperty("id").GetString()!;
            Assert.StartsWith("civ_n_", id);
            Assert.True(CivilizationDefinitionRules.IsValidId(id));
            Assert.Equal("Альфа", root.GetProperty("name").GetString());
            Assert.Equal("planet", root.GetProperty("kind").GetString());
            Assert.Equal("Описание\nв две строки", root.GetProperty("description").GetString());
            Assert.Equal("Ты — голос планеты.\nОтвечай кратко.", root.GetProperty("systemPrompt").GetString());
            Assert.Equal("Только для разработчиков", root.GetProperty("devComment").GetString());
            Assert.True(root.GetProperty("enabled").GetBoolean());
            Assert.Equal("Привет, странник", root.GetProperty("greeting").GetString());
            Assert.Equal("friendly", root.GetProperty("attitude").GetString());
            Assert.Equal(new[] { "торговля", "наука" }, root.GetProperty("tags").EnumerateArray().Select(x => x.GetString()).ToArray());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("updatedAt").GetString()));

            Assert.True(File.Exists(path));
            var fileText = File.ReadAllText(path);
            Assert.Contains(id, fileText);
            using (var fileDoc = JsonDocument.Parse(fileText))
            {
                var savedRow = fileDoc.RootElement.EnumerateArray().Single();
                Assert.Equal("Альфа", savedRow.GetProperty("name").GetString());
                Assert.Equal("Ты — голос планеты.\nОтвечай кратко.", savedRow.GetProperty("systemPrompt").GetString());
            }

            var list = await client.GetAsync("/api/dev/civilizations");
            Assert.Equal(HttpStatusCode.OK, list.StatusCode);
            using (var doc = JsonDocument.Parse(await list.Content.ReadAsStringAsync()))
                Assert.Equal(1, doc.RootElement.GetProperty("civilizations").GetArrayLength());

            var byId = await client.GetAsync("/api/dev/civilizations/" + id);
            Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
            Assert.Contains(id, await byId.Content.ReadAsStringAsync());

            var missing = await client.GetAsync("/api/dev/civilizations/civ_n_missing");
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Contains("Цивилизация не найдена", await missing.Content.ReadAsStringAsync());

            var duplicateName = await Send(client, HttpMethod.Post, "/api/dev/civilizations", "{\"name\":\"АЛЬФА\"}", "key-2");
            Assert.Equal(HttpStatusCode.BadRequest, duplicateName.StatusCode);
            Assert.Contains("Цивилизация с таким названием уже есть", await duplicateName.Content.ReadAsStringAsync());

            var badKind = await Send(client, HttpMethod.Post, "/api/dev/civilizations", "{\"name\":\"Бета\",\"kind\":\"ship\"}", "key-3");
            Assert.Equal(HttpStatusCode.BadRequest, badKind.StatusCode);
            Assert.Contains("errors", await badKind.Content.ReadAsStringAsync());

            var putNoKey = await client.PutAsync("/api/dev/civilizations/" + id,
                new StringContent("{\"name\":\"Бета\"}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, putNoKey.StatusCode);

            // Частичное обновление: null/отсутствующие поля сохраняются.
            var updated = await Send(client, HttpMethod.Put, "/api/dev/civilizations/" + id,
                "{\"name\":\"Бета\",\"systemPrompt\":\"Новый промт\"}", "key-4");
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
            using (var doc = JsonDocument.Parse(await updated.Content.ReadAsStringAsync()))
            {
                var r = doc.RootElement;
                Assert.Equal(id, r.GetProperty("id").GetString());
                Assert.Equal("Бета", r.GetProperty("name").GetString());
                Assert.Equal("Новый промт", r.GetProperty("systemPrompt").GetString());
                Assert.Equal("planet", r.GetProperty("kind").GetString());
                Assert.Equal("Описание\nв две строки", r.GetProperty("description").GetString());
                Assert.Equal("Только для разработчиков", r.GetProperty("devComment").GetString());
                Assert.True(r.GetProperty("enabled").GetBoolean());
                Assert.Equal("Привет, странник", r.GetProperty("greeting").GetString());
                Assert.Equal("friendly", r.GetProperty("attitude").GetString());
                Assert.Equal(2, r.GetProperty("tags").GetArrayLength());
            }

            // Пустая строка очищает поле, null — сохраняет.
            var cleared = await Send(client, HttpMethod.Put, "/api/dev/civilizations/" + id,
                "{\"greeting\":\"\"}", "key-5");
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
            using (var doc = JsonDocument.Parse(await cleared.Content.ReadAsStringAsync()))
                Assert.Equal("", doc.RootElement.GetProperty("greeting").GetString());

            var putMissing = await Send(client, HttpMethod.Put, "/api/dev/civilizations/civ_n_missing",
                "{\"name\":\"Никто\"}", "key-6");
            Assert.Equal(HttpStatusCode.NotFound, putMissing.StatusCode);

            var second = await Send(client, HttpMethod.Post, "/api/dev/civilizations",
                "{\"name\":\"Гамма\",\"kind\":\"space\"}", "key-7");
            Assert.Equal(HttpStatusCode.OK, second.StatusCode);
            using var secondDoc = JsonDocument.Parse(await second.Content.ReadAsStringAsync());
            var secondId = secondDoc.RootElement.GetProperty("id").GetString()!;
            var duplicatePut = await Send(client, HttpMethod.Put, "/api/dev/civilizations/" + secondId,
                "{\"name\":\"бета\"}", "key-8");
            Assert.Equal(HttpStatusCode.BadRequest, duplicatePut.StatusCode);
            Assert.Contains("Цивилизация с таким названием уже есть", await duplicatePut.Content.ReadAsStringAsync());

            var deleteNoKey = await client.DeleteAsync("/api/dev/civilizations/" + id);
            Assert.Equal(HttpStatusCode.BadRequest, deleteNoKey.StatusCode);
            var deleteMissing = await Send(client, HttpMethod.Delete, "/api/dev/civilizations/civ_n_missing", null, "key-9");
            Assert.Equal(HttpStatusCode.NotFound, deleteMissing.StatusCode);
            var deleted = await Send(client, HttpMethod.Delete, "/api/dev/civilizations/" + id, null, "key-10");
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
            Assert.Contains("\"deleted\":true", await deleted.Content.ReadAsStringAsync());
            var afterDelete = await client.GetAsync("/api/dev/civilizations/" + id);
            Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
            Assert.DoesNotContain(id, File.ReadAllText(path));
        });
    }

    [Fact]
    public async Task Http_returns_503_when_store_is_not_registered()
    {
        WebApplication? app = null;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(CivilizationLabEndpoint).Assembly.GetName().Name,
                EnvironmentName = "Production",
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            app = builder.Build();
            app.MapCivilizationLabEndpoints();
            await app.StartAsync();

            var address = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            var res = await client.GetAsync("/api/dev/civilizations");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, res.StatusCode);
            Assert.Contains("Файл цивилизаций не подключён", await res.Content.ReadAsStringAsync());
        }
        finally
        {
            if (app != null)
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
        }
    }

    private static async Task<HttpResponseMessage> Send(
        HttpClient client, HttpMethod method, string url, string? json, string? idempotencyKey)
    {
        using var request = new HttpRequestMessage(method, url);
        if (json != null)
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        if (!string.IsNullOrEmpty(idempotencyKey))
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
        return await client.SendAsync(request);
    }

    private static async Task RunWithApp(Func<HttpClient, string, Task> body)
    {
        var dir = Path.Combine(Path.GetTempPath(), "izo-civ-http-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "civilizations.json");
        WebApplication? app = null;
        try
        {
            var store = new CivilizationLabFileStore(path);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(CivilizationLabEndpoint).Assembly.GetName().Name,
                EnvironmentName = "Production",
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddSingleton(store);
            app = builder.Build();
            app.MapCivilizationLabEndpoints();
            await app.StartAsync();

            var address = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            await body(client, path);
        }
        finally
        {
            if (app != null)
            {
                await app.StopAsync();
                await app.DisposeAsync();
            }
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
        }
    }
}
