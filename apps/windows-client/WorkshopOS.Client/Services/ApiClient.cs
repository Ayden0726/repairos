using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using WorkshopOS.Client.Models;

namespace WorkshopOS.Client.Services;

public sealed class ApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // WinUI often sends null for blank optional fields; Zod treats null as invalid for z.string().optional().
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    // PATCH bodies need explicit nulls so optional clears (e.g. markup / manual sell) stick.
    private static readonly JsonSerializerOptions JsonPatchOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly IAppSettingsStore _settings;
    private readonly OfflineQueueStore _offline;
    private readonly AuthSession _session;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public ApiClient(IAppSettingsStore settings, OfflineQueueStore offline, AuthSession session)
    {
        _settings = settings;
        _offline = offline;
        _session = session;
    }

    public bool IsOnline { get; private set; }
    public string? LastError { get; private set; }
    public int PendingOffline => _offline.Count;
    public event Action? Changed;

    private string BaseUrl => (_settings.ServerUrl ?? ClientBrand.DefaultServerUrl).TrimEnd('/');

    public async Task<bool> PingAsync()
    {
        try
        {
            using var response = await _http.GetAsync($"{BaseUrl}/health");
            if (!response.IsSuccessStatusCode)
            {
                IsOnline = false;
            }
            else
            {
                var json = await response.Content.ReadAsStringAsync();
                using var doc = System.Text.Json.JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
                var root = doc.RootElement;
                var ok = !root.TryGetProperty("ok", out var okEl) || okEl.ValueKind != System.Text.Json.JsonValueKind.False;
                var service = root.TryGetProperty("service", out var svcEl) ? svcEl.GetString() : null;
                IsOnline = ok && (string.IsNullOrWhiteSpace(service)
                    || string.Equals(service, "workshop-os", StringComparison.OrdinalIgnoreCase));
                if (!IsOnline) LastError = "Server health check failed (not a healthy Workshop OS API).";
            }
        }
        catch
        {
            IsOnline = false;
        }
        Changed?.Invoke();
        return IsOnline;
    }

    public async Task FlushOfflineAsync()
    {
        if (!await PingAsync()) return;
        if (string.IsNullOrWhiteSpace(_settings.AccessToken) || _session.User is null)
        {
            // Never flush under an anonymous or previous-employee context.
            return;
        }

        _offline.SetActiveEmployee(_session.User.Id);

        // Revalidate session + permissions before applying queued mutations.
        try
        {
            var me = await GetAsync<MeResponseDto>("/api/auth/me");
            if (me.User is null || !string.Equals(me.User.Id, _session.User.Id, StringComparison.Ordinal))
            {
                LastError = "Session changed — offline queue was not applied. Sign in again.";
                _offline.ClearForActiveEmployee();
                ClearReadCache();
                Changed?.Invoke();
                return;
            }
            _session.SetUser(me.User);
            _offline.SetActiveEmployee(me.User.Id);
        }
        catch (Exception ex)
        {
            LastError = $"Could not revalidate session before sync: {ex.Message}";
            Changed?.Invoke();
            return;
        }

        foreach (var item in _offline.Peek().ToList())
        {
            if (!OfflineQueueStore.CanQueue(item.Method, item.Path))
            {
                // Drop anything that became unsafe (denylist / legacy queue entries).
                _offline.Remove(item.ClientMutationId);
                continue;
            }
            try
            {
                using var request = new HttpRequestMessage(new HttpMethod(item.Method), $"{BaseUrl}{item.Path}");
                ApplyAuth(request);
                if (item.BodyJson is not null)
                    request.Content = new StringContent(item.BodyJson, Encoding.UTF8, "application/json");
                request.Headers.TryAddWithoutValidation("idempotency-key", item.ClientMutationId.ToString());
                using var response = await _http.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    var status = (int)response.StatusCode;
                    if (status is 401 or 403)
                    {
                        LastError = "Permission changed — remaining offline items need a fresh sign-in.";
                        break;
                    }
                    if (status is 409 or 412)
                    {
                        // Record conflict — drop this item so it cannot silently overwrite newer server state.
                        _offline.Remove(item.ClientMutationId);
                        LastError = await ReadErrorAsync(response);
                        continue;
                    }
                    LastError = await ReadErrorAsync(response);
                    break;
                }
                _offline.Remove(item.ClientMutationId);
                LastError = null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                break;
            }
        }
        Changed?.Invoke();
    }

    private void BindOfflineEmployee(UserDto? user)
    {
        _offline.SetActiveEmployee(user?.Id);
    }

    private void ClearSessionLocalState(bool clearOfflineQueue)
    {
        ClearReadCache();
        if (clearOfflineQueue)
            _offline.ClearForActiveEmployee();
        _offline.SetActiveEmployee(null);
    }

    public Task<SetupStatusDto> GetSetupAsync() => GetAsync<SetupStatusDto>("/api/setup");

    public async Task ResetLocalSetupAsync()
    {
        var paths = new[]
        {
            "/api/setup/erase",
            "/api/setup/reset",
            "/api/setup/reset-local",
        };
        Exception? last = null;
        foreach (var path in paths)
        {
            try
            {
                await PostAsync(path, new { confirm = "ERASE" });
                return;
            }
            catch (Exception ex)
            {
                last = ex;
                var msg = ex.Message ?? "";
                var missing = msg.Contains("Not found", StringComparison.OrdinalIgnoreCase)
                    || msg.Contains("(404)", StringComparison.OrdinalIgnoreCase);
                if (!missing) throw;
            }
        }
        throw last ?? new InvalidOperationException("Erase is not available on this server.");
    }

    public Task<DiscoveryDto> GetDiscoveryAsync() => GetAsync<DiscoveryDto>("/api/discovery");

    public Task<DiscoveryDto> RegeneratePairingCodeAsync() =>
        PostAsync<DiscoveryDto>("/api/discovery/regenerate-code", new { });

    public async Task<LoginResponseDto> SetupOwnerAsync(string name, string email, string password, string? pin = null, string? shopName = null, string? shopPhone = null)
    {
        var result = await PostAsync<LoginResponseDto>("/api/setup", new { name, email, password, pin, shopName, shopPhone });
        if (string.IsNullOrWhiteSpace(result.Token))
        {
            // Older servers returned only the user — fall back to an explicit login.
            return await LoginAsync(email, password);
        }
        ClearReadCache();
        _settings.AccessToken = result.Token;
        _session.SetUser(result.User);
        BindOfflineEmployee(result.User);
        if (_settings.RememberEmail) _settings.RememberedEmail = email;
        await FlushOfflineAsync();
        return result;
    }

    public async Task<LoginResponseDto> LoginAsync(string email, string password)
    {
        // Drop previous employee's read cache before attaching a new session.
        ClearSessionLocalState(clearOfflineQueue: false);
        var result = await PostAsync<LoginResponseDto>("/api/auth/login", new { email, password });
        if (result.MfaRequired)
            return result;
        _settings.AccessToken = result.Token;
        _session.SetUser(result.User);
        BindOfflineEmployee(result.User);
        if (_settings.RememberEmail) _settings.RememberedEmail = email;
        await FlushOfflineAsync();
        return result;
    }

    public async Task<LoginResponseDto> PinLoginAsync(string userId, string pin)
    {
        ClearSessionLocalState(clearOfflineQueue: false);
        var result = await PostAsync<LoginResponseDto>("/api/auth/pin-login", new { userId, pin });
        if (result.MfaRequired)
            return result;
        _settings.AccessToken = result.Token;
        _session.SetUser(result.User);
        BindOfflineEmployee(result.User);
        _settings.LastPinUserId = userId;
        _settings.PreferPinLogin = true;
        await FlushOfflineAsync();
        return result;
    }

    public async Task<LoginResponseDto> VerifyMfaLoginAsync(string challengeToken, string code)
    {
        var result = await PostAsync<LoginResponseDto>("/api/auth/mfa/verify", new { challengeToken, code });
        _settings.AccessToken = result.Token;
        _session.SetUser(result.User);
        BindOfflineEmployee(result.User);
        await FlushOfflineAsync();
        return result;
    }

    public Task<StaffListDto> GetStaffForLoginAsync() => GetAsync<StaffListDto>("/api/auth/staff");

    public Task<PinStatusDto> GetMyPinAsync() => GetAsync<PinStatusDto>("/api/auth/me/pin");

    public Task SetMyPinAsync(string? pin, string? currentPassword = null) =>
        PostAsync("/api/auth/me/pin", new { pin, currentPassword });

    public Task ChangeMyPasswordAsync(string currentPassword, string newPassword, string? confirmPassword = null) =>
        PostAsync("/api/auth/me/password", new { currentPassword, newPassword, confirmPassword });

    public async Task<CompleteSetupResponseDto> CompleteSetupAsync(
        string newPassword,
        string confirmPassword,
        string? newPin = null,
        string? currentPassword = null)
    {
        var result = await PostAsync<CompleteSetupResponseDto>("/api/auth/complete-setup", new
        {
            newPassword,
            confirmPassword,
            newPin,
            currentPassword,
        });
        if (_session.User is not null)
        {
            _session.User.MustChangePassword = result.MustChangePassword;
            _session.User.HasPin = result.HasPin || _session.User.HasPin;
        }
        return result;
    }

    public Task<EmployeesV3ListDto> GetEmployeesV3Async() =>
        GetAsync<EmployeesV3ListDto>("/api/employees/v3");

    public Task<EmployeeCredentialDto> CreateEmployeeV3Async(
        string firstName,
        string lastName,
        string email,
        string role,
        string? username = null) =>
        PostAsync<EmployeeCredentialDto>("/api/employees/v3", new
        {
            firstName,
            lastName,
            email,
            role,
            username,
        });

    public Task<EmployeeCredentialDto> ResetEmployeePasswordV3Async(string employeeId) =>
        PostAsync<EmployeeCredentialDto>(
            $"/api/employees/v3/{Uri.EscapeDataString(employeeId)}/reset-password",
            new { });

    public Task DeactivateEmployeeV3Async(string employeeId) =>
        PostAsync($"/api/employees/v3/{Uri.EscapeDataString(employeeId)}/deactivate", new { });

    public Task ReactivateEmployeeV3Async(string employeeId) =>
        PostAsync($"/api/employees/v3/{Uri.EscapeDataString(employeeId)}/reactivate", new { });

    public Task<UsersListDto> GetUsersAsync() => GetAsync<UsersListDto>("/api/users");

    public Task CreateUserAsync(string name, string email, string password, string role, string? pin = null) =>
        PostAsync("/api/users", new { name, email, password, role, pin });

    public Task SetUserRoleAsync(string userId, string role) =>
        PutAsync($"/api/users/{Uri.EscapeDataString(userId)}/role", new { role });

    public Task ActivateUserAsync(string userId) =>
        PostAsync($"/api/users/{Uri.EscapeDataString(userId)}/activate", new { });

    public Task DeactivateUserAsync(string userId) =>
        PostAsync($"/api/users/{Uri.EscapeDataString(userId)}/deactivate", new { });

    public Task ResetUserPasswordAsync(string userId, string password) =>
        PostAsync($"/api/users/{Uri.EscapeDataString(userId)}/password", new { password });

    public Task<RolesCatalogueDto> GetRolesAsync() => GetAsync<RolesCatalogueDto>("/api/roles");

    public Task<CustomRoleDto> CreateCustomRoleAsync(object body) =>
        PostAsync<CustomRoleDto>("/api/roles/custom", body);

    public Task<CustomRoleDto> UpdateCustomRoleAsync(string id, object body) =>
        PutAsync<CustomRoleDto>($"/api/roles/custom/{Uri.EscapeDataString(id)}", body);

    public Task<CustomRoleDto> DuplicateCustomRoleAsync(string id) =>
        PostAsync<CustomRoleDto>($"/api/roles/custom/{Uri.EscapeDataString(id)}/duplicate", new { });

    public Task DeleteCustomRoleAsync(string id) =>
        DeleteAsync($"/api/roles/custom/{Uri.EscapeDataString(id)}");

    public Task<QuotesDeckDto> GetQuotesDeckAsync(string status = "active", int limit = 200, int offset = 0) =>
        GetAsync<QuotesDeckDto>(
            $"/api/quotes?status={Uri.EscapeDataString(status)}&limit={limit}&offset={offset}");

    public async Task LogoutAsync()
    {
        try { await PostAsync("/api/auth/logout", new { }); } catch { /* local clear still happens */ }
        // Clear restricted offline drafts + cached GETs so the next employee cannot see prior data.
        ClearSessionLocalState(clearOfflineQueue: true);
        _settings.ClearTokens();
        _session.Clear();
    }

    /// <summary>Secure account switch: clear local session data without requiring a full app restart.</summary>
    public async Task SwitchAccountAsync()
    {
        await LogoutAsync();
    }

    public async Task<UserDto> MeAsync()
    {
        var me = await GetAsync<MeResponseDto>("/api/auth/me");
        if (me?.User is null)
            throw new InvalidOperationException("Server returned no user for this session. Sign in again.");
        _session.SetUser(me.User);
        BindOfflineEmployee(me.User);
        return me.User;
    }

    public Task<JobsResponseDto> GetJobsAsync(string? q = null, string? filter = null, int limit = 200, int offset = 0)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(q)) qs.Add($"q={Uri.EscapeDataString(q)}");
        if (!string.IsNullOrWhiteSpace(filter)) qs.Add($"filter={Uri.EscapeDataString(filter)}");
        qs.Add($"limit={limit}");
        qs.Add($"offset={offset}");
        var path = "/api/jobs" + (qs.Count == 0 ? "" : "?" + string.Join('&', qs));
        return GetAsync<JobsResponseDto>(path);
    }

    public Task<JobBundleDto> GetJobAsync(string id) => GetAsync<JobBundleDto>($"/api/jobs/{Uri.EscapeDataString(id)}");

    public Task<CreateJobResponseDto> CreateJobAsync(object body) => PostAsync<CreateJobResponseDto>("/api/jobs", body);

    public Task AddNoteAsync(string jobId, string body) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/notes", new { body }, queueIfOffline: true);

    public Task MoveTrayAsync(string jobId, string location) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/tray", new { location }, queueIfOffline: true);

    public Task DeliverTermsAsync(string jobId) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/terms", new { method = "in_person" });

    public Task ScanQuoteAsync(
        string jobId,
        string barcode,
        string? presetId = null,
        long? authorisedLabourCents = null,
        int? qty = null) =>
        PostAsync(
            $"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/scan",
            new { barcode, presetId, authorisedLabourCents, qty });

    public Task AddQuoteDiscountAsync(string jobId, string description, long amountCents) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/discount", new { description, amountCents });

    public Task RemoveQuoteLineAsync(string jobId, string lineId) =>
        DeleteAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/lines/{Uri.EscapeDataString(lineId)}");

    public Task SetQuoteLineQtyAsync(string jobId, string lineId, int qty) =>
        PatchAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/lines/{Uri.EscapeDataString(lineId)}", new { qty });

    public Task IssueQuoteAsync(string jobId) => PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/issue", new { }, idempotent: true);
    public Task ApproveQuoteAsync(string jobId) => PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/approve", new { }, idempotent: true);
    public Task DeclineQuoteAsync(string jobId) => PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/decline", new { });

    public string QuotePdfUrl(string jobId) => $"{BaseUrl}/api/jobs/{Uri.EscapeDataString(jobId)}/quote.pdf";
    public string InvoicePdfUrl(string jobId) => $"{BaseUrl}/api/jobs/{Uri.EscapeDataString(jobId)}/invoice.pdf";

    public Task ChangeJobStatusAsync(string jobId, string status, string? note = null) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/status", new { status, note = note ?? "" });

    public Task SetJobPriorityAsync(string jobId, string priority) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/priority", new { priority });

    public Task SetPromiseAsync(string jobId, string date) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/promise", new { date });

    public Task<JobWorkflowDto> GetJobWorkflowAsync(string jobId) =>
        GetAsync<JobWorkflowDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/workflow");

    public Task DiagnosticPayAsync(string jobId, long amountCents) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/payments/diagnostic", new { amountCents, method = "cash" }, idempotent: true);

    public Task<TerminalCheckoutDto> TerminalPayAsync(string invoiceId) =>
        PostAsync<TerminalCheckoutDto>($"/api/invoices/{Uri.EscapeDataString(invoiceId)}/terminal", new { }, idempotent: true);

    public Task ConfirmSandboxAsync(string checkoutId) =>
        PostAsync("/api/square/sandbox/confirm", new { checkoutId });

    public Task RecordCheckAsync(string jobId, string checkId, string result) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/checks", new { itemId = checkId, result }, queueIfOffline: true);

    public Task MarkReadyAsync(string jobId) => PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/ready", new { });

    public Task HandoverAsync(
        string jobId,
        string collectorName,
        string accessories = "",
        string discrepancies = "",
        bool balanceAcknowledged = false) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/handover", new
        {
            collectorName,
            accessories,
            discrepancies,
            balanceAcknowledged,
        });

    public Task FitPartAsync(string jobId, string partId, int qty = 1) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/fit", new { partId, qty });

    public Task<SigningLinkDto> SigningLinkAsync(string jobId, string document = "intake") =>
        PostAsync<SigningLinkDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/signing-links", new { document });

    public Task<SignatureSavedDto> SaveJobSignatureAsync(string jobId, string document, string signerName, string imageBase64) =>
        PostAsync<SignatureSavedDto>(
            $"/api/jobs/{Uri.EscapeDataString(jobId)}/signatures",
            new { document, signerName, imageBase64 });

    public Task<CustomersResponseDto> GetCustomersAsync(string? q = null, int limit = 100, int offset = 0)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(q)) qs.Add($"q={Uri.EscapeDataString(q)}");
        qs.Add($"limit={limit}");
        qs.Add($"offset={offset}");
        var path = "/api/customers?" + string.Join('&', qs);
        return GetAsync<CustomersResponseDto>(path);
    }

    public Task<CustomerDto> CreateCustomerAsync(string name, string phone, string? email = null) =>
        PostAsync<CustomerDto>("/api/customers", new { name, phone, email = email ?? "" });

    public Task<PartsResponseDto> GetPartsAsync(string? q = null, int limit = 200, int offset = 0)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(q)) qs.Add($"q={Uri.EscapeDataString(q)}");
        qs.Add($"limit={limit}");
        qs.Add($"offset={offset}");
        var path = "/api/parts?" + string.Join('&', qs);
        return GetAsync<PartsResponseDto>(path);
    }

    public async Task<PosSaleDto> PosScanAsync(string barcode, string? saleId = null, string? presetId = null)
    {
        var scanned = await PostAsync<PosScanResponseDto>("/api/pos/scan", new { barcode, saleId, presetId });
        return await GetAsync<PosSaleDto>($"/api/pos/{Uri.EscapeDataString(scanned.SaleId)}");
    }

    public Task PosPayAsync(string saleId, string method = "cash") =>
        PostAsync($"/api/pos/{Uri.EscapeDataString(saleId)}/pay", new { method }, idempotent: true);

    public Task<SettingsPayloadDto> GetSettingsAsync() => GetAsync<SettingsPayloadDto>("/api/settings");

    public Task SaveShopAsync(object shop) => PutAsync("/api/settings/shop", shop);

    public Task SavePricingAsync(object body) => PutAsync("/api/settings/pricing", body);

    public Task SaveDiagnosticAsync(object body) => PutAsync("/api/settings/diagnostic", body);

    public Task<IntegrationsDto> GetIntegrationsAsync() => GetAsync<IntegrationsDto>("/api/settings/integrations");

    public Task<IntegrationsDto> SaveSmsIntegrationAsync(object body) =>
        PutAsync<IntegrationsDto>("/api/settings/integrations/sms", body);

    public Task<IntegrationsDto> SaveImeiIntegrationAsync(object body) =>
        PutAsync<IntegrationsDto>("/api/settings/integrations/imei", body);

    public Task<ImeiLookupDto> LookupImeiAsync(string imei) =>
        PostAsync<ImeiLookupDto>("/api/imei/lookup", new { imei });

    public Task<SquareDto> GetSquareStatusAsync() => GetAsync<SquareDto>("/api/square/status");

    public Task<SquareDto> SaveSquareIntegrationAsync(object body) =>
        PutAsync<SquareDto>("/api/settings/integrations/square", body);

    public Task<SquarePairResultDto> PairSquareTerminalAsync(string name) =>
        PostAsync<SquarePairResultDto>("/api/square/pair", new { name });

    public Task<SquareDto> RefreshSquarePairingAsync(string? codeId = null) =>
        PostAsync<SquareDto>("/api/square/pair/refresh", new { codeId });

    public Task<object> VerifySquareAsync() => PostAsync<object>("/api/square/verify", new { });

    public Task<object> RecordSquareTerminalTestedAsync() =>
        PostAsync<object>("/api/square/terminal-tested", new { });

    public Task SaveTermsDraftAsync(string body) => PutAsync("/api/terms/draft", new { body });

    public Task PublishTermsAsync(bool legalReviewConfirmed) =>
        PostAsync("/api/terms/publish", new { legalReviewConfirmed });

    public Task<InboxSnapshotDto> GetInboxAsync() => GetAsync<InboxSnapshotDto>("/api/inbox");

    public Task<NotificationsResponseDto> GetNotificationsAsync(string? since = null)
    {
        var path = string.IsNullOrWhiteSpace(since)
            ? "/api/notifications"
            : $"/api/notifications?since={Uri.EscapeDataString(since)}";
        return GetAsync<NotificationsResponseDto>(path);
    }

    public Task<NotificationReadResponseDto> MarkNotificationReadAsync(string id) =>
        PostAsync<NotificationReadResponseDto>($"/api/notifications/{Uri.EscapeDataString(id)}/read", new { });

    public Task<NotificationReadResponseDto> MarkAllNotificationsReadAsync() =>
        PostAsync<NotificationReadResponseDto>("/api/notifications/read-all", new { });

    public Task<WalkInsResponseDto> GetWalkInsAsync() => GetAsync<WalkInsResponseDto>("/api/walk-ins");

    public Task CreateWalkInAsync(string name, string? phone, string? device, string? note) =>
        PostAsync("/api/walk-ins", new { name, phone, device, note });

    public Task<CreateJobResponseDto> ConvertWalkInAsync(string id) =>
        PostAsync<CreateJobResponseDto>($"/api/walk-ins/{Uri.EscapeDataString(id)}/convert", new { });

    public Task DismissWalkInAsync(string id) =>
        PostAsync($"/api/walk-ins/{Uri.EscapeDataString(id)}/dismiss", new { });

    public Task CreateTradeInAsync(object body) => PostAsync("/api/trade-ins", body);

    public Task<TradeInsResponseDto> GetTradeInsAsync() => GetAsync<TradeInsResponseDto>("/api/trade-ins");

    public Task SetPartsEtaAsync(string jobId, string eta, string? note = null) =>
        PutAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/parts-eta", new { eta, note });

    public Task<PresetsResponseDto> GetPresetsAsync(string? model = null)
    {
        var path = string.IsNullOrWhiteSpace(model) ? "/api/presets" : $"/api/presets?model={Uri.EscapeDataString(model)}";
        return GetAsync<PresetsResponseDto>(path);
    }

    public Task SavePresetAsync(object body) => PostAsync("/api/presets", body);

    public Task DeletePresetAsync(string presetId) =>
        DeleteAsync($"/api/presets/{Uri.EscapeDataString(presetId)}");

    public Task ScanQuoteWithPresetAsync(string jobId, string barcode, string presetId) =>
        ScanQuoteAsync(jobId, barcode, presetId);

    public Task<CashUpDto> GetCashUpAsync(string? day = null)
    {
        var path = string.IsNullOrWhiteSpace(day) ? "/api/reports/cash-up" : $"/api/reports/cash-up?day={Uri.EscapeDataString(day)}";
        return GetAsync<CashUpDto>(path);
    }

    public Task<DeadStockResponseDto> GetDeadStockAsync() => GetAsync<DeadStockResponseDto>("/api/reports/dead-stock");

    public Task<TechThroughputDto> GetTechThroughputAsync() => GetAsync<TechThroughputDto>("/api/reports/tech-throughput");

    public Task ImportPartsCsvAsync(string csv) => PostAsync("/api/parts/import", new { csv });

    public Task<TrayMapResponseDto> GetTraysAsync() => GetAsync<TrayMapResponseDto>("/api/trays");

    public Task<UncollectedCalendarDto> GetUncollectedCalendarAsync() => GetAsync<UncollectedCalendarDto>("/api/uncollected/calendar");

    public Task CreateWarrantyAsync(string jobId, string issue) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/warranty", new { issue });

    public Task<CreateJobResponseDto> ReopenWarrantyAsync(string jobId, string issue) =>
        PostAsync<CreateJobResponseDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/warranty/reopen", new { issue });

    public Task TakeDepositAsync(string jobId, long amountCents, string method = "cash") =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/deposit", new { amountCents, method }, idempotent: true);

    public async Task UploadJobPhotoAsync(string jobId, string filePath, string kind = "intake")
    {
        await using var stream = File.OpenRead(filePath);
        using var content = new MultipartFormDataContent();
        var fileContent = new StreamContent(stream);
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var mime = ext switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            _ => "image/jpeg",
        };
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(mime);
        content.Add(fileContent, "file", Path.GetFileName(filePath));
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{BaseUrl}/api/jobs/{Uri.EscapeDataString(jobId)}/attachments?kind={Uri.EscapeDataString(kind)}")
        {
            Content = content
        };
        ApplyAuth(request);
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw await BuildApiExceptionAsync(response);
    }

    public string PublicWaitUrl(string jobNumber) => $"{BaseUrl}/w/{Uri.EscapeDataString(jobNumber)}";

    public Task<BoardQuietHoursDto> GetBoardQuietHoursAsync() => GetAsync<BoardQuietHoursDto>("/api/board/quiet-hours");

    public Task<BoardQuietHoursDto> SaveBoardQuietHoursAsync(object body) =>
        PutAsync<BoardQuietHoursDto>("/api/board/quiet-hours", body);

    public Task OrderPartsAsync(string jobId, string description, string? sku = null, string? supplier = null, string? eta = null, int qty = 1) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/parts-order", new { description, sku, supplier, eta, qty });

    public Task AssignJobAsync(string jobId, string? assigneeId) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/assign", new { assigneeId });

    public Task<SmsResultDto> SendJobSmsAsync(string jobId, string template) =>
        PostAsync<SmsResultDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/messages", new { template });

    public Task<BoardResponseDto> GetBoardAsync() => GetAsync<BoardResponseDto>("/api/board");

    public Task<BoardDisplaysDto> GetBoardDisplaysAsync() => GetAsync<BoardDisplaysDto>("/api/board/displays");

    public Task<BoardDisplayDto> PairBoardAsync(string code, string? name = null) =>
        PostAsync<BoardDisplayDto>("/api/board/pair", new { code, name });

    public Task RevokeBoardAsync(string displayId) =>
        PostAsync($"/api/board/displays/{Uri.EscapeDataString(displayId)}/revoke", new { });

    public string BoardUrl => $"{BaseUrl}/board";
    public string BoardLayoutUrl(string layout) => $"{BaseUrl}/board?layout={Uri.EscapeDataString(layout)}";

    public Task<AgendaDto> GetAgendaAsync(string? day = null)
    {
        var path = "/api/agenda" + (string.IsNullOrWhiteSpace(day) ? "" : $"?day={Uri.EscapeDataString(day)}");
        return GetAsync<AgendaDto>(path);
    }

    public Task CreateAppointmentAsync(object body) => PostAsync("/api/appointments", body);

    public Task ConvertAppointmentAsync(string id) =>
        PostAsync($"/api/appointments/{Uri.EscapeDataString(id)}/convert", new { intakeMode = "assessment" });

    public Task CancelAppointmentAsync(string id) =>
        PostAsync($"/api/appointments/{Uri.EscapeDataString(id)}/cancel", new { });

    public Task<TechBoardDto> GetTechBoardAsync() => GetAsync<TechBoardDto>("/api/tech-board");

    public Task MergeCustomersAsync(string keepId, string mergeId) =>
        PostAsync("/api/customers/merge", new { keepId, mergeId });

    public Task<FaultChipsDto> GetFaultChipsAsync() => GetAsync<FaultChipsDto>("/api/fault-chips");

    public Task<FaultChipsDto> SaveFaultChipsAsync(IEnumerable<string> chips) =>
        PutAsync<FaultChipsDto>("/api/fault-chips", new { chips });

    public Task<AccountingExportDto> GetAccountingExportAsync(string? from = null, string? to = null)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(from)) qs.Add($"from={Uri.EscapeDataString(from)}");
        if (!string.IsNullOrWhiteSpace(to)) qs.Add($"to={Uri.EscapeDataString(to)}");
        var path = "/api/reports/accounting" + (qs.Count == 0 ? "" : "?" + string.Join('&', qs));
        return GetAsync<AccountingExportDto>(path);
    }

    public Task<ExperienceBriefDto> GetExperienceBriefAsync() => GetAsync<ExperienceBriefDto>("/api/experience/brief");

    public Task<HomeDashboardDto> GetHomeAsync(string? day = null)
    {
        var path = "/api/home" + (string.IsNullOrWhiteSpace(day) ? "" : $"?day={Uri.EscapeDataString(day)}");
        return GetAsync<HomeDashboardDto>(path);
    }

    public Task<HomeWeekCalendarDto> GetHomeCalendarAsync(string? start = null)
    {
        var path = "/api/home/calendar" + (string.IsNullOrWhiteSpace(start) ? "" : $"?start={Uri.EscapeDataString(start)}");
        return GetAsync<HomeWeekCalendarDto>(path);
    }

    public Task<DeviceCatalogDto> GetDeviceCatalogAsync() => GetAsync<DeviceCatalogDto>("/api/device-catalog");

    public Task<object> CheckInPackAsync(string jobId, bool sms = true, bool terms = true) =>
        PostAsync<object>($"/api/jobs/{Uri.EscapeDataString(jobId)}/checkin-pack", new { sms, terms, label = true });

    public Task<QuoteTemplatesDto> GetQuoteTemplatesAsync() => GetAsync<QuoteTemplatesDto>("/api/quote-templates");

    public Task ApplyQuoteTemplateAsync(string jobId, string templateId) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote-template", new { templateId });

    public Task<PickupQueueDto> GetPickupQueueAsync() => GetAsync<PickupQueueDto>("/api/pickup-queue");

    public Task<PickupDeskResponseDto> GetPickupDeskAsync(string q) =>
        GetAsync<PickupDeskResponseDto>($"/api/pickup-desk?q={Uri.EscapeDataString(q)}");

    public Task RecordPickupContactAsync(string jobId, string kind, string? note = null) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/pickup-contact", new { kind, note });

    public Task OwnerCollectionDecisionAsync(string jobId, string decision) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/collection/owner-decision", new { decision });

    public Task<IntakeNoticesDto> GetIntakeNoticesAsync(bool includeRefurbished = true) =>
        GetAsync<IntakeNoticesDto>($"/api/intake/notices?refurbished={(includeRefurbished ? "1" : "0")}");

    public Task DeliverJobNoticesAsync(string jobId, string method = "shown", IEnumerable<string>? keys = null) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/notices/deliver", new { method, keys });

    public Task QuoteVersionApproveAsync(string jobId, string method = "in_person", string? customerName = null) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/version-approve", new { method, customerName });

    public Task EnqueueNoticesPdfAsync(string jobId) =>
        EnqueuePrintAsync("invoice", $"/api/jobs/{Uri.EscapeDataString(jobId)}/notices.pdf", "Intake notices", jobId);

    public Task<RefurbListDto> GetRefurbishedAsync(string? status = null)
    {
        var path = "/api/refurbished" + (string.IsNullOrWhiteSpace(status) ? "" : $"?status={Uri.EscapeDataString(status)}");
        return GetAsync<RefurbListDto>(path);
    }

    public Task<object> GetRefurbishedUnitAsync(string id) =>
        GetAsync<object>($"/api/refurbished/{Uri.EscapeDataString(id)}");

    public Task<object> CreateRefurbishedAsync(object body) =>
        PostAsync<object>("/api/refurbished", body);

    public Task<object> PatchRefurbishedAsync(string id, object body) =>
        PostAsync<object>($"/api/refurbished/{Uri.EscapeDataString(id)}", body);

    public Task<object> ListRefurbishedForSaleAsync(string id) =>
        PostAsync<object>($"/api/refurbished/{Uri.EscapeDataString(id)}/list-for-sale", new { });

    public Task<object> ReturnRefurbishedAsync(string id, string reason, string? faultNotes = null, long? refundCents = null) =>
        PostAsync<object>($"/api/refurbished/{Uri.EscapeDataString(id)}/return", new { reason, faultNotes, refundCents });

    public Task EnqueueDeviceCardAsync(string id) =>
        EnqueuePrintAsync("invoice", $"/api/refurbished/{Uri.EscapeDataString(id)}/card.pdf", "Device card", id);

    public Task<RefurbDashboardDto> GetRefurbDashboardAsync() =>
        GetAsync<RefurbDashboardDto>("/api/refurb/dashboard");

    public Task<object> GetNoticeTemplatesAsync() => GetAsync<object>("/api/settings/notice-templates");

    public Task<object> SaveNoticeTemplatesAsync(object body) =>
        PutAsync<object>("/api/settings/notice-templates", body);

    public Task<object> GetRefurbRulesAsync() => GetAsync<object>("/api/settings/refurb-rules");

    public Task<object> SaveRefurbRulesAsync(object body) =>
        PutAsync<object>("/api/settings/refurb-rules", body);

    public Task<WarrantyInfoDto> GetWarrantyAsync(string jobId) =>
        GetAsync<WarrantyInfoDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/warranty");

    public Task SetWarrantyDaysAsync(string jobId, int warrantyDays) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/warranty-days", new { warrantyDays });

    public Task<CashUpCountDto> CountCashUpAsync(long countedCashCents, long? countedCardCents = null, string? note = null, string? day = null) =>
        PostAsync<CashUpCountDto>("/api/reports/cash-up/count", new { countedCashCents, countedCardCents, note, day });

    public Task<LostFoundDto> GetLostFoundAsync() => GetAsync<LostFoundDto>("/api/lost-found");

    public Task AddLostFoundNoteAsync(string body) => PostAsync("/api/lost-found/notes", new { body });

    public Task SetBenchStickyAsync(string jobId, string sticky) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/bench-sticky", new { sticky });

    public Task<CustomerHistoryDto> GetCustomerHistoryAsync(string customerId) =>
        GetAsync<CustomerHistoryDto>($"/api/customers/{Uri.EscapeDataString(customerId)}/history");

    public Task<PromiseNudgesDto> GetPromiseNudgesAsync() => GetAsync<PromiseNudgesDto>("/api/promise-nudges");

    public Task<SoftQuoteResponseDto> CreateSoftQuoteAsync(object body) =>
        PostAsync<SoftQuoteResponseDto>("/api/quotes/soft", body);

    public Task<SoftQuoteResponseDto> DuplicateQuoteAsync(string jobId) =>
        PostAsync<SoftQuoteResponseDto>($"/api/quotes/{Uri.EscapeDataString(jobId)}/duplicate", new { });

    public Task<QuoteStatsDto> GetQuoteStatsAsync() => GetAsync<QuoteStatsDto>("/api/quotes/stats");

    public Task<RepairCatalogueDto> GetRepairCatalogueAsync() => GetAsync<RepairCatalogueDto>("/api/repair-catalogue");

    public Task<RepairCatalogueDto> SaveRepairServiceAsync(object body) =>
        PutAsync<RepairCatalogueDto>("/api/repair-catalogue/services", body);

    public Task<RepairCatalogueDto> SavePartQualityAsync(object body) =>
        PutAsync<RepairCatalogueDto>("/api/repair-catalogue/qualities", body);

    public Task<RepairCatalogueDto> SaveLabourOverrideAsync(object body) =>
        PutAsync<RepairCatalogueDto>("/api/repair-catalogue/labour-overrides", body);

    public Task<QuotePreviewDto> PreviewQuoteAsync(object body) =>
        PostAsync<QuotePreviewDto>("/api/quotes/preview", body);

    public Task<QuickQuoteResultDto> QuickQuoteAsync(object body) =>
        PostAsync<QuickQuoteResultDto>("/api/quotes/quick", body);

    public Task<QuoteOptionsDto> GetQuoteOptionsAsync(string quoteId) =>
        GetAsync<QuoteOptionsDto>($"/api/quotes/{Uri.EscapeDataString(quoteId)}/options");

    public Task SeedQuoteOptionsAsync(string jobId, string serviceId, string brand, string model) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/options/seed", new { serviceId, brand, model });

    public Task SelectQuoteOptionAsync(string optionId) =>
        PostAsync($"/api/quote-options/{Uri.EscapeDataString(optionId)}/select", new { });

    public Task RecordQuoteAcceptanceAsync(string jobId, object body) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/accept-record", body);

    public Task SendQuoteEmailAsync(string jobId, string template = "quote") =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/email", new { template });

    public Task<QuotePaymentSummaryDto> GetQuotePaymentSummaryAsync(string jobId) =>
        GetAsync<QuotePaymentSummaryDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/payment-summary");

    public Task<QuoteDocumentSettingsDto> GetQuoteDocumentAsync() =>
        GetAsync<QuoteDocumentSettingsDto>("/api/quote-document");

    public Task SaveQuoteDocumentAsync(object body) => PutAsync("/api/quote-document", body);

    public Task<QuoteAnalyticsDto> GetQuoteAnalyticsAsync(string? from = null, string? to = null)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(from)) qs.Add($"from={Uri.EscapeDataString(from)}");
        if (!string.IsNullOrWhiteSpace(to)) qs.Add($"to={Uri.EscapeDataString(to)}");
        var path = "/api/reports/quotes" + (qs.Count == 0 ? "" : "?" + string.Join('&', qs));
        return GetAsync<QuoteAnalyticsDto>(path);
    }

    public Task<PrintHistoryDto> GetPrintHistoryAsync(int limit = 50) =>
        GetAsync<PrintHistoryDto>($"/api/print-queue/history?limit={limit}");

    public Task<RepairBundlesDto> GetRepairBundlesAsync() => GetAsync<RepairBundlesDto>("/api/repair-bundles");

    public Task SaveRepairBundleAsync(object body) => PutAsync("/api/repair-bundles", body);

    public Task<EmailTemplatesDto> GetEmailTemplatesAsync() => GetAsync<EmailTemplatesDto>("/api/email-templates");

    public Task SaveEmailTemplatesAsync(object body) => PutAsync("/api/email-templates", body);

    public Task ConvertQuoteToTicketAsync(string jobId, long? depositCents = null, string? method = null) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/convert-ticket", new { depositCents, depositMethod = method });

    public Task SeedChecksAsync(string jobId, string templateKey = "general") =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/checks/seed", new { templateKey });

    public Task AddCheckAsync(string jobId, string label, string phase = "post") =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/checks/add", new { label, phase });

    public Task<ChecklistTemplatesDto> GetChecklistTemplatesAsync() => GetAsync<ChecklistTemplatesDto>("/api/checklist-templates");

    public Task<InventoryBrowseDto> BrowseInventoryAsync(
        string? q = null,
        string? model = null,
        bool lowOnly = false,
        int limit = 300,
        int offset = 0)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(q)) qs.Add($"q={Uri.EscapeDataString(q)}");
        if (!string.IsNullOrWhiteSpace(model)) qs.Add($"model={Uri.EscapeDataString(model)}");
        if (lowOnly) qs.Add("lowOnly=1");
        qs.Add($"limit={limit}");
        qs.Add($"offset={offset}");
        var path = "/api/inventory" + (qs.Count == 0 ? "" : "?" + string.Join('&', qs));
        return GetAsync<InventoryBrowseDto>(path);
    }

    public Task<CreatePartResponseDto> CreatePartAsync(object body) =>
        PostAsync<CreatePartResponseDto>("/api/parts", body);

    public Task PatchPartAsync(string id, object body) =>
        PatchAsync($"/api/parts/{Uri.EscapeDataString(id)}", body);

    public Task AdjustStockAsync(string partId, string kind, int qty, string? note = null) =>
        PostAsync($"/api/parts/{Uri.EscapeDataString(partId)}/stock", new { kind, qty, note });

    public Task<StorageLocationsDto> GetStorageLocationsAsync() =>
        GetAsync<StorageLocationsDto>("/api/storage-locations");

    public Task AssignPartLocationAsync(string partId, string? locationId) =>
        PostAsync($"/api/parts/{Uri.EscapeDataString(partId)}/location", new { locationId });

    public Task<SupplierListDto> GetSuppliersAsync() => GetAsync<SupplierListDto>("/api/suppliers");
    public Task SaveSupplierAsync(object body) => PostAsync("/api/suppliers", body);

    public Task<StocktakeSessionDto> StartStocktakeAsync() =>
        PostAsync<StocktakeSessionDto>("/api/stocktake/start", new { });

    public Task<StocktakeActiveDto> GetActiveStocktakeAsync() => GetAsync<StocktakeActiveDto>("/api/stocktake/active");

    public Task RecordStocktakeCountAsync(string sessionId, string partId, int countedQty) =>
        PostAsync($"/api/stocktake/{Uri.EscapeDataString(sessionId)}/count", new { partId, countedQty });

    public Task ApplyStocktakeAsync(string sessionId) =>
        PostAsync($"/api/stocktake/{Uri.EscapeDataString(sessionId)}/apply", new { });

    public Task<WhosNextDto> GetWhosNextAsync() => GetAsync<WhosNextDto>("/api/whos-next");
    public Task<PromiseLoadDto> GetPromiseLoadAsync(string date) => GetAsync<PromiseLoadDto>($"/api/promise-load?date={Uri.EscapeDataString(date)}");
    public Task<IntakeLookupDto> IntakeLookupAsync(string raw) => PostAsync<IntakeLookupDto>("/api/intake/lookup", new { raw });
    public Task<StatusLinkDto> CreateStatusLinkAsync(string jobId) => PostAsync<StatusLinkDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/status-link", new { });
    public Task<KnowledgeDto> GetKnowledgeAsync(string model) => GetAsync<KnowledgeDto>($"/api/models/knowledge?model={Uri.EscapeDataString(model)}");
    public Task<PartConflictsDto> GetPartConflictsAsync(string partId, string? model = null)
    {
        var path = $"/api/parts/{Uri.EscapeDataString(partId)}/conflicts";
        if (!string.IsNullOrWhiteSpace(model)) path += $"?model={Uri.EscapeDataString(model)}";
        return GetAsync<PartConflictsDto>(path);
    }
    public Task ReissueQuoteAsync(string jobId) => PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/reissue", new { });
    public Task<MarginDto> ExplainQuoteAsync(string jobId) => GetAsync<MarginDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/quote/explain");
    public Task<CashDriftDto> GetCashDriftAsync() => GetAsync<CashDriftDto>("/api/reports/cash-drift");
    public Task<HealthDetailDto> GetHealthDetailAsync() => GetAsync<HealthDetailDto>("/api/health/detail");

    public Task<HealthExportDto> ExportHealthDiagnosticsAsync() =>
        GetAsync<HealthExportDto>("/api/health/export");

    public Task SaveBusinessModeFullAsync(string operatingMode, object? modules = null) =>
        PutAsync("/api/business-mode", modules == null ? new { operatingMode } : new { operatingMode, modules });

    public Task CreateStorageLocationAsync(string code, string name, string kind = "store") =>
        PostAsync("/api/storage-locations", new { code, name, kind, active = true });
    public Task ExportFailoverAsync() => PostAsync("/api/failover/export", new { });
    public Task<PrintQueueResponseDto> GetPrintQueueAsync() => GetAsync<PrintQueueResponseDto>("/api/print-queue");

    public Task ClearPendingPrintsAsync() => PostAsync("/api/print-queue/clear-pending", new { });

    public Task EnqueuePrintAsync(string kind, string path, string label, string? jobId = null) =>
        PostAsync("/api/print-queue", new { kind, path, label, jobId });
    public Task MarkPrintAsync(string id, string action) => PostAsync($"/api/print-queue/{Uri.EscapeDataString(id)}/{action}", new { });
    public Task<SmsTemplatesDto> GetSmsTemplatesAsync() => GetAsync<SmsTemplatesDto>("/api/sms-templates");
    public Task SaveSmsTemplatesAsync(object body) => PutAsync("/api/sms-templates", body);
    public Task<HandoverScriptDto> GetHandoverScriptAsync() => GetAsync<HandoverScriptDto>("/api/handover-script");
    public Task<ShiftDto> GetShiftAsync(string kind) => GetAsync<ShiftDto>($"/api/shift/{kind}");
    public Task CompleteShiftAsync(string kind, IEnumerable<string> checkedSteps, string? note = null) =>
        PostAsync($"/api/shift/{kind}", new { @checked = checkedSteps, note });

    public Task<ExpressLanesDto> GetExpressLanesAsync() => GetAsync<ExpressLanesDto>("/api/express-lanes");
    public Task<PartsEtaBoardDto> GetPartsEtaBoardAsync() => GetAsync<PartsEtaBoardDto>("/api/parts-eta-board");
    public Task<HandoffsDto> GetHandoffsAsync(bool includeAcked = false) =>
        GetAsync<HandoffsDto>(includeAcked ? "/api/handoffs?all=1" : "/api/handoffs");
    public Task CreateHandoffAsync(string body, string? jobId = null) =>
        PostAsync("/api/handoffs", new { body, jobId });
    public Task AckHandoffAsync(string id) => PostAsync($"/api/handoffs/{Uri.EscapeDataString(id)}/ack", new { });
    public Task<UncollectedLadderDto> GetUncollectedLadderAsync() => GetAsync<UncollectedLadderDto>("/api/uncollected/ladder");
    public Task SendUncollectedStepAsync(string stepId) =>
        PostAsync($"/api/uncollected/ladder/{Uri.EscapeDataString(stepId)}/send", new { });
    public Task SetStorageFeeAsync(string jobId, bool enabled) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/storage-fee", new { enabled });
    public Task<CounterScriptsDto> GetCounterScriptsAsync() => GetAsync<CounterScriptsDto>("/api/counter-scripts");
    public Task<PhotoCompareDto> GetPhotoCompareAsync(string jobId) =>
        GetAsync<PhotoCompareDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/photo-compare");
    public Task<ReferralSourcesDto> GetReferralSourcesAsync() => GetAsync<ReferralSourcesDto>("/api/referral-sources");
    public Task<ReferralReportDto> GetReferralReportAsync(int days = 7) =>
        GetAsync<ReferralReportDto>($"/api/reports/referrals?days={days}");
    public Task<ShopSitesDto> GetShopsAsync() => GetAsync<ShopSitesDto>("/api/shops");
    public Task<DaySheetDto> GetDaySheetAsync() => GetAsync<DaySheetDto>("/api/day-sheet");
    public Task<TradeInToPartDto> ConvertTradeInToPartAsync(string id, string? sku = null) =>
        PostAsync<TradeInToPartDto>($"/api/trade-ins/{Uri.EscapeDataString(id)}/to-part", new { sku });

    public Task<SmsHealthDto> GetSmsHealthAsync() => GetAsync<SmsHealthDto>("/api/sms/health");
    public Task<JobSmsDto> GetJobSmsAsync(string jobId) =>
        GetAsync<JobSmsDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/sms");
    public Task SetLadderAutoAsync(bool enabled) => PutAsync("/api/ladder-auto", new { enabled });
    public Task RunLadderAutoAsync() => PostAsync("/api/ladder-auto/run", new { });
    public Task SetLadderOptOutAsync(string jobId, bool optOut) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/ladder-opt-out", new { optOut });
    public Task<PartsDigestDto> GetPartsDigestAsync() => GetAsync<PartsDigestDto>("/api/parts-eta/digest");
    public Task<CommissionReportDto> GetCommissionAsync(string from, string to) =>
        GetAsync<CommissionReportDto>($"/api/reports/commission?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");
    public Task<WeeklyReportDto> GetWeeklyReportAsync(int days = 7) =>
        GetAsync<WeeklyReportDto>($"/api/reports/weekly?days={days}");
    public Task<CustomerPortalDto> CreateCustomerPortalAsync(string jobId) =>
        PostAsync<CustomerPortalDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/customer-portal", new { });
    public Task<CustomerDisplayDto> CreateCustomerDisplayAsync(string jobId) =>
        PostAsync<CustomerDisplayDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/customer-display", new { });
    public Task ClearCustomerDisplayAsync(string jobId) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/customer-display/clear", new { });
    public Task<BackupListDto> GetBackupsAsync() => GetAsync<BackupListDto>("/api/backups");
    public Task<BackupScheduleDto> GetBackupScheduleAsync() => GetAsync<BackupScheduleDto>("/api/backup/schedule");
    public Task SaveBackupScheduleAsync(bool enabled, int everyHours, string copyToPath) =>
        PutAsync("/api/backup/schedule", new { enabled, everyHours, copyToPath });
    public Task RunBackupAsync() => PostAsync("/api/backups/run", new { });
    public Task CreateBackupNowAsync() => PostAsync("/api/admin/backup", new { });
    public Task RestoreTestAsync(string backupId) => PostAsync("/api/admin/restore-test", new { backupId });
    public Task<ClientUpdateDto> GetClientUpdateAsync(string clientVersion) =>
        GetAsync<ClientUpdateDto>($"/api/client-update?clientVersion={Uri.EscapeDataString(clientVersion)}");
    public Task<ShopFloorSettingsDto> GetShopFloorSettingsAsync() => GetAsync<ShopFloorSettingsDto>("/api/shop-floor/settings");
    public Task SaveShopFloorSettingsAsync(object body) => PutAsync("/api/shop-floor/settings", body);
    public Task RunCollectionAutoNudgeAsync() => PostAsync("/api/collection/auto-nudge", new { });
    public Task<RefurbAgeingDto> GetRefurbAgeingAsync() => GetAsync<RefurbAgeingDto>("/api/refurb/ageing");
    public Task DropRefurbPriceAsync(string unitId, long listCents, string? reason = null) =>
        PostAsync($"/api/refurbished/{Uri.EscapeDataString(unitId)}/price-drop", new { listCents, reason });
    public Task<SupplierBoardDto> GetSupplierBoardAsync() => GetAsync<SupplierBoardDto>("/api/supplier-orders/board");
    public Task ReceiveSupplierOrderAsync(string orderId, int qty) =>
        PostAsync($"/api/supplier-orders/{Uri.EscapeDataString(orderId)}/receive", new { qty });
    public Task<JobTimerDto> StartTimerAsync(string jobId) =>
        PostAsync<JobTimerDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/timers", new { });
    public Task TimerActionAsync(string timerId, string action) =>
        PostAsync($"/api/timers/{Uri.EscapeDataString(timerId)}/{Uri.EscapeDataString(action)}", new { });
    public Task AttachFamilyVisitAsync(string jobId, string customerId, string? visitId = null, string? label = null) =>
        PostAsync($"/api/jobs/{Uri.EscapeDataString(jobId)}/family-visit", new { customerId, visitId, label });
    public Task<FamilyVisitDto> GetFamilyVisitAsync(string jobId) =>
        GetAsync<FamilyVisitDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/family-visit");
    public Task<TrayAuditStartDto> StartTrayAuditAsync() => PostAsync<TrayAuditStartDto>("/api/tray-audits", new { });
    public Task<TrayAuditLatestDto> GetLatestTrayAuditAsync() => GetAsync<TrayAuditLatestDto>("/api/tray-audits/latest");
    public Task ScanTrayAuditAsync(string auditId, string? tray = null, string? jobNumber = null) =>
        PostAsync($"/api/tray-audits/{Uri.EscapeDataString(auditId)}/scan", new { tray, jobNumber });
    public Task<TrayAuditResultDto> FinishTrayAuditAsync(string auditId, string? note = null) =>
        PostAsync<TrayAuditResultDto>($"/api/tray-audits/{Uri.EscapeDataString(auditId)}/finish", new { note });
    public Task<CustomerLoyaltyDto> GetCustomerLoyaltyAsync(string customerId) =>
        GetAsync<CustomerLoyaltyDto>($"/api/customers/{Uri.EscapeDataString(customerId)}/loyalty");
    public Task AdjustLoyaltyAsync(string customerId, int points, string? note = null) =>
        PostAsync($"/api/customers/{Uri.EscapeDataString(customerId)}/loyalty", new { points, note });
    public Task ConvertLoyaltyAsync(string customerId, int points) =>
        PostAsync($"/api/customers/{Uri.EscapeDataString(customerId)}/loyalty/convert", new { points });
    public Task IssueStoreCreditAsync(string customerId, long amountCents, string? note = null) =>
        PostAsync("/api/store-credit", new { customerId, amountCents, note });
    public Task<RosterDto> GetRosterAsync(string? day = null) =>
        GetAsync<RosterDto>(string.IsNullOrWhiteSpace(day) ? "/api/roster" : $"/api/roster?day={Uri.EscapeDataString(day)}");
    public Task SetRosterAsync(string userId, string station, string? day = null, string? note = null) =>
        PutAsync("/api/roster", new { userId, station, day, note });
    public Task<MarketplaceDraftDto> MarketplaceDraftAsync(string unitId, string channel) =>
        PostAsync<MarketplaceDraftDto>($"/api/refurbished/{Uri.EscapeDataString(unitId)}/marketplace-draft", new { channel });
    public Task BatchPoLabelsAsync(string orderId) =>
        PostAsync($"/api/supplier-orders/{Uri.EscapeDataString(orderId)}/batch-labels", new { });
    public Task RunQuoteExpiryChaseAsync() => PostAsync("/api/quotes/expiry-chase", new { });
    public Task<BuybackQuoteDto> BuybackQuoteAsync(object body) =>
        PostAsync<BuybackQuoteDto>("/api/buyback/quote", body);
    public Task<BuybackGradesDto> GetBuybackGradesAsync() => GetAsync<BuybackGradesDto>("/api/buyback/grades");
    public Task<ShopStockDto> GetShopStockAsync() => GetAsync<ShopStockDto>("/api/shops/stock");
    public Task<PartRmasDto> GetPartRmasAsync() => GetAsync<PartRmasDto>("/api/part-rmas");
    public Task CreatePartRmaAsync(string partId, int qty, string reason, string? jobId = null) =>
        PostAsync("/api/part-rmas", new { partId, qty, reason, jobId });
    public Task ResolvePartRmaAsync(string id, string resolution) =>
        PostAsync($"/api/part-rmas/{Uri.EscapeDataString(id)}/resolve", new { resolution });
    public Task<TourDto> GetTourAsync() => GetAsync<TourDto>("/api/tour");
    public Task<DemoSeedDto> SeedDemoAsync() => PostAsync<DemoSeedDto>("/api/demo/seed", new { });

    public Task<GlobalSearchDto> SearchAsync(string q) =>
        GetAsync<GlobalSearchDto>($"/api/search?q={Uri.EscapeDataString(q ?? "")}");

    public Task<BusinessModeDto> GetBusinessModeAsync() =>
        GetAsync<BusinessModeDto>("/api/business-mode");

    public Task<BusinessModeDto> SaveBusinessModeAsync(string operatingMode) =>
        PutAsync<BusinessModeDto>("/api/business-mode", new { operatingMode });

    public Task<BusinessModeDto> SaveBusinessModeWithModulesAsync(string operatingMode, object modules) =>
        PutAsync<BusinessModeDto>("/api/business-mode", new { operatingMode, modules });

    public Task<ConsentListDto> GetJobConsentsAsync(string jobId) =>
        GetAsync<ConsentListDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/consents");

    public Task<ConsentCreateResultDto> CreateJobConsentAsync(
        string jobId,
        string consentType,
        string? method = "qr_web",
        string? deviceCategory = null,
        IEnumerable<string>? conditionFlags = null) =>
        PostAsync<ConsentCreateResultDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/consents", new
        {
            consentType,
            method,
            deviceCategory,
            conditionFlags = conditionFlags?.ToArray(),
        });

    /// <summary>
    /// Prefer Square Terminal SIGNATURE; server falls back to qr_web when Terminal is unavailable.
    /// POST /api/jobs/:id/consents/terminal
    /// </summary>
    public Task<TerminalConsentResultDto> RequestTerminalConsentAsync(
        string jobId,
        string consentType,
        string? deviceId = null,
        string? title = null,
        string? body = null,
        string? deviceCategory = null,
        IEnumerable<string>? conditionFlags = null) =>
        PostAsync<TerminalConsentResultDto>($"/api/jobs/{Uri.EscapeDataString(jobId)}/consents/terminal", new
        {
            consentType,
            deviceId,
            title,
            body,
            deviceCategory,
            conditionFlags = conditionFlags?.ToArray(),
        });

    /// <summary>Poll Square Terminal action and mark consent signed when COMPLETED.</summary>
    public Task<TerminalConsentSyncDto> SyncTerminalConsentAsync(string consentId) =>
        PostAsync<TerminalConsentSyncDto>($"/api/consents/{Uri.EscapeDataString(consentId)}/terminal-sync", new { });

    public Task CancelConsentAsync(string consentId) =>
        PostAsync($"/api/consents/{Uri.EscapeDataString(consentId)}/cancel", new { });

    /// <summary>
    /// Fallback LAN URL only. Prefer server-returned <c>signingUrl</c> from consent create
    /// (honours CUSTOMER_PUBLIC_URL for phones outside the workshop).
    /// </summary>
    public string ConsentSigningPageUrl(string signingToken) =>
        $"{BaseUrl.TrimEnd('/')}/consent/{Uri.EscapeDataString(signingToken)}";

    public Task<CustomerPortalStatusDto> GetCustomerPortalStatusAsync() =>
        GetAsync<CustomerPortalStatusDto>("/api/customer-portal");

    public Task<ConsentWarningListDto> GetConsentWarningsAsync(bool includeInactive = true) =>
        GetAsync<ConsentWarningListDto>($"/api/consent/warnings?includeInactive={(includeInactive ? "1" : "0")}");

    public Task<ConsentWarningSaveResultDto> SaveConsentWarningAsync(object body) =>
        PostAsync<ConsentWarningSaveResultDto>("/api/consent/warnings", body);

    public Task<ConsentWarningSaveResultDto> UpdateConsentWarningAsync(string id, object body) =>
        PutAsync<ConsentWarningSaveResultDto>($"/api/consent/warnings/{Uri.EscapeDataString(id)}", body);

    public Task DeactivateConsentWarningAsync(string id) =>
        DeleteAsync($"/api/consent/warnings/{Uri.EscapeDataString(id)}");

    public Task ConfirmPendingDepositAsync(string paymentId) =>
        PostAsync($"/api/payments/{Uri.EscapeDataString(paymentId)}/confirm-deposit", new { });

    public Task<CashRegisterSettingsDto> GetCashRegisterSettingsAsync() =>
        GetAsync<CashRegisterSettingsDto>("/api/cash-register/settings");

    public Task<CashRegisterSettingsDto> SaveCashRegisterSettingsAsync(bool required) =>
        PutAsync<CashRegisterSettingsDto>("/api/cash-register/settings", new { required });

    public Task<CashSessionResponseDto> GetCashRegisterSessionAsync() =>
        GetAsync<CashSessionResponseDto>("/api/cash-register/session");

    public Task<CashSessionDto> OpenCashRegisterAsync(long openingFloatCents, string? notes = null) =>
        PostAsync<CashSessionDto>("/api/cash-register/open", new { openingFloatCents, notes });

    public Task<CashMoveResultDto> MoveCashRegisterAsync(string kind, long amountCents, string? reason = null) =>
        PostAsync<CashMoveResultDto>("/api/cash-register/move", new { kind, amountCents, reason });

    public Task<CashSessionDto> CloseCashRegisterAsync(long countedCents, string? notes = null) =>
        PostAsync<CashSessionDto>("/api/cash-register/close", new { countedCents, notes });

    public Task<TrainingModeDto> GetTrainingModeAsync() =>
        GetAsync<TrainingModeDto>("/api/training-mode");

    public Task<TrainingModeDto> SaveTrainingModeAsync(object body) =>
        PutAsync<TrainingModeDto>("/api/training-mode", body);

    public Task<BreakEvenDashboardDto> GetBreakEvenAsync() =>
        GetAsync<BreakEvenDashboardDto>("/api/break-even");

    public Task<BreakEvenSaveResultDto> SaveBreakEvenAsync(object body) =>
        PutAsync<BreakEvenSaveResultDto>("/api/break-even", body);

    public Task<RetentionPolicyDto> GetRetentionPolicyAsync() =>
        GetAsync<RetentionPolicyDto>("/api/privacy/retention");

    public Task<RetentionPolicyDto> SaveRetentionPolicyAsync(object body) =>
        PutAsync<RetentionPolicyDto>("/api/privacy/retention", body);

    public Task<WebsiteIntegrationSettingsDto> GetWebsiteIntegrationAsync() =>
        GetAsync<WebsiteIntegrationSettingsDto>("/api/website-integration");

    public Task<WebsiteIntegrationSaveResultDto> SaveWebsiteIntegrationAsync(object body) =>
        PutAsync<WebsiteIntegrationSaveResultDto>("/api/website-integration", body);

    public Task<ApprovalsListDto> GetApprovalsAsync() =>
        GetAsync<ApprovalsListDto>("/api/approvals");

    public Task<ApprovalDecisionDto> DecideApprovalAsync(string id, string decision) =>
        PostAsync<ApprovalDecisionDto>($"/api/approvals/{Uri.EscapeDataString(id)}/decide", new { decision });

    public Task<ProfitReportDto> GetProfitReportAsync(string? from = null, string? to = null)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(from)) qs.Add($"from={Uri.EscapeDataString(from)}");
        if (!string.IsNullOrWhiteSpace(to)) qs.Add($"to={Uri.EscapeDataString(to)}");
        var path = "/api/reports/profit" + (qs.Count == 0 ? "" : "?" + string.Join('&', qs));
        return GetAsync<ProfitReportDto>(path);
    }

    public async Task<byte[]> DownloadBytesAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}{path}");
        ApplyAuth(request);
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadErrorAsync(response));
        return await response.Content.ReadAsByteArrayAsync();
    }

    private async Task<T> GetAsync<T>(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}{path}");
        ApplyAuth(request);
        try
        {
            using var response = await _http.SendAsync(request);
            IsOnline = true;
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException(await ReadErrorAsync(response));
            var json = await response.Content.ReadAsStringAsync();
            CacheWrite(path, json);
            return JsonSerializer.Deserialize<T>(json, JsonOptions)!;
        }
        catch (HttpRequestException)
        {
            IsOnline = false;
            Changed?.Invoke();
            var cached = CacheRead(path);
            if (cached is not null) return JsonSerializer.Deserialize<T>(cached, JsonOptions)!;
            throw new InvalidOperationException("The workshop server did not respond.");
        }
        catch (TaskCanceledException)
        {
            IsOnline = false;
            Changed?.Invoke();
            var cached = CacheRead(path);
            if (cached is not null) return JsonSerializer.Deserialize<T>(cached, JsonOptions)!;
            throw new InvalidOperationException("The workshop server did not respond.");
        }
    }

    private Task PostAsync(string path, object body, bool queueIfOffline = false, bool idempotent = false) =>
        PostAsync<object>(path, body, queueIfOffline, idempotent);

    private async Task<T> PostAsync<T>(string path, object body, bool queueIfOffline = false, bool idempotent = false)
    {
        var json = JsonSerializer.Serialize(body, JsonOptions);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}{path}")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        ApplyAuth(request);
        if (idempotent) request.Headers.TryAddWithoutValidation("idempotency-key", Guid.NewGuid().ToString());
        try
        {
            using var response = await _http.SendAsync(request);
            IsOnline = true;
            if (!response.IsSuccessStatusCode) throw await BuildApiExceptionAsync(response);
            if (typeof(T) == typeof(object) || response.StatusCode == System.Net.HttpStatusCode.NoContent)
                return default!;
            var text = await response.Content.ReadAsStringAsync();
            if (string.IsNullOrWhiteSpace(text)) return default!;
            return JsonSerializer.Deserialize<T>(text, JsonOptions)!;
        }
        catch (QuoteLabourRequiredException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            IsOnline = false;
            if (queueIfOffline && OfflineQueueStore.CanQueue("POST", path))
            {
                _offline.Enqueue("POST", path, json);
                Changed?.Invoke();
                return default!;
            }
            Changed?.Invoke();
            throw new InvalidOperationException("The workshop server did not respond. This action was not saved.");
        }
    }

    private Task PutAsync(string path, object body) => PutAsync<object>(path, body);

    private async Task<T> PutAsync<T>(string path, object body)
    {
        var json = JsonSerializer.Serialize(body, JsonOptions);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{BaseUrl}{path}")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        ApplyAuth(request);
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw await BuildApiExceptionAsync(response);
        if (typeof(T) == typeof(object) || response.StatusCode == System.Net.HttpStatusCode.NoContent)
            return default!;
        var text = await response.Content.ReadAsStringAsync();
        if (string.IsNullOrWhiteSpace(text)) return default!;
        return JsonSerializer.Deserialize<T>(text, JsonOptions)!;
    }

    private async Task DeleteAsync(string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"{BaseUrl}{path}");
        ApplyAuth(request);
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw await BuildApiExceptionAsync(response);
    }

    private async Task PatchAsync(string path, object body)
    {
        var json = JsonSerializer.Serialize(body, JsonPatchOptions);
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"{BaseUrl}{path}")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        ApplyAuth(request);
        using var response = await _http.SendAsync(request);
        if (!response.IsSuccessStatusCode) throw await BuildApiExceptionAsync(response);
    }

    private void ApplyAuth(HttpRequestMessage request)
    {
        var token = _settings.AccessToken;
        if (!string.IsNullOrWhiteSpace(token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private static async Task<Exception> BuildApiExceptionAsync(HttpResponseMessage response)
    {
        var status = (int)response.StatusCode;
        try
        {
            var text = await response.Content.ReadAsStringAsync();
            if (!string.IsNullOrWhiteSpace(text))
            {
                var detail = JsonSerializer.Deserialize<ApiErrorDetailDto>(text, JsonOptions);
                var message = string.IsNullOrWhiteSpace(detail?.Error)
                    ? $"The server rejected that ({status})."
                    : detail!.Error!;
                if (detail?.Code == "labour_required" ||
                    message.Contains("repair service", StringComparison.OrdinalIgnoreCase) ||
                    message.Contains("authorised labour", StringComparison.OrdinalIgnoreCase))
                {
                    return new QuoteLabourRequiredException(
                        message,
                        detail?.Barcode ?? "",
                        detail?.Choices ?? []);
                }
                return new ApiHttpException(status, message);
            }
        }
        catch { /* fall through */ }
        return new ApiHttpException(status, $"The server rejected that ({status}).");
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        var ex = await BuildApiExceptionAsync(response);
        return ex.Message;
    }

    private string CacheDir
    {
        get
        {
            var employee = _session.User?.Id ?? "_anon";
            return Path.Combine(AppSettingsStore.SettingsDirectory, "cache", SanitizeFolder(employee));
        }
    }

    private static string SanitizeFolder(string value)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            value = value.Replace(c, '_');
        return string.IsNullOrWhiteSpace(value) ? "_anon" : value;
    }

    /// <summary>Paths that may be served from offline cache (read-only operational lists).</summary>
    private static bool IsSafeOfflineCachePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        // Never cache auth, payments, financial reports, employee admin, or settings secrets.
        if (Regex.IsMatch(path, @"auth|payment|refund|pos|square|credit|cash|expense|owner|report|employee|user|role|backup|mfa|password|integration|secret|token", RegexOptions.IgnoreCase))
            return false;
        return path.StartsWith("/api/jobs", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/quotes", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/customers", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/inventory", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/parts", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/catalogue", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/catalog", StringComparison.OrdinalIgnoreCase);
    }

    private void CacheWrite(string path, string json)
    {
        if (_session.User is null || !IsSafeOfflineCachePath(path)) return;
        try
        {
            Directory.CreateDirectory(CacheDir);
            var file = Path.Combine(CacheDir, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path))) + ".json");
            File.WriteAllText(file, json);
        }
        catch { /* cache is best-effort */ }
    }

    private string? CacheRead(string path)
    {
        if (_session.User is null || !IsSafeOfflineCachePath(path)) return null;
        try
        {
            var file = Path.Combine(CacheDir, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path))) + ".json");
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch { return null; }
    }

    private void ClearReadCache()
    {
        try
        {
            var root = Path.Combine(AppSettingsStore.SettingsDirectory, "cache");
            if (!Directory.Exists(root)) return;
            // Clear current employee folder; also wipe legacy flat cache files.
            if (Directory.Exists(CacheDir))
                Directory.Delete(CacheDir, recursive: true);
            foreach (var file in Directory.EnumerateFiles(root, "*.json"))
            {
                try { File.Delete(file); } catch { /* best-effort */ }
            }
        }
        catch { /* best-effort */ }
    }
}
