using System.Text.Json;
using Akuma.Core.Bridge;

namespace Akuma.Core.Tests;

public class BridgeRouterTests
{
    private sealed record EchoParams(string Text);

    private static JsonElement Parse(string json) => JsonDocument.Parse(json).RootElement;

    [Fact]
    public async Task Returns_result_for_registered_method()
    {
        var router = new BridgeRouter();
        router.Register<EchoParams, string>("echo", p => Task.FromResult(p.Text));

        var res = Parse(await router.HandleAsync("{\"id\":7,\"method\":\"echo\",\"params\":{\"text\":\"ok\"}}"));

        Assert.Equal(7, res.GetProperty("id").GetInt32());
        Assert.True(res.GetProperty("ok").GetBoolean());
        Assert.Equal("ok", res.GetProperty("result").GetString());
    }

    [Fact]
    public async Task Parameterless_method_returns_result()
    {
        var router = new BridgeRouter();
        router.Register("ping", () => Task.FromResult(42));

        var res = Parse(await router.HandleAsync("{\"id\":1,\"method\":\"ping\"}"));

        Assert.True(res.GetProperty("ok").GetBoolean());
        Assert.Equal(42, res.GetProperty("result").GetInt32());
    }

    [Fact]
    public async Task Unknown_method_returns_error()
    {
        var router = new BridgeRouter();

        var res = Parse(await router.HandleAsync("{\"id\":3,\"method\":\"nope\"}"));

        Assert.Equal(3, res.GetProperty("id").GetInt32());
        Assert.False(res.GetProperty("ok").GetBoolean());
        Assert.Equal("Неизвестный метод: nope", res.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Handler_exception_returns_error_message()
    {
        var router = new BridgeRouter();
        router.Register<int>("boom", () => throw new InvalidOperationException("сломалось"));

        var res = Parse(await router.HandleAsync("{\"id\":4,\"method\":\"boom\"}"));

        Assert.False(res.GetProperty("ok").GetBoolean());
        Assert.Equal("сломалось", res.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Malformed_json_returns_error_with_id_0()
    {
        var router = new BridgeRouter();

        var res = Parse(await router.HandleAsync("{bad"));

        Assert.Equal(0, res.GetProperty("id").GetInt32());
        Assert.False(res.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public void Event_serializes_camelCase()
    {
        Assert.Equal("{\"event\":\"t\",\"data\":{\"cpuLoadPct\":5}}", BridgeRouter.Event("t", new { CpuLoadPct = 5 }));
    }
}
