using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using SFA.DAS.Courses.Api.AppStart;
using SFA.DAS.Courses.Domain.Configuration;
using SFA.DAS.Courses.Domain.Interfaces;
using SFA.DAS.Courses.Infrastructure.Api;
using SFA.DAS.Courses.Infrastructure.Exceptions;

namespace SFA.DAS.Courses.Api.UnitTests.AppStart
{
    [TestFixture]
    public class WhenRegisteringTeamsNotification
    {
        private CountingHandler _handler;
        private ServiceProvider _provider;

        [SetUp]
        public void SetUp()
        {
            _handler = new CountingHandler();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IOptions<TeamsNotificationConfiguration>>(Options.Create(new TeamsNotificationConfiguration
            {
                WebhookUrl = "https://webhook.example/invoke?sig=secret"
            }));
            services.AddTeamsNotification();
            services.AddHttpClient(nameof(ITeamsWebhookClient)).ConfigurePrimaryHttpMessageHandler(() => _handler);

            _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        }

        [TearDown]
        public void TearDown() => _provider.Dispose();

        [Test]
        public void Then_The_Notification_Service_Can_Be_Resolved()
        {
            using var scope = _provider.CreateScope();

            scope.ServiceProvider.GetRequiredService<IImportNotificationService>()
                .Should().BeOfType<TeamsImportNotificationService>();
        }

        [TestCase(HttpStatusCode.ServiceUnavailable)]
        [TestCase(HttpStatusCode.TooManyRequests)]
        [TestCase(HttpStatusCode.BadRequest)]
        public async Task Then_A_Failed_Webhook_Post_Is_Attempted_Once_And_Not_Retried(HttpStatusCode statusCode)
        {
            _handler.Responses.Enqueue(statusCode);
            using var scope = _provider.CreateScope();

            var act = () => scope.ServiceProvider.GetRequiredService<ITeamsWebhookClient>()
                .Post("https://webhook.example/invoke?sig=secret", new { type = "message" });

            await act.Should().ThrowAsync<ImportNotificationException>();
            _handler.CallCount.Should().Be(1);
        }

        private class CountingHandler : HttpMessageHandler
        {
            public Queue<HttpStatusCode> Responses { get; } = new();
            public int CallCount { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                CallCount++;
                return Task.FromResult(new HttpResponseMessage(Responses.Dequeue()));
            }
        }
    }
}
