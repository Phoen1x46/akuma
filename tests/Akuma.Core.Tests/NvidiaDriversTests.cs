using System.Net;
using Akuma.Core.Drivers;

namespace Akuma.Core.Tests;

public sealed class NvidiaDriversTests : IDisposable
{
    static readonly string Products = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nv-products.xml"));
    static readonly string Lookup = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nv-lookup.json"));
    readonly string _dir = Path.Combine(Path.GetTempPath(), "akuma-nv-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 3070 Ti", 120, 965)]
    [InlineData("GeForce RTX 3070 Ti", 120, 965)]
    [InlineData("NVIDIA GeForce RTX 3070 Ti Laptop GPU", 123, 979)]
    [InlineData("NVIDIA GeForce RTX 3070", 120, 933)]
    [InlineData("NVIDIA RTX A2000", 122, 967)]
    [InlineData("  nvidia  geforce rtx 3070 ti ", 120, 965)]
    public void Finds_the_product(string gpu, int psid, int pfid) =>
        Assert.Equal((psid, pfid), NvidiaDrivers.FindProduct(Products, gpu));

    [Theory]
    [InlineData("NVIDIA GeForce RTX 9999")]
    [InlineData("")]
    public void Unknown_model_is_null(string gpu) => Assert.Null(NvidiaDrivers.FindProduct(Products, gpu));

    [Fact]
    public void Broken_list_is_null() => Assert.Null(NvidiaDrivers.FindProduct("<html>oops", "GeForce RTX 3070 Ti"));

    [Theory]
    [InlineData(26100, 135)]
    [InlineData(22000, 135)]
    [InlineData(19045, 57)]
    public void Os_id(int build, int os) => Assert.Equal(os, NvidiaDrivers.OsId(build));

    [Fact]
    public void Lookup_url_has_the_numbers()
    {
        var url = NvidiaDrivers.LookupUrl(120, 965, 135);
        Assert.StartsWith("https://gfwsl.geforce.com/services_toolkit/services/com/nvidia/services/AjaxDriverService.php?func=DriverManualLookup", url);
        Assert.Contains("psid=120&pfid=965&osID=135", url);
        Assert.Contains("isWHQL=1", url);
        Assert.Contains("dch=1", url);
    }

    [Fact]
    public void Parses_the_answer()
    {
        var d = NvidiaDrivers.ParseLookup(Lookup)!;
        Assert.Equal("621.47", d.Version);
        Assert.Equal(new DateTime(2026, 12, 1), d.Date);
        Assert.StartsWith("https://us.download.nvidia.com/", d.Url);
        Assert.Equal("1.04 GB", d.Size);
        Assert.StartsWith("https://www.nvidia.com/", d.Details);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"Success\":\"0\"}")]
    [InlineData("<html>")]
    [InlineData("{\"Success\":\"1\",\"IDS\":[]}")]
    [InlineData("{\"Success\":\"1\",\"IDS\":[{\"downloadInfo\":{\"Version\":\"\"}}]}")]
    public void Odd_answers_are_null(string json) => Assert.Null(NvidiaDrivers.ParseLookup(json));

    [Theory]
    [InlineData("https://us.download.nvidia.com/Windows/621.47/x.exe", true)]
    [InlineData("https://download.nvidia.com/x.exe", true)]
    [InlineData("http://us.download.nvidia.com/x.exe", false)]
    [InlineData("https://download.nvidia.com.evil.io/x.exe", false)]
    [InlineData("https://evil.io/download.nvidia.com/x.exe", false)]
    [InlineData("https://evildownload.nvidia.com/x.exe", false)]
    [InlineData("not a url", false)]
    public void Only_nvidia_download_hosts(string url, bool ok) => Assert.Equal(ok, NvidiaDrivers.IsOfficialUrl(url));

    sealed class Explode : HttpMessageHandler
    {
        public int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            throw new InvalidOperationException("no network in tests");
        }
    }

    sealed class Answer(string body) : HttpMessageHandler
    {
        public readonly List<string> Urls = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task Unofficial_download_is_refused_before_the_network()
    {
        var net = new Explode();
        var d = new NvidiaDriver("1.0", null, "https://evil.io/x.exe", null, null);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(d, _dir, new HttpClient(net), new Progress<int>(), CancellationToken.None));
        Assert.Equal(0, net.Calls);
    }

    [Fact]
    public async Task Download_removes_old_installers_and_keeps_the_new_one()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "old-552.22.exe"), "old");
        var d = new NvidiaDriver("621.47", null, "https://us.download.nvidia.com/Windows/621.47/621.47-desktop.exe", null, null);
        var path = await NvidiaDrivers.DownloadAsync(d, _dir, new HttpClient(new Answer("MZ-installer")), new Progress<int>(), CancellationToken.None);
        Assert.Equal(Path.Combine(_dir, "621.47-desktop.exe"), path);
        Assert.Equal("MZ-installer", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFiles(_dir));
    }

    static readonly NvidiaDriver Official = new("621.47", null, "https://us.download.nvidia.com/Windows/621.47/621.47-desktop.exe", null, null);

    sealed class Redirected : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("MZ-evil"),
                RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example/x.exe"), // where a redirect ended
            });
    }

    [Fact]
    public async Task Redirect_to_another_host_is_refused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(Official, _dir, new HttpClient(new Redirected()), new Progress<int>(), CancellationToken.None));
        Assert.Equal("Сервер NVIDIA перенаправил загрузку на чужой адрес — загрузка отменена", ex.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    sealed class Never : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    sealed class Stalls : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new Never()), RequestMessage = request });
    }

    [Fact]
    public async Task Stalled_download_stops_in_russian_and_leaves_nothing()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(Official, _dir, new HttpClient(new Stalls()), new Progress<int>(), CancellationToken.None, TimeSpan.FromMilliseconds(200)));
        Assert.Equal("Загрузка остановилась: сервер NVIDIA не отвечает", ex.Message);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task Cancelled_download_says_so()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(Official, _dir, new HttpClient(new Stalls()), new Progress<int>(), cts.Token, TimeSpan.FromSeconds(30)));
        Assert.Equal("Загрузка отменена", ex.Message);
    }

    sealed class Status(HttpStatusCode code) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(code) { RequestMessage = request });
    }

    [Fact]
    public async Task Missing_file_in_russian()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(Official, _dir, new HttpClient(new Status(HttpStatusCode.NotFound)), new Progress<int>(), CancellationToken.None));
        Assert.Equal("Сервер NVIDIA не отдал файл (код 404)", ex.Message);
    }

    [Fact]
    public async Task No_network_for_download_in_russian()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(Official, _dir, new HttpClient(new Explode()), new Progress<int>(), CancellationToken.None));
        Assert.Equal("Нет связи с сервером NVIDIA", ex.Message);
    }

    [Fact]
    public async Task Running_installer_is_not_downloaded_again()
    {
        Directory.CreateDirectory(_dir);
        var old = Path.Combine(_dir, "620.00.exe");
        File.WriteAllText(old, "running");
        using var running = new FileStream(old, FileMode.Open, FileAccess.Read, FileShare.Read);
        var net = new Answer("MZ");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NvidiaDrivers.DownloadAsync(Official, _dir, new HttpClient(net), new Progress<int>(), CancellationToken.None));
        Assert.Equal("Установщик NVIDIA ещё работает — дождись, пока он закроется", ex.Message);
        Assert.Empty(net.Urls);
    }

    [Fact]
    public async Task Check_without_network_says_so()
    {
        var r = await NvidiaDrivers.CheckAsync("NVIDIA GeForce RTX 3070 Ti", 26100, new HttpClient(new Explode()), _dir, CancellationToken.None);
        Assert.Null(r.Latest);
        Assert.Equal("Нет связи с сервером NVIDIA", r.Error);
    }

    [Fact]
    public async Task Check_with_unknown_model_says_so()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "nvidia-products.xml"), Products); // fresh cache: no network for the list
        var r = await NvidiaDrivers.CheckAsync("NVIDIA GeForce RTX 9999", 26100, new HttpClient(new Explode()), _dir, CancellationToken.None);
        Assert.Equal("Модель не найдена в справочнике NVIDIA", r.Error);
    }

    [Fact]
    public async Task Check_finds_the_driver_using_the_cached_list()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "nvidia-products.xml"), Products);
        var net = new Answer(Lookup);
        var r = await NvidiaDrivers.CheckAsync("NVIDIA GeForce RTX 3070 Ti", 26100, new HttpClient(net), _dir, CancellationToken.None);
        Assert.Null(r.Error);
        Assert.Equal("621.47", r.Latest!.Version);
        Assert.Contains("psid=120&pfid=965&osID=135", Assert.Single(net.Urls));
    }

    [Fact]
    public async Task Check_with_odd_answer_says_so()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "nvidia-products.xml"), Products);
        var r = await NvidiaDrivers.CheckAsync("NVIDIA GeForce RTX 3070 Ti", 26100, new HttpClient(new Answer("<html>maintenance")), _dir, CancellationToken.None);
        Assert.Equal("Сервер NVIDIA ответил непонятно", r.Error);
    }
}

public sealed class SignatureTests
{
    [Fact]
    public void Unsigned_file_has_no_signer()
    {
        var f = Path.Combine(Path.GetTempPath(), "akuma-unsigned-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(f, [0x4D, 0x5A, 1, 2, 3]);
        try { Assert.Null(Signature.Signer(f)); }
        finally { File.Delete(f); }
    }

    [Fact]
    public void Missing_file_has_no_signer() => Assert.Null(Signature.Signer(@"C:\nope\nothing.exe"));

    [Theory]
    [InlineData("CN=NVIDIA Corporation, O=NVIDIA Corporation, L=Santa Clara, S=California, C=US", "NVIDIA Corporation")]
    [InlineData("CN=x, O=\"NVIDIA Corporation\", C=US", "NVIDIA Corporation")]
    [InlineData("CN=Evil, OU=\"x, O=NVIDIA Corporation\", O=Evil Ltd", "Evil Ltd")]
    [InlineData("CN=NVIDIA Corporation, C=US", null)]
    public void Organization_is_the_real_o_field(string subject, string? org) =>
        Assert.Equal(org, Signature.Organization(new System.Security.Cryptography.X509Certificates.X500DistinguishedName(subject)));

    [Fact]
    public void Dotnet_is_signed_by_microsoft() =>
        Assert.Equal("Microsoft Corporation",
            Signature.Signer(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "dotnet.exe")));
}
