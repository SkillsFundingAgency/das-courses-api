using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Domain.Interfaces;
using SFA.DAS.Courses.Infrastructure.Exceptions;

namespace SFA.DAS.Courses.Infrastructure.Api
{
    public class TeamsImportNotificationService : IImportNotificationService
    {
        private readonly IReportStore _reportStore;
        private readonly ITeamsWebhookClient _webhookClient;
        private readonly TeamsNotificationConfiguration _configuration;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<TeamsImportNotificationService> _logger;

        public TeamsImportNotificationService(
            IReportStore reportStore,
            ITeamsWebhookClient webhookClient,
            IOptions<TeamsNotificationConfiguration> options,
            TimeProvider timeProvider,
            ILogger<TeamsImportNotificationService> logger)
        {
            _reportStore = reportStore;
            _webhookClient = webhookClient;
            _configuration = options?.Value ?? new TeamsNotificationConfiguration();
            _timeProvider = timeProvider;
            _logger = logger;
        }

        public async Task NotifyValidationFailure(List<string> validationMessages, int daysSinceLastSuccessfulImport)
        {
            if (!_configuration.IsEnabled) return;

            var now = _timeProvider.GetUtcNow();
            var fileName = $"IfATE_Validation_Results_{now.ToFileTime()}.txt";
            var (reportUrl, reportStatus) = await TryUploadReport(validationMessages, fileName);

            var card = TeamsCardBuilder.BuildValidationFailureCard(
                _configuration,
                validationMessages.Count,
                daysSinceLastSuccessfulImport,
                now,
                reportUrl,
                reportStatus);

            try
            {
                await _webhookClient.Post(_configuration.WebhookUrl, card);
            }
            catch (Exception e)
            {
                // the webhook URL itself is never logged (it's a bearer secret); these fields are safe diagnostic context
                _logger.LogError(e,
                    "Failed to post the standards import validation alert to Teams. {ValidationMessageCount} validation message(s), report status {ReportStatus}, graph error {GraphErrorCode}, graph request {GraphRequestId}, response {ResponseBody}",
                    validationMessages.Count,
                    reportStatus,
                    (e as ImportNotificationException)?.GraphErrorCode,
                    (e as ImportNotificationException)?.GraphRequestId,
                    (e as ImportNotificationException)?.ResponseBody);
                throw;
            }
        }

        // an upload failure must not stop the alert being sent, the card falls back to having no link.
        // the returned status distinguishes "not configured" from "attempted and failed" so the card text is accurate.
        private async Task<(Uri ReportUrl, TeamsCardBuilder.ReportUploadStatus Status)> TryUploadReport(List<string> validationMessages, string fileName)
        {
            if (!_configuration.IsReportUploadConfigured)
            {
                // notifications are enabled (a webhook is configured) but the report store isn't - this is a misconfiguration,
                // not a normal mode, so it must be visible in the logs even though the alert still goes out
                _logger.LogWarning(
                    "Standards import validation notifications are enabled but the report store (SharePoint site/drive) is not configured. " +
                    "The Teams alert for {FileName} will be sent without a report link.",
                    fileName);

                return (null, TeamsCardBuilder.ReportUploadStatus.NotConfigured);
            }

            try
            {
                using var stream = new MemoryStream();
                await using (var writer = new StreamWriter(stream, Encoding.UTF8, leaveOpen: true))
                {
                    foreach (var message in validationMessages)
                    {
                        await writer.WriteLineAsync(message);
                    }
                }

                stream.Position = 0;
                var reportUrl = await _reportStore.Upload(stream, fileName);
                return (reportUrl, TeamsCardBuilder.ReportUploadStatus.Uploaded);
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "Failed to upload the standards import validation report {FileName}. Graph error {GraphErrorCode}, graph request {GraphRequestId}",
                    fileName,
                    (e as ImportNotificationException)?.GraphErrorCode,
                    (e as ImportNotificationException)?.GraphRequestId);

                return (null, TeamsCardBuilder.ReportUploadStatus.UploadFailed);
            }
        }
    }
}
