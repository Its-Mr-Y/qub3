// Directly compile the lead's unmodified Unity AccountApi.cs; all responses are synthetic.
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Qub3.Native;

internal sealed class Stub : HttpMessageHandler
{
    public string Json = "{}";
    public HttpStatusCode Code = HttpStatusCode.OK;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken token
    ) => Task.FromResult(new HttpResponseMessage(Code) { Content = new StringContent(Json) });
}

internal static class Check
{
    static void Assert(bool ok, string message)
    {
        if (!ok)
            throw new Exception(message);
    }

    static async Task Refuses(Func<Task> action, string name)
    {
        try
        {
            await action();
        }
        catch (AccountException e)
        {
            Assert(
                e.Message == "Invalid account response." && e.StatusCode == 200,
                name + " sanitized"
            );
            return;
        }
        throw new Exception(name + ": expected AccountException, not success");
    }

    static async Task Main()
    {
        var handler = new Stub();
        using (var http = new HttpClient(handler))
        {
            var api = new AccountApi(
                http,
                new Uri("http://127.0.0.1:18080/"),
                CancellationToken.None
            );
            var cases = new[]
            {
                "not-json",
                "[]",
                "{\"ok\":true,\"account\":{\"user\":{},\"named\":true}}",
                "{\"ok\":true,\"account\":{\"user\":[],\"named\":true}}",
                "{\"ok\":true,\"account\":{\"user\":\"x\",\"named\":[]}}",
                "{\"ok\":true,\"account\":{\"user\":\"x\",\"named\":true},\"carried\":[]}",
            };
            foreach (var json in cases)
            {
                handler.Json = json;
                await Refuses(() => api.Login("synthetic", "synthetic"), json);
            }
            foreach (
                var json in new[]
                {
                    "{\"account\":{\"user\":{},\"named\":true}}",
                    "{\"account\":{\"user\":\"x\",\"named\":[]}}",
                }
            )
            {
                handler.Json = json;
                await Refuses(() => api.Me(), "me " + json);
            }
            handler.Code = HttpStatusCode.BadRequest;
            foreach (
                var json in new[]
                {
                    "{\"error\":{},\"field\":\"user\"}",
                    "{\"error\":[],\"field\":[]}",
                }
            )
            {
                handler.Json = json;
                try
                {
                    await api.Login("synthetic", "synthetic");
                }
                catch (AccountException e)
                {
                    Assert(
                        e.StatusCode == 400
                            && e.Message == "Account request refused."
                            && e.Field == null,
                        "malformed refusal sanitized"
                    );
                    continue;
                }
                throw new Exception("expected sanitized refusal: " + json);
            }
            handler.Json = "{\"error\":\"Wrong username or password.\",\"field\":\"user\"}";
            try
            {
                await api.Login("synthetic", "synthetic");
            }
            catch (AccountException e)
            {
                Assert(
                    e.StatusCode == 400
                        && e.Message == "Wrong username or password."
                        && e.Field == "user",
                    "valid refusal preserved"
                );
                Console.WriteLine(
                    "PASS synthetic malformed-account JSON is sanitized; valid refusal retained"
                );
                return;
            }
            throw new Exception("valid refusal was accepted");
        }
    }
}
