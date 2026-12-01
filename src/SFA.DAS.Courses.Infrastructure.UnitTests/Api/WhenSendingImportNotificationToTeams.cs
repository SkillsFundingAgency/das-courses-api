using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Domain.Interfaces;
using SFA.DAS.Courses.Infrastructure.Api;
using SFA.DAS.Courses.Infrastructure.Exceptions;
using SFA.DAS.Courses.Infrastructure.UnitTests.Helper;

namespace SFA.DAS.Courses.Infrastructure.UnitTests.Api
{
    [TestFixture]
    public class WhenSendingImportNotificationToTeams
    {
        private static readonly Uri ReportUrl = new("https://contoso.sharepoint.com/sites/das-alerts/report.txt");

        private TeamsNotificationConfiguration _config;
        private Mock<IReportStore> _reportStore;
        private Mock<ITeamsWebhookClient> _webhookClient;
        private FakeLogger<TeamsImportNotificationService> _logger;
        private object _postedCard;

        [SetUp]
        public void SetUp()
        {
            _config = new TeamsNotificationConfiguration
            {
                WebhookUrl = "https://webhook.example/secret",
                SiteId = "site",
                DriveId = "drive",
                AlertUserId = "user-id",
                AlertUserDisplayName = "Jane Smith"
            };

            _reportStore = new Mock<IReportStore>();
            _webhookClient = new Mock<ITeamsWebhookClient>();
            _logger = new FakeLogger<TeamsImportNotificationService>();
            _postedCard = null;

            _webhookClient
                .Setup(c => c.Post(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
                .Callback<string, object, CancellationToken>((_, card, _) => _postedCard = card)
                .Returns(Task.CompletedTask);
        }

        [Test]
        public async Task Then_Nothing_Is_Sent_When_The_Webhook_Is_Not_Configured()
        {
            _config.WebhookUrl = null;

            await CreateSut().NotifyValidationFailure(new List<string> { "E1001" }, 2);

            _reportStore.Verify(r => r.Upload(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _webhookClient.Verify(c => c.Post(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Test]
        public async Task Then_The_Report_Is_Uploaded_Once_With_All_Messages_And_The_Card_Is_Posted()
        {
            string uploadedFileName = null;
            string uploadedText = null;
            _reportStore
                .Setup(r => r.Upload(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<Stream, string, CancellationToken>((stream, name, _) =>
                {
                    uploadedFileName = name;
                    uploadedText = new StreamReader(stream, Encoding.UTF8).ReadToEnd();
                })
                .ReturnsAsync(ReportUrl);

            await CreateSut().NotifyValidationFailure(new List<string> { "E1001 first", "W1001 second" }, 2);

            uploadedFileName.Should().StartWith("IfATE_Validation_Results_").And.EndWith(".txt");
            uploadedText.Should().Contain("E1001 first").And.Contain("W1001 second");
            _reportStore.Verify(r => r.Upload(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _webhookClient.Verify(c => c.Post(_config.WebhookUrl, It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
            System.Text.Json.JsonSerializer.Serialize(_postedCard).Should().Contain(ReportUrl.AbsoluteUri);
        }

        [Test]
        public async Task Then_The_Card_Is_Still_Posted_Without_A_Link_When_The_Upload_Fails()
        {
            var uploadException = new ImportNotificationException("SharePoint upload failed with 403 Forbidden.", graphErrorCode: "accessDenied", graphRequestId: "req-123");
            _reportStore
                .Setup(r => r.Upload(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(uploadException);

            await CreateSut().NotifyValidationFailure(new List<string> { "E1001" }, 2);

            _webhookClient.Verify(c => c.Post(_config.WebhookUrl, It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);
            var json = System.Text.Json.JsonSerializer.Serialize(_postedCard);
            json.Should().Contain("could not be uploaded").And.NotContain("Action.OpenUrl");

            // the upload failure, including the Graph error code/request id, must be logged for diagnosis
            var errorEntry = _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error).Subject;
            errorEntry.Exception.Should().Be(uploadException);
            errorEntry.Message.Should().Contain("accessDenied").And.Contain("req-123");
        }

        [Test]
        public async Task Then_The_Upload_Is_Skipped_With_A_Logged_Warning_When_Sharepoint_Is_Not_Configured()
        {
            _config.SiteId = null;

            await CreateSut().NotifyValidationFailure(new List<string> { "E1001" }, 2);

            _reportStore.Verify(r => r.Upload(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _webhookClient.Verify(c => c.Post(_config.WebhookUrl, It.IsAny<object>(), It.IsAny<CancellationToken>()), Times.Once);

            // skipping the upload while notifications are enabled is a misconfiguration and must be visible in the logs
            _logger.Entries.Should().Contain(e => e.Level == LogLevel.Warning && e.Message.Contains("not configured"));

            // the card text must say "not configured", not imply an upload was attempted and failed
            var json = System.Text.Json.JsonSerializer.Serialize(_postedCard);
            json.Should().Contain("not configured").And.NotContain("could not be uploaded");
        }

        [Test]
        public async Task Then_A_Webhook_Failure_Is_Logged_With_Diagnostics_And_Thrown_To_The_Caller()
        {
            var webhookException = new InvalidOperationException("webhook failed");
            _webhookClient
                .Setup(c => c.Post(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
                .Returns(Task.FromException(webhookException));

            var act = () => CreateSut().NotifyValidationFailure(new List<string> { "E1001" }, 2);

            await act.Should().ThrowAsync<InvalidOperationException>();

            var errorEntry = _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error).Subject;
            errorEntry.Exception.Should().Be(webhookException);
            errorEntry.Message.Should().NotContain(_config.WebhookUrl);
        }

        private TeamsImportNotificationService CreateSut()
        {
            return new TeamsImportNotificationService(
                _reportStore.Object,
                _webhookClient.Object,
                Options.Create(_config),
                TimeProvider.System,
                _logger);
        }
    }
}
