using System.Net;
using Microsoft.Net.Http.Headers;
using soft.square.net.WebApi.Contracts.Runs;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modularity;
using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Security;

/// <summary>
/// <see cref="IRunRecordAccess"/> over HTTP, whichever pool the record's module is in: it asks that module as the
/// current caller (their bearer token, their tenant), so this host decides nothing about a record and holds no
/// credential that could. The address is <c>Runs:RecordCheckBaseUrl</c>, else <c>Lookups:RemoteBaseUrl</c>: one that
/// reaches every pool. Without one, nobody sees a run this way. Only 204 counts as yes.
/// </summary>
internal sealed class RunRecordAccess(IHttpClientFactory clients, IHttpContextAccessor accessor, ITenantContext tenant,
    IConfiguration configuration, IOptions<ModuleRuntimeOptions> options, ILogger<RunRecordAccess> log) : IRunRecordAccess
{
    public const string HttpClientName = "run-records";
    public const string BaseUrlSetting = "Runs:RecordCheckBaseUrl";

    public async Task<bool> MayViewRunAsync(RunRecordRef record, string runId, CancellationToken ct = default)
    {
        if (!record.IsValid || !RunRecordRef.IsSafeId(runId)) return false;
        var http = accessor.HttpContext;
        if (http?.User.Identity?.IsAuthenticated != true || tenant.TenantId is not { } tenantId) return false;
        var authorization = http.Request.Headers.Authorization.ToString();
        if (authorization.Length == 0) return false;

        var baseUrl = configuration[BaseUrlSetting] is { Length: > 0 } own ? own : configuration["Lookups:RemoteBaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            log.LogWarning("{Setting} is not set: nobody can see a run through its record", BaseUrlSetting);
            return false;
        }

        var address = $"{options.Value.RoutePrefix.Trim('/')}/{Uri.EscapeDataString(record.Module)}/" +
                      IRunRecordAccess.Path(record.Type, record.Id, runId);
        using var message = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(baseUrl.TrimEnd('/') + "/"), address));
        message.Headers.TryAddWithoutValidation(HeaderNames.Authorization, authorization);
        message.Headers.TryAddWithoutValidation(TenancyNames.Header, tenantId);

        try
        {
            using var response = await clients.CreateClient(HttpClientName).SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
            if (response.StatusCode == HttpStatusCode.NoContent) return true;
            if (response.StatusCode is not (HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized))
                log.LogWarning("Module {Module} answered {Status} to a run check of tenant {Tenant}", record.Module, (int)response.StatusCode, tenantId);
            return false;
        }
        catch (Exception e) when (e is HttpRequestException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            log.LogWarning(e, "Module {Module} could not be asked about a run of tenant {Tenant}", record.Module, tenantId);
            return false;
        }
    }
}
