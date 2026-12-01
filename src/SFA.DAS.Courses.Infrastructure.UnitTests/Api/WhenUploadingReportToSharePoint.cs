using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Azure.Core;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Infrastructure.Api;
using SFA.DAS.Courses.Infrastructure.Exceptions;
using SFA.DAS.Courses.Infrastructure.UnitTests.Helper;

namespace SFA.DAS.Courses.Infrastructure.UnitTests.Api
{
    [TestFixture]
    public class WhenUploadingReportToSharePoint
    {
        private const string WebUrl = "https://contoso.sharepoint.com/sites/das-alerts/Shared%20Documents/General/report.txt";

        private TeamsNotificationConfiguration _config;
        private Mock<TokenCredential> _credential;

        [SetUp]
        public void SetUp()
        {
            _config = new TeamsNotificationConfiguration
            {
                SiteId = "contoso.sharepoint.com,site-guid,web-guid",
                DriveId = "b!drive-id",
                FolderPath = "General/IfATE Validation Reports/PROD"
            };

            _credential = new Mock<TokenCredential>();
            _credential
                .Setup(c => c.GetTokenAsync(It.IsAny<TokenRequestContext>(), It.IsAny<CancellationToken>()))
                .Returns(new ValueTask<AccessToken>(new AccessToken("graph-token", DateTimeOffset.UtcNow.AddHours(1))));
        }

        [Test]
        public async Task Then_The_File_Is_Put_To_The_Configured_Folder_And_The_Web_Url_Is_Returned()
        {
            var handler = new RecordingHttpMessageHandler(() => Ok($"{{\"webUrl\":\"{WebUrl}\"}}"));
            var sut = CreateSut(handler);

            var result = await sut.Upload(Stream("E1001 error"), "report 1.txt");

            result.Should().Be(new Uri(WebUrl));
            var request = handler.Requests.Should().ContainSingle().Subject;
            request.Method.Should().Be(HttpMethod.Put);
            request.Authorization.Should().Be("Bearer graph-token");
            request.Body.Should().Be("E1001 error");
            request.Uri.AbsoluteUri.Should().Be(
                "https://graph.microsoft.com/v1.0/sites/contoso.sharepoint.com%2Csite-guid%2Cweb-guid/drives/b%21drive-id/root:/General/IfATE%20Validation%20Reports/PROD/report%201.txt:/content?@microsoft.graph.conflictBehavior=fail");
        }

        [Test]
        public async Task Then_The_Token_Is_Requested_For_The_Graph_Scope()
        {
            var handler = new RecordingHttpMessageHandler(() => Ok($"{{\"webUrl\":\"{WebUrl}\"}}"));

            await CreateSut(handler).Upload(Stream("x"), "report.txt");

            _credential.Verify(c => c.GetTokenAsync(
                It.Is<TokenRequestContext>(t => t.Scopes.Length == 1 && t.Scopes[0] == "https://graph.microsoft.com/.default"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Test]
        public async Task Then_An_Empty_Folder_Path_Uploads_To_The_Drive_Root()
        {
            _config.FolderPath = null;
            var handler = new RecordingHttpMessageHandler(() => Ok($"{{\"webUrl\":\"{WebUrl}\"}}"));

            await CreateSut(handler).Upload(Stream("x"), "report.txt");

            handler.Requests[0].Uri.AbsoluteUri.Should().Contain("/root:/report.txt:/content");
        }

        [TestCase(HttpStatusCode.Forbidden)]
        [TestCase(HttpStatusCode.Conflict)]
        [TestCase(HttpStatusCode.InternalServerError)]
        public async Task Then_A_Failed_Response_Throws(HttpStatusCode statusCode)
        {
            var sut = CreateSut(new RecordingHttpMessageHandler(statusCode));

            var act = () => sut.Upload(Stream("x"), "report.txt");

            await act.Should().ThrowAsync<ImportNotificationException>().WithMessage($"*{(int)statusCode}*");
        }

        [TestCase("{}")]
        [TestCase("{\"webUrl\":\"not a url\"}")]
        public async Task Then_A_Response_Without_A_Valid_Web_Url_Throws(string responseBody)
        {
            var sut = CreateSut(new RecordingHttpMessageHandler(() => Ok(responseBody)));

            var act = () => sut.Upload(Stream("x"), "report.txt");

            await act.Should().ThrowAsync<ImportNotificationException>().WithMessage("*webUrl*");
        }

        [Test]
        public async Task Then_Missing_Site_Configuration_Throws_Without_Calling_Graph()
        {
            _config.SiteId = null;
            var handler = new RecordingHttpMessageHandler();
            var sut = CreateSut(handler);

            var act = () => sut.Upload(Stream("x"), "report.txt");

            await act.Should().ThrowAsync<ImportNotificationException>();
            handler.Requests.Should().BeEmpty();
        }

        [Test]
        public async Task Then_The_Graph_Error_Code_And_Request_Id_Are_Captured_For_Diagnostics()
        {
            var handler = new RecordingHttpMessageHandler(() => Forbidden());
            var sut = CreateSut(handler);

            var act = () => sut.Upload(Stream("x"), "report.txt");

            var exception = (await act.Should().ThrowAsync<ImportNotificationException>()).Subject.Should().ContainSingle().Subject;
            exception.GraphErrorCode.Should().Be("accessDenied");
            exception.GraphRequestId.Should().Be("11111111-2222-3333-4444-555555555555");
        }

        private SharePointReportStore CreateSut(HttpMessageHandler handler)
        {
            return new SharePointReportStore(new HttpClient(handler), _credential.Object, Options.Create(_config));
        }

        private static HttpResponseMessage Ok(string json)
        {
            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        }

        private static HttpResponseMessage Forbidden()
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("{\"error\":{\"code\":\"accessDenied\",\"message\":\"Access denied\"}}", Encoding.UTF8, "application/json")
            };
            response.Headers.Add("request-id", "11111111-2222-3333-4444-555555555555");
            return response;
        }

        private static MemoryStream Stream(string text) => new(Encoding.UTF8.GetBytes(text));
    }
}
