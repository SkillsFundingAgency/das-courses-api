using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using FluentAssertions;
using NUnit.Framework;
using SFA.DAS.Courses.Infrastructure.Api;
using SFA.DAS.Courses.Infrastructure.Exceptions;
using SFA.DAS.Courses.Infrastructure.UnitTests.Helper;

namespace SFA.DAS.Courses.Infrastructure.UnitTests.Api
{
    [TestFixture]
    public class WhenPostingToTeamsWebhook
    {
        private const string WebhookUrl = "https://prod.environment.api.powerplatform.com/workflows/abc/triggers/manual/paths/invoke?sig=super-secret";

        [Test]
        public async Task Then_The_Payload_Is_Posted_As_Json_To_The_Webhook_Url()
        {
            var handler = new RecordingHttpMessageHandler(HttpStatusCode.Accepted);
            var sut = new TeamsWebhookClient(new HttpClient(handler));

            await sut.Post(WebhookUrl, new { type = "message" });

            var request = handler.Requests.Should().ContainSingle().Subject;
            request.Method.Should().Be(HttpMethod.Post);
            request.Uri.AbsoluteUri.Should().Be(WebhookUrl);
            request.ContentType.Should().Be("application/json");
            request.Body.Should().Be("{\"type\":\"message\"}");
        }

        [TestCase(HttpStatusCode.BadRequest)]
        [TestCase(HttpStatusCode.TooManyRequests)]
        [TestCase(HttpStatusCode.BadGateway)]
        public async Task Then_A_Failed_Response_Throws_Without_Leaking_The_Webhook_Url(HttpStatusCode statusCode)
        {
            var sut = new TeamsWebhookClient(new HttpClient(new RecordingHttpMessageHandler(statusCode)));

            var act = () => sut.Post(WebhookUrl, new { type = "message" });

            var exception = (await act.Should().ThrowAsync<ImportNotificationException>()).Subject.Should().ContainSingle().Subject;
            exception.Message.Should().Contain(((int)statusCode).ToString());
            exception.Message.Should().NotContain("super-secret");
        }

        [Test]
        public async Task Then_A_Missing_Webhook_Url_Throws()
        {
            var sut = new TeamsWebhookClient(new HttpClient(new RecordingHttpMessageHandler()));

            var act = () => sut.Post(" ", new { type = "message" });

            await act.Should().ThrowAsync<ArgumentException>();
        }

        [Test]
        public async Task Then_A_Missing_Payload_Throws()
        {
            var sut = new TeamsWebhookClient(new HttpClient(new RecordingHttpMessageHandler()));

            var act = () => sut.Post(WebhookUrl, null);

            await act.Should().ThrowAsync<ArgumentNullException>();
        }
    }
}
