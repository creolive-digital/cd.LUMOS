using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Lumos.Cloud;
using Lumos.Brain;
namespace Lumos.Tests;
/// <summary>Final browser acceptance over real TLS with an isolated certificate trust root and synthetic providers.</summary>
public sealed class BrowserFinalAcceptanceTests
{
    private const string Password = "Synthetic-Day09-password!";
    private static BrowserCredentials Credentials()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lumos-day09-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        try
        {
            var (salt, hash) = BrowserCredentials.HashPassword(Password);
            File.WriteAllText(Path.Combine(dir, "browser-auth.json"), JsonSerializer.Serialize(new {version=1,saltBase64=salt,hashBase64=hash}));
            Assert.Null(BrowserCredentials.LoadFile("relative/browser-auth.json", null));
            Assert.Null(BrowserCredentials.LoadFile(Path.Combine(dir,"browser-auth.json"), dir));
            return BrowserCredentials.LoadFile(Path.Combine(dir,"browser-auth.json"), null)!;
        }
        finally { File.Delete(Path.Combine(dir,"browser-auth.json")); Directory.Delete(dir); }
    }
    /// <summary>Published WASM assets are hosted only by HTTPS; excludes credentials and verifies actual Blazor boot assets.</summary>
    [Fact]
    public async Task PublishedApplicationIsServedOverTls()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName,"Lumos.slnx"))) root=root.Parent;
        var published=Path.Combine(root!.FullName,"artifacts/day09/mobile-publish/wwwroot");
        Assert.True(File.Exists(Path.Combine(published,"index.html")),"Publish Mobile before running this acceptance test.");
        await using var host=await LocalTestHost.StartAsync(browserCredentials:Credentials(),mobileWwwRoot:published);
        using var client=host.AnonymousClient();
        using var index=await client.GetAsync("/login",host.Deadline.Token);
        Assert.Contains("_framework/blazor.webassembly",await index.Content.ReadAsStringAsync(host.Deadline.Token));
        var boot=Directory.GetFiles(Path.Combine(published,"_framework"),"blazor.webassembly*.js",SearchOption.TopDirectoryOnly).Single();
        using var wasm=await client.GetAsync("/_framework/"+Path.GetFileName(boot),host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK,wasm.StatusCode);
        Assert.DoesNotContain(Directory.EnumerateFiles(published,"*",SearchOption.AllDirectories),p=>p.EndsWith("browser-auth.json"));
    }

    /// <summary>Disabled HTTPS refuses all browser APIs and SPA routes even with configured credentials.</summary>
    [Theory]
    [InlineData("/api/browser/session")]
    [InlineData("/api/browser/antiforgery")]
    [InlineData("/api/browser/conversations")]
    [InlineData("/login")]
    [InlineData("/_framework/blazor.webassembly.js")]
    public async Task DisabledHttpsIsClosed(string path)
    {
        await using var host=await LocalTestHost.StartAsync(browserCredentials:Credentials(),enableBrowserTls:false);
        using var client=host.AnonymousClient(); using var response=await client.GetAsync(path,host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden,response.StatusCode);
    }
    /// <summary>Expired cookie loses browser API access over TLS at the exact idle deadline.</summary>
    [Fact]
    public async Task ExpiredSessionCannotReadConversations()
    {
        var clock=new ManualClock(DateTimeOffset.UtcNow);
        await using var host=await LocalTestHost.StartAsync(clock:clock,browserCredentials:Credentials());
        using var client=host.AnonymousClient();
        using var login=await client.PostBrowserLoginAsync("/api/browser/login",new{password=Password},host.Deadline.Token);
        var cookie=login.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=',2)[1];
        using var browser=host.ClientWithCookie(cookie);
        clock.Now+=TimeSpan.FromHours(2);
        using var response=await browser.GetAsync("/api/browser/conversations",host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Unauthorized,response.StatusCode);Assert.True(response.Headers.CacheControl!.NoStore);
    }

    /// <summary>Login requires single-use pre-auth even for valid credentials; errors are uncacheable.</summary>
    [Fact]
    public async Task LoginRequiresPreAuthAndRejectsReplay()
    {
        await using var host = await LocalTestHost.StartAsync(browserCredentials: Credentials());
        using var client = host.AnonymousClient();
        using var missing = await client.PostAsJsonAsync("/api/browser/login", new {password=Password}, host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        Assert.True(missing.Headers.CacheControl!.NoStore);
        var pre = await client.GetFromJsonAsync<JsonElement>("/api/browser/antiforgery", host.Deadline.Token);
        var token=pre.GetProperty("preAuthToken").GetString();
        for(var i=0;i<2;i++)
        {
            using var req=new HttpRequestMessage(HttpMethod.Post,"/api/browser/login") {Content=JsonContent.Create(new{password=Password})};
            req.Headers.Add("X-Pre-Auth-Token",token);
            using var response=await client.SendAsync(req,host.Deadline.Token);
            Assert.Equal(i==0 ? HttpStatusCode.OK : HttpStatusCode.Forbidden,response.StatusCode);
        }
    }
    /// <summary>Pre-compressed brotli variants are served for _framework requests when Accept-Encoding: br is advertised.</summary>
    [Fact]
    public async Task BrotliPrecompressedFrameworkFilesAreServed()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "lumos-brotli-" + Guid.NewGuid());
        var fw = Path.Combine(tmp, "_framework");
        Directory.CreateDirectory(fw);
        var raw = new byte[] { 0x00, 0x61, 0x73, 0x6D, 0x01, 0x00, 0x00, 0x00 }; // wasm magic
        var compressed = new byte[] { 0xAB, 0xCD, 0xEF }; // synthetic .br payload
        File.WriteAllBytes(Path.Combine(fw, "test.wasm"), raw);
        File.WriteAllBytes(Path.Combine(fw, "test.wasm.br"), compressed);
        try
        {
            await using var host = await LocalTestHost.StartAsync(browserCredentials: Credentials(), mobileWwwRoot: tmp);
            using var client = host.AnonymousClient();
            // Accept-Encoding: br → pre-compressed brotli variant
            using var brReq = new HttpRequestMessage(HttpMethod.Get, "/_framework/test.wasm");
            brReq.Headers.TryAddWithoutValidation("Accept-Encoding", "br");
            using var brResp = await client.SendAsync(brReq, host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, brResp.StatusCode);
            Assert.Equal("application/wasm", brResp.Content.Headers.ContentType?.MediaType);
            Assert.Contains("br", brResp.Content.Headers.ContentEncoding);
            Assert.Equal(compressed, await brResp.Content.ReadAsByteArrayAsync(host.Deadline.Token));
            // No Accept-Encoding: br → uncompressed file via UseStaticFiles
            using var plain = await client.GetAsync("/_framework/test.wasm", host.Deadline.Token);
            Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
            Assert.DoesNotContain("br", plain.Content.Headers.ContentEncoding);
            Assert.Equal(raw, await plain.Content.ReadAsByteArrayAsync(host.Deadline.Token));
        }
        finally { Directory.Delete(tmp, recursive: true); }
    }

    /// <summary>Idle boundary, absolute expiry despite access, and explicit revocation fail closed.</summary>
    [Fact]
    public void SessionExpiryAndRevocation()
    {
        var clock=new ManualClock(DateTimeOffset.UtcNow); var store=new BrowserSessionStore(clock);
        var session=store.Create("owner")!; clock.Now+=TimeSpan.FromHours(2); Assert.Null(store.Get(session.SessionId));
        session=store.Create("owner")!;
        for(var i=0;i<23;i++){clock.Now+=TimeSpan.FromHours(1);Assert.NotNull(store.Get(session.SessionId));}
        clock.Now+=TimeSpan.FromHours(1); Assert.Null(store.Get(session.SessionId));
        session=store.Create("owner")!;store.Remove(session.SessionId);Assert.Null(store.Get(session.SessionId));
    }
    /// <summary>Text CRUD uses fake Gemini; browser tool requests are refused before generation; foreign logout origin cannot revoke.</summary>
    [Fact]
    public async Task FakeGeminiCrudLogoutAndReplacement()
    {
        var calls=0;
        var handler=new GeminiHttpStub((_,_)=>{calls++;return Task.FromResult(GeminiHttpStub.Json("""{"candidates":[{"finishReason":"STOP","content":{"role":"model","parts":[{"text":"synthetic reply"}]}}]}"""));});
        var config=ProviderTestData.Configuration(1); var transport=new GeminiTransport(handler);
        using var brain=new BrainRuntime(new ProviderManager(config,new ProviderCredentialResolver(config,new SyntheticSecretStore()),transport),ownedTransport:transport);
        await using var host=await LocalTestHost.StartAsync(brain:brain,browserCredentials:Credentials());
        using var client=host.AnonymousClient();
        using var login=await client.PostBrowserLoginAsync("/api/browser/login",new{password=Password},host.Deadline.Token);
        var cookie=login.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=',2)[1];
        var auth=await login.Content.ReadFromJsonAsync<JsonElement>(host.Deadline.Token);
        using var browser=host.BrowserClient(cookie,auth.GetProperty("antiforgeryToken").GetString()!);
        using var create=await browser.PostAsJsonAsync("/api/browser/conversations",new{},host.Deadline.Token);
        var id=(await create.Content.ReadFromJsonAsync<ConversationOutcome>(host.Deadline.Token))!.Session!.ConversationId;
        using var tools=await browser.PostAsJsonAsync($"/api/browser/conversations/{id}/messages",new ConversationMessageRequest("tools") { EnableTools = true },host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden,tools.StatusCode);Assert.Equal(0,calls);
        using var codex=await browser.PostAsJsonAsync($"/api/browser/conversations/{id}/messages",new ConversationMessageRequest("codex") { EnableCodexTools = true },host.Deadline.Token);
        Assert.Equal(HttpStatusCode.Forbidden,codex.StatusCode);Assert.Equal(0,calls);
        using var send=await browser.PostAsJsonAsync($"/api/browser/conversations/{id}/messages",new ConversationMessageRequest("hello"),host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK,send.StatusCode); Assert.Equal(1,calls);
        using var open=await browser.GetAsync($"/api/browser/conversations/{id}",host.Deadline.Token);Assert.Equal(HttpStatusCode.OK,open.StatusCode);
        using var list=await browser.GetAsync("/api/browser/conversations",host.Deadline.Token);Assert.Equal(HttpStatusCode.OK,list.StatusCode);
        browser.DefaultRequestHeaders.Add("Origin","https://example.invalid");
        using var foreign=await browser.PostAsync("/api/browser/logout",null,host.Deadline.Token);Assert.Equal(HttpStatusCode.Forbidden,foreign.StatusCode);
        browser.DefaultRequestHeaders.Remove("Origin");
        using var delete=await browser.DeleteAsync($"/api/browser/conversations/{id}",host.Deadline.Token);Assert.Equal(HttpStatusCode.OK,delete.StatusCode);
        using var replacement=await browser.PostBrowserLoginAsync("/api/browser/login",new{password=Password},host.Deadline.Token);
        Assert.Equal(HttpStatusCode.OK,replacement.StatusCode);
        using var old=await browser.GetAsync("/api/browser/conversations",host.Deadline.Token);Assert.Equal(HttpStatusCode.Unauthorized,old.StatusCode);
    }
}
