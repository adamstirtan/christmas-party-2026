using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Circuit.Api;

public sealed class Endpoints(Game game, ILogger<Endpoints> log)
{
    [Function("Players")]
    public Task<IActionResult> Players([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "players")] HttpRequest request) =>
        Run(request, async ct => await game.Join(await Body(request, ct), ct));

    [Function("PublicRead")]
    public Task<IActionResult> PublicRead([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "{resource:regex(^(stations|leaderboard|display|questions|launch-high-scores|cookie-high-scores|ornament-high-scores|rooftop-high-scores|nes-high-scores|guestbook)$)}")] HttpRequest request, string resource) =>
        Run(request, ct => resource switch
        {
            "stations" => game.Stations(ct),
            "leaderboard" => game.Leaderboard(ct),
            "display" => game.Display(ct),
            "launch-high-scores" => game.LaunchHighScores(ct),
            "cookie-high-scores" => game.CookieHighScores(ct),
            "ornament-high-scores" => game.OrnamentHighScores(ct),
            "rooftop-high-scores" => game.RooftopHighScores(ct),
            "nes-high-scores" => game.NesHighScores(ct),
            "guestbook" => game.Guestbook(ct),
            _ => game.Questions(Player(request), ct),
        });

    [Function("Submissions")]
    public Task<IActionResult> Submissions([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "{resource:regex(^(attempts|photos|guestbook)$)}")] HttpRequest request, string resource) =>
        Run(request, async ct =>
        {
            var body = await Body(request, ct);
            if (resource == "guestbook") return await game.SignGuestbook(body, ct);
            var key = Player(request);
            return resource == "attempts" ? await game.Attempt(key, body, ct) : await game.Photo(key, body, ct);
        });

    [Function("TriviaSubmit")]
    public Task<IActionResult> Trivia([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "trivia/submit")] HttpRequest request) =>
        Run(request, async ct => await game.Trivia(Player(request), await Body(request, ct), ct));

    [Function("GuestbookImage")]
    public Task<IActionResult> GuestbookImage([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "guestbook/{id}/image")] HttpRequest request, string id) =>
        Run(request, async ct => new FileContentResult(await game.GuestbookImage(id, ct), "image/jpeg"));

    [Function("PhotoImage")]
    public Task<IActionResult> PhotoImage([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "photos/{id}/image")] HttpRequest request, string id) =>
        Run(request, async ct => new FileContentResult(await game.Image(id, Pin(request), ct), "image/jpeg"));

    [Function("ManageRead")]
    public Task<IActionResult> AdminRead([HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "manage/{resource:regex(^(photos|players|hidden-codes)$)}")] HttpRequest request, string resource) =>
        Run(request, ct => resource switch
        {
            "photos" => game.AdminPhotos(ct),
            "players" => game.AdminPlayers(ct),
            _ => game.HiddenCodes(ct),
        }, admin: true);

    [Function("PhotoModeration")]
    public Task<IActionResult> Moderate([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/photos/{id}/{decision:regex(^(approve|reject)$)}")] HttpRequest request, string id, string decision) =>
        Run(request, ct => game.Moderate(id, decision == "approve", ct), admin: true);

    [Function("StationToggle")]
    public Task<IActionResult> Toggle([HttpTrigger(AuthorizationLevel.Anonymous, "patch", Route = "manage/stations/{slug}")] HttpRequest request, string slug) =>
        Run(request, async ct => await game.Toggle(slug, await Body(request, ct), ct), admin: true);

    [Function("ManageWrite")]
    public Task<IActionResult> AdminWrite([HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "manage/{resource:regex(^(reset|points)$)}")] HttpRequest request, string resource) =>
        Run(request, async ct =>
        {
            var body = await Body(request, ct);
            return resource == "reset" ? await game.Reset(body, ct) : await game.ManualPoints(body, ct);
        }, admin: true);

    async Task<IActionResult> Run(HttpRequest request, Func<CancellationToken, Task<object>> work, bool admin = false)
    {
        var ct = request.HttpContext.RequestAborted;
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        try
        {
            if (admin) game.Admin(Pin(request));
            await game.Gate.WaitAsync(ct);
            try
            {
                var result = await work(ct);
                return result is IActionResult response ? response : new OkObjectResult(result);
            }
            finally { game.Gate.Release(); }
        }
        catch (ApiError ex)
        {
            log.LogWarning("Circuit request {Path} returned {Status}: {Message}", request.Path, ex.Status, ex.Message);
            return new ObjectResult(new { error = ex.Message }) { StatusCode = ex.Status };
        }
    }

    static string Pin(HttpRequest request) => request.Headers["X-Admin-Pin"].ToString();

    static string Player(HttpRequest request)
    {
        var key = request.Headers["X-Player-Key"].ToString();
        return key.Length == 48 && key.All(Uri.IsHexDigit) ? key : throw new ApiError(401, "Join before playing.");
    }

    static async Task<JsonObject> Body(HttpRequest request, CancellationToken ct)
    {
        const int limit = 105_000;
        if (request.ContentLength > limit) throw new ApiError(413, "Submission is too large.");
        var buffer = new byte[limit + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, false, ct);
        if (length > limit) throw new ApiError(413, "Submission is too large.");
        try { return JsonNode.Parse(buffer.AsSpan(0, length)) as JsonObject ?? throw new ApiError(400, "Expected a JSON object."); }
        catch (JsonException) { throw new ApiError(400, "Invalid JSON submission."); }
    }
}
