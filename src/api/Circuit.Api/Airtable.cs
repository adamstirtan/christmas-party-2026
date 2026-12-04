using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Circuit.Api;

public sealed record Row(string Id, JsonObject Fields)
{
    public string Text(string key) => Fields[key]?.GetValue<string>() ?? "";
    public int Number(string key) => Fields[key]?.GetValue<int>() ?? 0;
    public bool Flag(string key) => Fields[key]?.GetValue<bool>() ?? false;
}

sealed class ApiError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

public sealed class Airtable(IHttpClientFactory factory, IConfiguration settings, ILogger<Airtable> log)
{
    static readonly JsonSerializerOptions WriteJson = new();
    readonly HttpClient http = factory.CreateClient("airtable");
    readonly SemaphoreSlim gate = new(1);
    readonly Dictionary<string, (DateTimeOffset Expires, List<Row> Rows)> cache = [];
    DateTimeOffset nextRequest;

    string Required(string key) => settings[key] is { Length: > 0 } value ? value
        : throw new ApiError(503, $"The host must configure {key}.");

    public async Task<List<Row>> List(string table, CancellationToken ct)
    {
        if (cache.TryGetValue(table, out var entry) && entry.Expires > DateTimeOffset.UtcNow) return entry.Rows;
        List<Row> rows = [];
        string? offset = null;
        do
        {
            var page = await Send(HttpMethod.Get, table, "?pageSize=100" + (offset is null ? "" : "&offset=" + Uri.EscapeDataString(offset)), null, ct);
            rows.AddRange(page["records"]!.AsArray().Select(x => Record(x!)));
            offset = page["offset"]?.GetValue<string>();
        } while (offset is not null);
        cache[table] = (DateTimeOffset.UtcNow.AddSeconds(15), rows);
        return rows;
    }

    public async Task<Row> Create(string table, object fields, CancellationToken ct)
    {
        cache.Remove(table);
        return Record(await Send(HttpMethod.Post, table, "", new { fields }, ct));
    }

    public async Task<Row> Update(string table, string id, object fields, CancellationToken ct)
    {
        cache.Remove(table);
        return Record(await Send(HttpMethod.Patch, table, "/" + Uri.EscapeDataString(id), new { fields }, ct));
    }

    public async Task UpsertAttempt(object fields, CancellationToken ct)
    {
        cache.Remove("Attempts");
        await Send(HttpMethod.Patch, "Attempts", "", new
        {
            performUpsert = new { fieldsToMergeOn = new[] { "PlayerKey", "StationSlug" } },
            records = new[] { new { fields } },
        }, ct);
    }

    public async Task Clear(string table, CancellationToken ct)
    {
        var rows = await List(table, ct);
        cache.Remove(table);
        foreach (var batch in rows.Chunk(10))
            await Send(HttpMethod.Delete, table, "?" + string.Join('&', batch.Select(row => "records%5B%5D=" + Uri.EscapeDataString(row.Id))), null, ct);
    }

    public void Invalidate(params string[] tables)
    {
        foreach (var table in tables) cache.Remove(table);
    }

    static Row Record(JsonNode value) => new(value["id"]!.GetValue<string>(), value["fields"]!.AsObject());

    async Task<JsonObject> Send(HttpMethod method, string table, string suffix, object? body, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var delay = nextRequest - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.FromSeconds(1)) throw new ApiError(503, "Airtable is throttling requests. Try again in 30 seconds.");
            if (delay > TimeSpan.Zero) await Task.Delay(delay, ct);
            nextRequest = DateTimeOffset.UtcNow.AddMilliseconds(230);
            var name = settings[$"AIRTABLE_{table.ToUpperInvariant()}_TABLE"] ?? table;
            using var request = new HttpRequestMessage(method,
                $"https://api.airtable.com/v0/{Uri.EscapeDataString(Required("AIRTABLE_BASE_ID"))}/{Uri.EscapeDataString(name)}{suffix}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Required("AIRTABLE_API_KEY"));
            if (body is not null) request.Content = JsonContent.Create(body, options: WriteJson);
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                nextRequest = DateTimeOffset.UtcNow.AddSeconds(30);
                throw new ApiError(503, "Airtable is throttling requests. Try again in 30 seconds.");
            }
            if (!response.IsSuccessStatusCode)
            {
                log.LogError("Airtable {Method} on {Table} returned {Status}.", method, table, response.StatusCode);
                throw new ApiError(502, $"Airtable could not complete the {table} operation. Check the base schema and permissions.");
            }
            return await response.Content.ReadFromJsonAsync<JsonObject>(ct)
                ?? throw new ApiError(502, "Airtable returned an empty response.");
        }
        catch (HttpRequestException ex)
        {
            log.LogError("Airtable request failed: {ErrorType}.", ex.HttpRequestError);
            throw new ApiError(503, "Airtable is unavailable. Try again shortly.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ApiError(503, "Airtable did not respond in time. Refresh before retrying a write.");
        }
        finally { gate.Release(); }
    }
}
