using System.Text.Json;

namespace Akuma.Core.Bridge;

/// <summary>
/// Routes JSON requests from the UI to registered C# handlers.
/// Request:  {"id":1,"method":"x","params":{...}}
/// Response: {"id":1,"ok":true,"result":...} | {"id":1,"ok":false,"error":"..."}
/// Event:    {"event":"name","data":{...}}
/// </summary>
public sealed class BridgeRouter
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, Func<JsonElement?, Task<object?>>> _handlers = new();

    public void Register<TResult>(string method, Func<Task<TResult>> handler) =>
        _handlers[method] = async _ => await handler();

    public void Register<TParams, TResult>(string method, Func<TParams, Task<TResult>> handler) =>
        _handlers[method] = async p =>
        {
            var args = p is { } el ? el.Deserialize<TParams>(Json) : default;
            if (args is null) throw new ArgumentException($"Нет параметров для {method}");
            return await handler(args);
        };

    public async Task<string> HandleAsync(string requestJson)
    {
        int id = 0;
        try
        {
            using var doc = JsonDocument.Parse(requestJson);
            var root = doc.RootElement;
            id = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt32() : 0;
            var method = root.GetProperty("method").GetString() ?? "";
            JsonElement? args = root.TryGetProperty("params", out var p) && p.ValueKind != JsonValueKind.Null ? p.Clone() : null;

            if (!_handlers.TryGetValue(method, out var handler))
                return Error(id, $"Неизвестный метод: {method}");

            var result = await handler(args);
            return JsonSerializer.Serialize(new { id, ok = true, result }, Json);
        }
        catch (Exception ex)
        {
            return Error(id, ex.Message);
        }
    }

    public static string Event(string name, object? data) =>
        JsonSerializer.Serialize(new { @event = name, data }, Json);

    private static string Error(int id, string message) =>
        JsonSerializer.Serialize(new { id, ok = false, error = message }, Json);
}
