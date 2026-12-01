using System;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using NUnit.Framework;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Infrastructure.Api;

namespace SFA.DAS.Courses.Infrastructure.UnitTests.Api
{
    [TestFixture]
    public class WhenBuildingTeamsValidationFailureCard
    {
        private static readonly DateTimeOffset Timestamp = new(2026, 11, 13, 9, 30, 0, TimeSpan.Zero);
        private static readonly Uri ReportUrl = new("https://contoso.sharepoint.com/sites/das-alerts/Shared%20Documents/report.txt");

        private TeamsNotificationConfiguration _config;

        [SetUp]
        public void SetUp()
        {
            _config = new TeamsNotificationConfiguration
            {
                AlertUserId = "00000000-0000-0000-0000-000000000001",
                AlertUserDisplayName = "Jane Smith"
            };
        }

        [Test]
        public void Then_The_Payload_Is_An_Adaptive_Card_Attachment()
        {
            var card = Build(ReportUrl);

            card.RootElement.GetProperty("type").GetString().Should().Be("message");
            var attachment = card.RootElement.GetProperty("attachments")[0];
            attachment.GetProperty("contentType").GetString().Should().Be("application/vnd.microsoft.card.adaptive");
            attachment.GetProperty("contentUrl").ValueKind.Should().Be(JsonValueKind.Null);
            var content = attachment.GetProperty("content");
            content.GetProperty("type").GetString().Should().Be("AdaptiveCard");
            content.GetProperty("version").GetString().Should().Be("1.5");
            content.GetProperty("$schema").GetString().Should().Be("https://adaptivecards.io/schemas/adaptive-card.json");
        }

        [Test]
        public void Then_The_Mention_Text_Matches_The_Mention_Entity()
        {
            var content = Content(Build(ReportUrl));

            var text = content.GetProperty("body")[0].GetProperty("text").GetString();
            var entity = content.GetProperty("msteams").GetProperty("entities")[0];

            text.Should().StartWith("<at>Jane Smith</at> ");
            entity.GetProperty("type").GetString().Should().Be("mention");
            entity.GetProperty("text").GetString().Should().Be("<at>Jane Smith</at>");
            entity.GetProperty("mentioned").GetProperty("id").GetString().Should().Be(_config.AlertUserId);
            entity.GetProperty("mentioned").GetProperty("name").GetString().Should().Be("Jane Smith");
        }

        [Test]
        public void Then_Angle_Brackets_Are_Removed_From_The_Mention_Name()
        {
            _config.AlertUserDisplayName = "Jane <Smith>";

            var content = Content(Build(ReportUrl));

            content.GetProperty("body")[0].GetProperty("text").GetString().Should().StartWith("<at>Jane Smith</at> ");
            content.GetProperty("msteams").GetProperty("entities")[0]
                .GetProperty("text").GetString().Should().Be("<at>Jane Smith</at>");
        }

        [TestCase(null, null)]
        [TestCase("", "Jane Smith")]
        [TestCase("00000000-0000-0000-0000-000000000001", " ")]
        public void Then_No_Mention_Is_Added_When_User_Is_Not_Fully_Configured(string userId, string displayName)
        {
            _config.AlertUserId = userId;
            _config.AlertUserDisplayName = displayName;

            var content = Content(Build(ReportUrl));

            content.TryGetProperty("msteams", out _).Should().BeFalse();
            content.GetProperty("body")[0].GetProperty("text").GetString().Should().NotContain("<at>");
        }

        [Test]
        public void Then_The_Report_Is_Linked_With_An_Open_Url_Action()
        {
            var content = Content(Build(ReportUrl));

            var action = content.GetProperty("actions")[0];
            action.GetProperty("type").GetString().Should().Be("Action.OpenUrl");
            action.GetProperty("url").GetString().Should().Be(ReportUrl.AbsoluteUri);
        }

        [Test]
        public void Then_There_Is_No_Action_And_A_Fallback_Message_When_There_Is_No_Report_Url()
        {
            var content = Content(Build(null, TeamsCardBuilder.ReportUploadStatus.UploadFailed));

            content.TryGetProperty("actions", out _).Should().BeFalse();
            var texts = content.GetProperty("body").EnumerateArray()
                .Where(e => e.TryGetProperty("text", out _))
                .Select(e => e.GetProperty("text").GetString());
            texts.Should().Contain(t => t.Contains("could not be uploaded"));
        }

        [Test]
        public void Then_The_Fallback_Message_Distinguishes_Not_Configured_From_Upload_Failed()
        {
            var content = Content(Build(null, TeamsCardBuilder.ReportUploadStatus.NotConfigured));

            var texts = content.GetProperty("body").EnumerateArray()
                .Where(e => e.TryGetProperty("text", out _))
                .Select(e => e.GetProperty("text").GetString())
                .ToList();

            texts.Should().Contain(t => t.Contains("not configured"));
            texts.Should().NotContain(t => t.Contains("could not be uploaded"));
        }

        [Test]
        public void Then_The_Facts_Include_The_Message_Count_And_Days_Since_Last_Import()
        {
            var content = Content(Build(ReportUrl));

            var facts = content.GetProperty("body")[1].GetProperty("facts").EnumerateArray()
                .ToDictionary(f => f.GetProperty("title").GetString(), f => f.GetProperty("value").GetString());

            facts["Validation messages"].Should().Be("7");
            facts["Days since last successful import"].Should().Be("3");
            content.GetProperty("body")[0].GetProperty("text").GetString().Should().Contain("3 day(s) ago");
        }

        private JsonDocument Build(Uri reportUrl, TeamsCardBuilder.ReportUploadStatus reportStatus = TeamsCardBuilder.ReportUploadStatus.Uploaded)
        {
            var card = TeamsCardBuilder.BuildValidationFailureCard(_config, 7, 3, Timestamp, reportUrl, reportStatus);
            return JsonDocument.Parse(JsonSerializer.Serialize(card));
        }

        private static JsonElement Content(JsonDocument card)
        {
            return card.RootElement.GetProperty("attachments")[0].GetProperty("content");
        }
    }
}
