using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MacLike.Core.Application.Licensing;

/// <summary>
/// 官方构建的授权状态。MacLike 源码为 MIT：自行编译不受此机制限制；
/// 这里收费定位的是官方构建、授权与支持，文案与行为都按此诚实表述。
/// </summary>
public enum LicenseState
{
    NotStarted,
    Trial,
    Licensed,
    OfflineGrace,
    Expired,
}

public sealed record LicenseStatus(
    LicenseState State,
    bool IsUsable,
    DateTimeOffset? ExpiresAt,
    int? DaysRemaining,
    string MessageZh)
{
    public string StateTextZh => State switch
    {
        LicenseState.Trial => "试用中",
        LicenseState.Licensed => "已激活",
        LicenseState.OfflineGrace => "离线宽限中",
        LicenseState.Expired => "已到期",
        _ => "未开始试用",
    };
}

public sealed record LicenseOperationResult(bool Success, LicenseStatus Status, string MessageZh);

/// <summary>授权服务端返回的租约（lease）。字段解析对服务端命名保持宽容。</summary>
public sealed record LicenseLease(string Kind, DateTimeOffset? ExpiresAt, string? DeviceToken);

public sealed record LicenseApiResult(
    bool Success,
    LicenseLease? Lease,
    string? ErrorZh,
    int? StatusCode,
    bool IsNetworkError = false);

public interface ILicenseApiClient
{
    Task<LicenseApiResult> TrialAsync(string deviceId, string deviceName, CancellationToken ct = default);
    Task<LicenseApiResult> ActivateAsync(string deviceId, string deviceName, string code, CancellationToken ct = default);
    Task<LicenseApiResult> RefreshAsync(string deviceId, string deviceName, string deviceToken, CancellationToken ct = default);
    Task<LicenseApiResult> DeactivateAsync(string deviceId, string deviceName, string deviceToken, CancellationToken ct = default);
}

/// <summary>
/// imagentx.top 授权 API 客户端。契约：
/// POST {base}/api/software-licenses/{trial,activate,refresh,deactivate}
/// body: productId/deviceId/deviceName，activate 加 code，refresh/deactivate 加 deviceToken，
/// 返回 lease + deviceToken。base URL 可配置（构造参数或环境变量
/// MACLIKE_LICENSE_BASE_URL），不硬编码任何密钥。
/// </summary>
public sealed class HttpLicenseApiClient : ILicenseApiClient
{
    public const string ProductId = "maclike";
    public const string DefaultBaseUrl = "https://www.imagentx.top";
    public const string BaseUrlEnvironmentVariable = "MACLIKE_LICENSE_BASE_URL";

    private readonly HttpClient _http;
    private readonly string _endpointRoot;

    public HttpLicenseApiClient(string? baseUrl = null, HttpMessageHandler? handler = null)
    {
        var configured = string.IsNullOrWhiteSpace(baseUrl)
            ? Environment.GetEnvironmentVariable(BaseUrlEnvironmentVariable)
            : baseUrl;
        _endpointRoot = NormalizeEndpointRoot(configured);
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(8);
    }

    public string EndpointRoot => _endpointRoot;

    internal static string NormalizeEndpointRoot(string? baseUrl)
    {
        var value = string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("授权服务地址必须是 http/https URL。", nameof(baseUrl));
        }

        return value.EndsWith("/api/software-licenses", StringComparison.OrdinalIgnoreCase)
            ? value
            : value + "/api/software-licenses";
    }

    public Task<LicenseApiResult> TrialAsync(string deviceId, string deviceName, CancellationToken ct = default)
        => PostAsync("trial", deviceId, deviceName, code: null, deviceToken: null, ct);

    public Task<LicenseApiResult> ActivateAsync(string deviceId, string deviceName, string code, CancellationToken ct = default)
        => PostAsync("activate", deviceId, deviceName, code, deviceToken: null, ct);

    public Task<LicenseApiResult> RefreshAsync(string deviceId, string deviceName, string deviceToken, CancellationToken ct = default)
        => PostAsync("refresh", deviceId, deviceName, code: null, deviceToken, ct);

    public Task<LicenseApiResult> DeactivateAsync(string deviceId, string deviceName, string deviceToken, CancellationToken ct = default)
        => PostAsync("deactivate", deviceId, deviceName, code: null, deviceToken, ct);

    private async Task<LicenseApiResult> PostAsync(
        string action, string deviceId, string deviceName, string? code, string? deviceToken, CancellationToken ct)
    {
        var payload = new System.Collections.Generic.Dictionary<string, string>
        {
            ["productId"] = ProductId,
            ["deviceId"] = deviceId,
            ["deviceName"] = deviceName,
        };
        if (code is not null)
        {
            payload["code"] = code;
        }

        if (deviceToken is not null)
        {
            payload["deviceToken"] = deviceToken;
        }

        try
        {
            using var content = new StringContent(
                JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await _http.PostAsync($"{_endpointRoot}/{action}", content, ct)
                .ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            return ParseResponse(action, (int)response.StatusCode, text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new LicenseApiResult(false, null,
                "无法连接授权服务器，请检查网络后重试。离线宽限期内可继续使用。", null, IsNetworkError: true);
        }
    }

    internal static LicenseApiResult ParseResponse(string action, int statusCode, string text)
    {
        JsonDocument? document = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                document = JsonDocument.Parse(text);
            }
        }
        catch (JsonException)
        {
            // 非 JSON 响应按状态码映射中文提示。
        }

        using (document)
        {
            var root = document?.RootElement;
            var serverMessage = root is { ValueKind: JsonValueKind.Object }
                ? GetString(root.Value, "message") ?? GetString(root.Value, "error")
                : null;
            var okFlag = root is { ValueKind: JsonValueKind.Object } &&
                         root.Value.TryGetProperty("ok", out var ok) &&
                         ok.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? ok.GetBoolean()
                : (bool?)null;

            if (statusCode is < 200 or >= 300 || okFlag == false)
            {
                return new LicenseApiResult(false, null,
                    MapErrorZh(action, statusCode, serverMessage), statusCode);
            }

            if (action == "deactivate")
            {
                return new LicenseApiResult(true, null, null, statusCode);
            }

            if (root is not { ValueKind: JsonValueKind.Object })
            {
                return new LicenseApiResult(false, null,
                    "授权服务器返回了无法识别的结果，请稍后重试。", statusCode);
            }

            var leaseElement = root.Value.TryGetProperty("lease", out var lease) &&
                               lease.ValueKind == JsonValueKind.Object
                ? lease
                : root.Value;

            var productId = GetString(leaseElement, "productId") ?? GetString(root.Value, "productId");
            if (!string.IsNullOrEmpty(productId) &&
                !string.Equals(productId, ProductId, StringComparison.OrdinalIgnoreCase))
            {
                return new LicenseApiResult(false, null,
                    "授权服务器返回的产品不匹配，请确认激活码对应 MacLike。", statusCode);
            }

            var kind = NormalizeKind(
                GetString(leaseElement, "kind") ?? GetString(leaseElement, "type") ??
                GetString(leaseElement, "status") ?? GetString(leaseElement, "plan"),
                action);
            var expiresAt = GetDate(leaseElement, "expiresAt") ?? GetDate(leaseElement, "expireAt") ??
                            GetDate(leaseElement, "expiry") ?? GetDate(leaseElement, "validUntil") ??
                            GetDate(root.Value, "expiresAt");
            var token = GetString(root.Value, "deviceToken") ?? GetString(leaseElement, "deviceToken");

            return new LicenseApiResult(true, new LicenseLease(kind, expiresAt, token), null, statusCode);
        }
    }

    internal static string MapErrorZh(string action, int statusCode, string? serverMessage)
    {
        var hint = (serverMessage ?? string.Empty).ToLowerInvariant();
        if (hint.Contains("device") && (hint.Contains("limit") || hint.Contains("max") || hint.Contains("3")))
        {
            return "该激活码已绑定 3 台设备（上限）。请先在其中一台设备上解绑，再在本机激活。";
        }

        if (hint.Contains("trial") && (hint.Contains("used") || hint.Contains("expired") || hint.Contains("already")))
        {
            return "本机试用已结束。请输入激活码继续使用官方构建；你的数据仍保留在本机。";
        }

        return statusCode switch
        {
            400 or 404 or 422 when action == "activate" =>
                "激活码无效或与 MacLike 不匹配，请核对后重试。",
            401 or 403 => "授权校验未通过，请重新输入激活码；若已解绑，请重新激活。",
            409 => "该激活码已绑定 3 台设备（上限）。请先在其中一台设备上解绑，再在本机激活。",
            410 => "试用或授权已到期。请输入激活码继续使用官方构建；你的数据仍保留在本机。",
            429 => "请求太频繁，请稍等一会儿再试。",
            >= 500 => "授权服务器暂时不可用，请稍后重试。离线宽限期内可继续使用。",
            _ => string.IsNullOrWhiteSpace(serverMessage)
                ? "授权请求失败，请稍后重试。"
                : "授权请求失败：" + serverMessage,
        };
    }

    private static string NormalizeKind(string? raw, string action)
    {
        var value = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (value.Contains("trial"))
        {
            return "trial";
        }

        if (value.Length > 0)
        {
            return "licensed";
        }

        return action == "trial" ? "trial" : "licensed";
    }

    private static string? GetString(JsonElement element, string name)
        => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static DateTimeOffset? GetDate(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number))
        {
            // 秒或毫秒时间戳都接受。
            return number > 10_000_000_000
                ? DateTimeOffset.FromUnixTimeMilliseconds(number)
                : DateTimeOffset.FromUnixTimeSeconds(number);
        }

        return null;
    }
}

/// <summary>
/// 本地授权状态机：首次启动 7 天试用、到期锁定（保留数据与激活入口）、
/// 激活码最多 3 台可解绑（上限由服务端执行）、已激活离线宽限 3 天。
/// 状态文件只存 deviceId/deviceToken/租约到期，不存激活码明文。
/// </summary>
public sealed class LicenseService
{
    public const int TrialDays = 7;
    public const int OfflineGraceDays = 3;
    public const int MaxDevices = 3;

    /// <summary>建议价（桌面工具），待 Meteorkid 确认，不写死为正式售价。</summary>
    public const string SuggestedPriceTextZh = "¥9.9 买断（建议价，待确认）";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _storePath;
    private readonly ILicenseApiClient _api;
    private readonly Func<DateTimeOffset> _clock;
    private readonly string _deviceName;
    private readonly object _gate = new();

    public LicenseService(
        string storePath,
        ILicenseApiClient api,
        Func<DateTimeOffset>? clock = null,
        string? deviceName = null)
    {
        _storePath = storePath ?? throw new ArgumentNullException(nameof(storePath));
        _api = api ?? throw new ArgumentNullException(nameof(api));
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _deviceName = string.IsNullOrWhiteSpace(deviceName) ? Environment.MachineName : deviceName;
    }

    private sealed class StoredLicense
    {
        public int SchemaVersion { get; set; } = 1;
        public string DeviceId { get; set; } = string.Empty;
        public string? DeviceToken { get; set; }
        public string Kind { get; set; } = string.Empty; // trial | licensed
        public DateTimeOffset? TrialStartedAt { get; set; }
        public DateTimeOffset? ExpiresAt { get; set; }
        public DateTimeOffset? LastVerifiedAt { get; set; }
        public DateTimeOffset? LastSeenAt { get; set; }
        public bool TrialSynced { get; set; }
    }

    /// <summary>只读评估本地状态（不联网）。未开始试用时返回 NotStarted。</summary>
    public LicenseStatus GetStatus()
    {
        lock (_gate)
        {
            var stored = Load();
            if (stored is null)
            {
                return new LicenseStatus(LicenseState.NotStarted, false, null, null,
                    "首次启动将开始 7 天免费试用。");
            }

            var now = EffectiveNow(stored);
            Save(stored);
            return Evaluate(stored, now);
        }
    }

    /// <summary>同步确保本地试用记录存在（不联网），供 UI 启动时立即判定锁定。</summary>
    public LicenseStatus EnsureLocalTrial()
    {
        lock (_gate)
        {
            var stored = Load();
            if (stored is null)
            {
                var now = _clock();
                stored = new StoredLicense
                {
                    DeviceId = Guid.NewGuid().ToString("N"),
                    Kind = "trial",
                    TrialStartedAt = now,
                    ExpiresAt = now.AddDays(TrialDays),
                    LastSeenAt = now,
                };
                Save(stored);
                return Evaluate(stored, now);
            }

            var effective = EffectiveNow(stored);
            Save(stored);
            return Evaluate(stored, effective);
        }
    }

    /// <summary>
    /// 首次启动开始试用：先落本地 7 天（离线也能用），再向服务端登记；
    /// 服务端到期更早时以服务端为准，绝不因同步而延长试用。
    /// 已有状态时只在试用未同步且未到期时补同步一次。
    /// </summary>
    public async Task<LicenseStatus> EnsureTrialAsync(CancellationToken ct = default)
    {
        StoredLicense stored;
        lock (_gate)
        {
            var existing = Load();
            if (existing is not null)
            {
                var now0 = EffectiveNow(existing);
                Save(existing);
                if (existing.Kind != "trial" || existing.TrialSynced ||
                    Evaluate(existing, now0).State == LicenseState.Expired)
                {
                    return Evaluate(existing, now0);
                }

                stored = existing;
            }
            else
            {
                var now = _clock();
                stored = new StoredLicense
                {
                    DeviceId = Guid.NewGuid().ToString("N"),
                    Kind = "trial",
                    TrialStartedAt = now,
                    ExpiresAt = now.AddDays(TrialDays),
                    LastSeenAt = now,
                };
                Save(stored);
            }
        }

        var result = await _api.TrialAsync(stored.DeviceId, _deviceName, ct).ConfigureAwait(false);
        lock (_gate)
        {
            var current = Load() ?? stored;
            var now = EffectiveNow(current);
            if (result.Success && result.Lease is not null && current.Kind == "trial")
            {
                current.TrialSynced = true;
                current.DeviceToken = result.Lease.DeviceToken ?? current.DeviceToken;
                current.LastVerifiedAt = now;
                if (result.Lease.ExpiresAt is { } serverExpiry &&
                    (current.ExpiresAt is null || serverExpiry < current.ExpiresAt))
                {
                    current.ExpiresAt = serverExpiry;
                }
            }
            else if (!result.Success && result.StatusCode == 410)
            {
                // 服务端明确说试用已用完：锁定，但保留数据与激活入口。
                current.TrialSynced = true;
                current.ExpiresAt = now;
            }

            Save(current);
            return Evaluate(current, now);
        }
    }

    public async Task<LicenseOperationResult> ActivateAsync(string? code, CancellationToken ct = default)
    {
        var trimmed = (code ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return new LicenseOperationResult(false, GetStatus(), "请输入激活码。");
        }

        var stored = LoadOrCreate();
        var result = await _api.ActivateAsync(stored.DeviceId, _deviceName, trimmed, ct)
            .ConfigureAwait(false);
        if (!result.Success || result.Lease is null)
        {
            return new LicenseOperationResult(false, GetStatus(),
                result.ErrorZh ?? "激活失败，请稍后重试。");
        }

        lock (_gate)
        {
            var current = Load() ?? stored;
            var now = EffectiveNow(current);
            current.Kind = "licensed";
            current.ExpiresAt = result.Lease.ExpiresAt; // null = 买断无到期
            current.DeviceToken = result.Lease.DeviceToken ?? current.DeviceToken;
            current.LastVerifiedAt = now;
            Save(current);
            var status = Evaluate(current, now);
            return new LicenseOperationResult(true, status,
                "激活成功。同一激活码最多绑定 3 台设备，可在本页解绑本机。");
        }
    }

    public async Task<LicenseOperationResult> RefreshAsync(CancellationToken ct = default)
    {
        var stored = Load();
        if (stored is null || string.IsNullOrEmpty(stored.DeviceToken))
        {
            return new LicenseOperationResult(false, GetStatus(),
                "本机还没有可刷新的授权记录，请先开始试用或输入激活码。");
        }

        var result = await _api.RefreshAsync(stored.DeviceId, _deviceName, stored.DeviceToken, ct)
            .ConfigureAwait(false);
        if (!result.Success || result.Lease is null)
        {
            var status = GetStatus();
            var message = result.IsNetworkError && status.State == LicenseState.OfflineGrace
                ? "当前离线，正在使用 3 天离线宽限；联网后请刷新授权。"
                : result.ErrorZh ?? "刷新授权失败，请稍后重试。";
            return new LicenseOperationResult(false, status, message);
        }

        lock (_gate)
        {
            var current = Load() ?? stored;
            var now = EffectiveNow(current);
            current.Kind = result.Lease.Kind;
            current.ExpiresAt = result.Lease.ExpiresAt ?? current.ExpiresAt;
            current.DeviceToken = result.Lease.DeviceToken ?? current.DeviceToken;
            current.LastVerifiedAt = now;
            if (current.Kind == "trial")
            {
                current.TrialSynced = true;
            }

            Save(current);
            return new LicenseOperationResult(true, Evaluate(current, now), "授权已刷新。");
        }
    }

    public async Task<LicenseOperationResult> DeactivateAsync(CancellationToken ct = default)
    {
        var stored = Load();
        if (stored is null || string.IsNullOrEmpty(stored.DeviceToken) || stored.Kind != "licensed")
        {
            return new LicenseOperationResult(false, GetStatus(), "本机当前没有已激活的授权可解绑。");
        }

        var result = await _api.DeactivateAsync(stored.DeviceId, _deviceName, stored.DeviceToken, ct)
            .ConfigureAwait(false);
        if (!result.Success)
        {
            // 解绑失败（尤其离线）时保留本地 token，否则服务端名额永远释放不了。
            return new LicenseOperationResult(false, GetStatus(),
                result.ErrorZh ?? "解绑失败，请联网后重试。");
        }

        lock (_gate)
        {
            var current = Load() ?? stored;
            var now = EffectiveNow(current);
            current.DeviceToken = null;
            // 回到试用判定：试用未到期则继续试用，已到期则锁定；deviceId 与试用记录保留，防重复试用。
            current.Kind = "trial";
            current.ExpiresAt = current.TrialStartedAt?.AddDays(TrialDays) ?? now;
            Save(current);
            return new LicenseOperationResult(true, Evaluate(current, now),
                "已解绑本机，名额已释放。你的主题、快照等数据仍保留在本机。");
        }
    }

    private StoredLicense LoadOrCreate()
    {
        lock (_gate)
        {
            var existing = Load();
            if (existing is not null)
            {
                return existing;
            }

            var now = _clock();
            var created = new StoredLicense
            {
                DeviceId = Guid.NewGuid().ToString("N"),
                Kind = "trial",
                TrialStartedAt = now,
                ExpiresAt = now.AddDays(TrialDays),
                LastSeenAt = now,
            };
            Save(created);
            return created;
        }
    }

    private LicenseStatus Evaluate(StoredLicense stored, DateTimeOffset now)
    {
        if (stored.Kind == "licensed")
        {
            if (stored.ExpiresAt is null)
            {
                return new LicenseStatus(LicenseState.Licensed, true, null, null,
                    "已激活（买断）。同一激活码最多绑定 3 台设备，可解绑本机。");
            }

            var expiry = stored.ExpiresAt.Value;
            if (now <= expiry)
            {
                return new LicenseStatus(LicenseState.Licensed, true, expiry,
                    DaysRemaining(now, expiry),
                    $"已激活，授权租约至 {expiry.ToLocalTime():yyyy-MM-dd HH:mm}，到期前联网刷新即可。");
            }

            if (now <= expiry.AddDays(OfflineGraceDays))
            {
                return new LicenseStatus(LicenseState.OfflineGrace, true, expiry, 0,
                    "授权租约已到期，正在使用 3 天离线宽限；请联网后在设置页刷新授权。");
            }

            return ExpiredStatus(expiry);
        }

        var trialExpiry = stored.ExpiresAt ?? stored.TrialStartedAt?.AddDays(TrialDays);
        if (trialExpiry is { } end && now <= end)
        {
            return new LicenseStatus(LicenseState.Trial, true, end, DaysRemaining(now, end),
                $"试用中，至 {end.ToLocalTime():yyyy-MM-dd HH:mm}（共 7 天）。到期后官方构建的付费功能将锁定，数据保留，可随时输入激活码。");
        }

        return ExpiredStatus(trialExpiry);
    }

    private static LicenseStatus ExpiredStatus(DateTimeOffset? expiry)
        => new(LicenseState.Expired, false, expiry, 0,
            "试用/授权已到期，付费功能已锁定。你的主题、快照等数据仍保留在本机；" +
            "在设置页输入激活码即可继续使用官方构建（" + SuggestedPriceTextZh + "）。" +
            "源码为 MIT，自行编译不受此限制。");

    private static int DaysRemaining(DateTimeOffset now, DateTimeOffset expiry)
        => Math.Max(0, (int)Math.Ceiling((expiry - now).TotalDays));

    /// <summary>防时钟回拨延长试用：有效时间不早于历史见过的最大时间。</summary>
    private DateTimeOffset EffectiveNow(StoredLicense stored)
    {
        var now = _clock();
        if (stored.LastSeenAt is { } seen && seen > now)
        {
            return seen;
        }

        stored.LastSeenAt = now;
        return now;
    }

    private StoredLicense? Load()
    {
        try
        {
            if (!File.Exists(_storePath))
            {
                return null;
            }

            var stored = JsonSerializer.Deserialize<StoredLicense>(
                File.ReadAllText(_storePath), JsonOptions);
            return string.IsNullOrEmpty(stored?.DeviceId) ? null : stored;
        }
        catch
        {
            // 状态文件损坏时不崩溃：按未开始处理，激活入口仍可用。
            return null;
        }
    }

    private void Save(StoredLicense stored)
    {
        var directory = Path.GetDirectoryName(_storePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        try
        {
            var temp = _storePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(stored, JsonOptions));
            File.Move(temp, _storePath, overwrite: true);
        }
        catch
        {
            // 数据目录不可写时不让授权判定崩溃；激活入口仍可用。
        }
    }
}
