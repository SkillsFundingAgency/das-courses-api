using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Azure.Core;
using Microsoft.Extensions.Options;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Domain.Interfaces;
using SFA.DAS.Courses.Infrastructure.Exceptions;

namespace SFA.DAS.Courses.Infrastructure.Api
{
    public class SharePointReportStore : IReportStore
    {
        public const string GraphScope = "https://graph.microsoft.com/.default";
        public const string GraphBaseUrl = "https://graph.microsoft.com/v1.0/";

        private readonly HttpClient _httpClient;
        private readonly TokenCredential _credential;
        private readonly TeamsNotificationConfiguration _configuration;

        public SharePointReportStore(
            HttpClient httpClient,
            TokenCredential credential,
            IOptions<TeamsNotificationConfiguration> options)
        {
            _httpClient = httpClient;
            _credential = credential;
            _configuration = options?.Value ?? new TeamsNotificationConfiguration();
        }

        public async Task<Uri> Upload(Stream content, string fileName, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(content);
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

            if (!_configuration.IsReportUploadConfigured)
            {
                throw new ImportNotificationException("SharePoint site and drive are not configured.");
            }

            var token = await _credential.GetTokenAsync(new TokenRequestContext([GraphScope]), cancellationToken);

            using var request = new HttpRequestMessage(HttpMethod.Put, BuildUploadUrl(fileName))
            {
                Content = new StreamContent(content)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw await BuildUploadFailedException(response, cancellationToken);
            }

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            using var json = JsonDocument.Parse(responseBody);

            if (!json.RootElement.TryGetProperty("webUrl", out var webUrl)
                || !Uri.TryCreate(webUrl.GetString(), UriKind.Absolute, out var reportUrl))
            {
                throw new ImportNotificationException("SharePoint upload response did not contain a valid webUrl.");
            }

            return reportUrl;
        }

        // Graph returns a correlating request id header and a structured error body; both are safe to log
        // (no secrets) and help diagnose upload failures without needing to reproduce them
        private static async Task<ImportNotificationException> BuildUploadFailedException(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            var requestId = GetHeaderValue(response, "request-id") ?? GetHeaderValue(response, "client-request-id");
            string graphErrorCode = null;

            try
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (!string.IsNullOrWhiteSpace(body))
                {
                    using var errorJson = JsonDocument.Parse(body);
                    if (errorJson.RootElement.TryGetProperty("error", out var error)
                        && error.TryGetProperty("code", out var code))
                    {
                        graphErrorCode = code.GetString();
                    }
                }
            }
            catch (JsonException)
            {
                // the error body isn't guaranteed to be JSON (e.g. a gateway error page); fall back to the status code only
            }

            return new ImportNotificationException(
                $"SharePoint upload failed with {(int)response.StatusCode} {response.ReasonPhrase}.",
                graphErrorCode: graphErrorCode,
                graphRequestId: requestId);
        }

        private static string GetHeaderValue(HttpResponseMessage response, string headerName)
        {
            return response.Headers.TryGetValues(headerName, out var values) ? values.FirstOrDefault() : null;
        }

        private string BuildUploadUrl(string fileName)
        {
            var segments = (_configuration.FolderPath ?? string.Empty)
                .Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
                .Append(fileName)
                .Select(Uri.EscapeDataString);

            var path = string.Join("/", segments);

            // conflictBehavior=fail so an existing report is never overwritten
            return $"{GraphBaseUrl}sites/{Uri.EscapeDataString(_configuration.SiteId)}/drives/{Uri.EscapeDataString(_configuration.DriveId)}/root:/{path}:/content?@microsoft.graph.conflictBehavior=fail";
        }
    }
}
