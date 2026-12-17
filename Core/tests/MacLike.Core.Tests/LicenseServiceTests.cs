using System.Net;
using System.Text;
using System.Text.Json;
using MacLike.Core.Application.Licensing;

namespace MacLike.Core.Tests;

public sealed class LicenseServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "maclike-license-test-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private LicenseService Create(FakeLicenseApi api)
        => new(Path.Combine(_dir, "license.json"), api, () => _now, "测试设备");

    private sealed class FakeLicenseApi : ILicenseApiClient
    {
        public Func<LicenseApiResult> OnTrial = () =>
            new(false, null, "无法连接授权服务器", null, IsNetworkError: true);
        public Func<string, LicenseApiResult> OnActivate = _ =>
            new(false, null, "激活码无效或与 MacLike 不匹配，请核对后重试。", 400);
        public Func<LicenseApiResult> OnRefresh = () =>
            new(false, null, "无法连接授权服务器", null, IsNetworkError: true);
        public Func<LicenseApiResult> OnDeactivate = () => new(true, null, null, 200);
        public string? LastDeviceId;

        public Task<LicenseApiResult> TrialAsync(string deviceId, string deviceName, CancellationToken ct = default)
        { LastDeviceId = deviceId; return Task.FromResult(OnTrial()); }
        public Task<LicenseApiResult> ActivateAsync(string deviceId, string deviceName, string code, CancellationToken ct = default)
        { LastDeviceId = deviceId; return Task.FromResult(OnActivate(code)); }
        public Task<LicenseApiResult> RefreshAsync(string deviceId, string deviceName, string deviceToken, CancellationToken ct = default)
        { LastDeviceId = deviceId; return Task.FromResult(OnRefresh()); }
        public Task<LicenseApiResult> DeactivateAsync(string deviceId, string deviceName, string deviceToken, CancellationToken ct = default)
        { LastDeviceId = deviceId; return Task.FromResult(OnDeactivate()); }
    }

    [Fact]
    public async Task FirstLaunch_Offline_StartsSevenDayTrial_ThenLocks()
    {
        var service = Create(new FakeLicenseApi());

        var status = await service.EnsureTrialAsync();
        Assert.Equal(LicenseState.Trial, status.State);
        Assert.True(status.IsUsable);
        Assert.Equal(7, status.DaysRemaining);
        Assert.Equal(_now.AddDays(7), status.ExpiresAt);

        _now = _now.AddDays(7).AddMinutes(1);
        var expired = service.GetStatus();
        Assert.Equal(LicenseState.Expired, expired.State);
        Assert.False(expired.IsUsable);
        Assert.Contains("数据仍保留", expired.MessageZh);
        Assert.Contains("自行编译不受此限制", expired.MessageZh);
    }

    [Fact]
    public async Task TrialSync_ServerEarlierExpiry_NeverExtendsTrial()
    {
        var api = new FakeLicenseApi
        {
            OnTrial = () => new LicenseApiResult(true,
                new LicenseLease("trial", _now.AddDays(3), "tok-trial"), null, 200),
        };
        var service = Create(api);

        var status = await service.EnsureTrialAsync();
        Assert.Equal(_now.AddDays(3), status.ExpiresAt);
    }

    [Fact]
    public async Task TrialSync_ServerSaysUsed_LocksImmediately()
    {
        var api = new FakeLicenseApi
        {
            OnTrial = () => new LicenseApiResult(false, null, "试用已结束", 410),
        };
        var service = Create(api);

        var status = await service.EnsureTrialAsync();
        Assert.Equal(LicenseState.Expired, status.State);
        Assert.False(status.IsUsable);
    }

    [Fact]
    public async Task Activate_Success_StoresLeaseButNotCode()
    {
        var api = new FakeLicenseApi
        {
            OnActivate = code => code == "GOOD-CODE"
                ? new LicenseApiResult(true, new LicenseLease("licensed", null, "tok-1"), null, 200)
                : new LicenseApiResult(false, null, "激活码无效", 400),
        };
        var service = Create(api);
        await service.EnsureTrialAsync();
        _now = _now.AddDays(30); // 试用已过期仍可激活

        var result = await service.ActivateAsync("  GOOD-CODE  ");
        Assert.True(result.Success);
        Assert.Equal(LicenseState.Licensed, result.Status.State);
        Assert.True(result.Status.IsUsable);
        Assert.DoesNotContain("GOOD-CODE",
            await File.ReadAllTextAsync(Path.Combine(_dir, "license.json")));
    }

    [Fact]
    public async Task Activate_DeviceLimit_ShowsChineseUnbindHint()
    {
        var api = new FakeLicenseApi
        {
            OnActivate = _ => new LicenseApiResult(false, null,
                HttpLicenseApiClient.MapErrorZh("activate", 409, "device limit reached"), 409),
        };
        var service = Create(api);

        var result = await service.ActivateAsync("CODE");
        Assert.False(result.Success);
        Assert.Contains("3 台", result.MessageZh);
        Assert.Contains("解绑", result.MessageZh);
    }

    [Fact]
    public async Task LicensedLease_OfflineGraceThreeDays_ThenLocks()
    {
        var api = new FakeLicenseApi
        {
            OnActivate = _ => new LicenseApiResult(true,
                new LicenseLease("licensed", _now.AddDays(1), "tok-1"), null, 200),
        };
        var service = Create(api);
        await service.ActivateAsync("CODE");

        _now = _now.AddDays(2); // 租约过期 1 天，宽限内
        var grace = service.GetStatus();
        Assert.Equal(LicenseState.OfflineGrace, grace.State);
        Assert.True(grace.IsUsable);

        var refresh = await service.RefreshAsync(); // 离线刷新失败仍可用
        Assert.False(refresh.Success);
        Assert.Contains("离线宽限", refresh.MessageZh);

        _now = _now.AddDays(3); // 过期共 4 天，超出宽限
        Assert.Equal(LicenseState.Expired, service.GetStatus().State);
        Assert.False(service.GetStatus().IsUsable);
    }

    [Fact]
    public async Task Deactivate_ReleasesDevice_AndKeepsTrialRecord()
    {
        var api = new FakeLicenseApi
        {
            OnActivate = _ => new LicenseApiResult(true,
                new LicenseLease("licensed", null, "tok-1"), null, 200),
        };
        var service = Create(api);
        await service.EnsureTrialAsync();
        await service.ActivateAsync("CODE");
        _now = _now.AddDays(30);

        var result = await service.DeactivateAsync();
        Assert.True(result.Success);
        Assert.Contains("名额已释放", result.MessageZh);
        // 试用早已到期：解绑后锁定，不能靠解绑重开试用
        Assert.Equal(LicenseState.Expired, result.Status.State);
    }

    [Fact]
    public async Task Deactivate_Offline_KeepsTokenForLaterUnbind()
    {
        var api = new FakeLicenseApi
        {
            OnActivate = _ => new LicenseApiResult(true,
                new LicenseLease("licensed", null, "tok-1"), null, 200),
            OnDeactivate = () => new LicenseApiResult(false, null,
                "无法连接授权服务器", null, IsNetworkError: true),
        };
        var service = Create(api);
        await service.ActivateAsync("CODE");

        var result = await service.DeactivateAsync();
        Assert.False(result.Success);
        Assert.Equal(LicenseState.Licensed, service.GetStatus().State);
    }

    [Fact]
    public async Task ClockRollback_DoesNotExtendTrial()
    {
        var service = Create(new FakeLicenseApi());
        await service.EnsureTrialAsync();
        _now = _now.AddDays(6);
        Assert.Equal(1, service.GetStatus().DaysRemaining);

        _now = _now.AddDays(-10); // 把系统时钟拨回去
        Assert.Equal(1, service.GetStatus().DaysRemaining);
    }

    [Fact]
    public async Task HttpClient_SendsContractBody_AndParsesLease()
    {
        string? requestUri = null;
        string? requestBody = null;
        var handler = new StubHandler(async request =>
        {
            requestUri = request.RequestUri!.ToString();
            requestBody = await request.Content!.ReadAsStringAsync();
            var json = JsonSerializer.Serialize(new
            {
                ok = true,
                deviceToken = "tok-http",
                lease = new
                {
                    productId = "maclike",
                    kind = "licensed",
                    expiresAt = _now.AddDays(365).ToString("o"),
                },
            });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
        });
        var client = new HttpLicenseApiClient("https://example.test/", handler);

        var result = await client.ActivateAsync("dev-1", "我的电脑", "CODE-1");

        Assert.True(result.Success);
        Assert.Equal("https://example.test/api/software-licenses/activate", requestUri);
        using var body = JsonDocument.Parse(requestBody!);
        Assert.Equal("maclike", body.RootElement.GetProperty("productId").GetString());
        Assert.Equal("dev-1", body.RootElement.GetProperty("deviceId").GetString());
        Assert.Equal("我的电脑", body.RootElement.GetProperty("deviceName").GetString());
        Assert.Equal("CODE-1", body.RootElement.GetProperty("code").GetString());
        Assert.Equal("tok-http", result.Lease!.DeviceToken);
        Assert.Equal("licensed", result.Lease.Kind);
    }

    [Fact]
    public void BaseUrl_Configurable_AndRejectsNonHttp()
    {
        Assert.Equal("https://www.imagentx.top/api/software-licenses",
            HttpLicenseApiClient.NormalizeEndpointRoot(null));
        Assert.Equal("http://localhost:3000/api/software-licenses",
            HttpLicenseApiClient.NormalizeEndpointRoot("http://localhost:3000/api/software-licenses/"));
        Assert.Throws<ArgumentException>(
            () => HttpLicenseApiClient.NormalizeEndpointRoot("ftp://example.test"));
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _handle;
        public StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) => _handle = handle;
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) => _handle(request);
    }
}
