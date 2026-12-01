using System;
using System.Collections.Generic;
using SFA.DAS.Courses.Domain.Configuration;

namespace SFA.DAS.Courses.Infrastructure.Api
{
    public static class TeamsCardBuilder
    {
        public const string AdaptiveCardContentType = "application/vnd.microsoft.card.adaptive";

        // distinguishes "we tried to upload and it failed" from "upload wasn't attempted because it isn't configured",
        // so the fallback card text doesn't claim a failure was logged when there wasn't one
        public enum ReportUploadStatus
        {
            Uploaded,
            UploadFailed,
            NotConfigured
        }

        public static object BuildValidationFailureCard(
            TeamsNotificationConfiguration configuration,
            int validationMessageCount,
            int daysSinceLastSuccessfulImport,
            DateTimeOffset timestamp,
            Uri reportUrl,
            ReportUploadStatus reportStatus)
        {
            var mentionName = SanitiseMentionName(configuration.AlertUserDisplayName);
            var hasMention = configuration.HasUserMention && !string.IsNullOrWhiteSpace(mentionName);
            var mentionText = $"<at>{mentionName}</at>";

            var summary = $"The standards import from IfATE failed validation. The last successful import was {daysSinceLastSuccessfulImport} day(s) ago.";

            var body = new List<object>
            {
                new
                {
                    type = "TextBlock",
                    text = hasMention ? $"{mentionText} {summary}" : summary,
                    weight = "bolder",
                    wrap = true
                },
                new
                {
                    type = "FactSet",
                    facts = new List<object>
                    {
                        new { title = "Timestamp", value = timestamp.UtcDateTime.ToString("f") + " (UTC)" },
                        new { title = "Validation messages", value = validationMessageCount.ToString() },
                        new { title = "Days since last successful import", value = daysSinceLastSuccessfulImport.ToString() }
                    }
                }
            };

            var content = new Dictionary<string, object>
            {
                ["$schema"] = "https://adaptivecards.io/schemas/adaptive-card.json",
                ["type"] = "AdaptiveCard",
                ["version"] = "1.5",
                ["body"] = body
            };

            if (reportUrl != null)
            {
                content["actions"] = new List<object>
                {
                    new
                    {
                        type = "Action.OpenUrl",
                        title = "Open validation report",
                        url = reportUrl.AbsoluteUri
                    }
                };
            }
            else
            {
                body.Add(new
                {
                    type = "TextBlock",
                    text = reportStatus == ReportUploadStatus.NotConfigured
                        ? "The validation report was not uploaded because the report store is not configured. See the application logs for the validation messages."
                        : "The validation report could not be uploaded. See the application logs for the validation messages.",
                    wrap = true
                });
            }

            if (hasMention)
            {
                content["msteams"] = new
                {
                    entities = new List<object>
                    {
                        new
                        {
                            type = "mention",
                            text = mentionText,
                            mentioned = new
                            {
                                id = configuration.AlertUserId,
                                name = mentionName
                            }
                        }
                    }
                };
            }

            return new
            {
                type = "message",
                attachments = new List<object>
                {
                    new
                    {
                        contentType = AdaptiveCardContentType,
                        contentUrl = (string)null,
                        content
                    }
                }
            };
        }

        // the display name is embedded in <at></at> markup so it cannot contain angle brackets
        private static string SanitiseMentionName(string displayName)
        {
            return displayName?.Replace("<", string.Empty).Replace(">", string.Empty).Trim();
        }
    }
}
