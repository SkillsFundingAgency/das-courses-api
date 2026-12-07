namespace SFA.DAS.Courses.Domain.Configuration
{
    public class TeamsNotificationConfiguration
    {
        public string WebhookUrl { get; set; }
        public string SiteId { get; set; }
        public string DriveId { get; set; }
        public string FolderPath { get; set; }
        public string AlertUserId { get; set; }
        public string AlertUserDisplayName { get; set; }

        // Used when SharePoint is hosted in a tenant different from the API.
        public string SharePointTenantId { get; set; }
        public string SharePointClientId { get; set; }
        public SharePointClientSecretConfiguration SharePointClientSecretConfiguration { get; set; }

        public bool IsEnabled => !string.IsNullOrWhiteSpace(WebhookUrl);

        public bool IsReportUploadConfigured =>
            !string.IsNullOrWhiteSpace(SiteId) && !string.IsNullOrWhiteSpace(DriveId);

        public bool HasUserMention =>
            !string.IsNullOrWhiteSpace(AlertUserId) && !string.IsNullOrWhiteSpace(AlertUserDisplayName);
    }
}
