using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Azure.Core;
using Azure.Identity;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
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
        private TeamsNotificationConfiguration _configuration;

        [SetUp]
        public void SetUp()
        {
            _handler = new CountingHandler();
            _configuration = new TeamsNotificationConfiguration
            {
                WebhookUrl = "https://webhook.example/invoke?sig=secret"
            };

            _provider = BuildProvider(stubSharePointCredential: true);
        }

        // a stubbed credential keeps tests that don't exercise credential selection from constructing a real DefaultAzureCredential
        private ServiceProvider BuildProvider(bool stubSharePointCredential)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IOptions<TeamsNotificationConfiguration>>(Options.Create(_configuration));

            if (stubSharePointCredential)
            {
                services.AddKeyedSingleton(AddServiceRegistrationExtension.SharePointCredentialKey, new Mock<TokenCredential>().Object);
            }

            services.AddTeamsNotification();
            services.AddHttpClient(nameof(ITeamsWebhookClient)).ConfigurePrimaryHttpMessageHandler(() => _handler);

            return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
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

        [Test]
        public void Then_The_Report_Store_Uses_The_SharePoint_Credential_And_Not_The_Database_Credential()
        {
            var sharePointCredential = _provider.GetRequiredKeyedService<TokenCredential>(AddServiceRegistrationExtension.SharePointCredentialKey);
            var databaseCredential = new Mock<TokenCredential>().Object;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IOptions<TeamsNotificationConfiguration>>(Options.Create(_configuration));
            services.AddKeyedSingleton(AddServiceRegistrationExtension.SharePointCredentialKey, sharePointCredential);
            services.AddTeamsNotification();
            services.AddSingleton(databaseCredential);
            using var provider = services.BuildServiceProvider();

            provider.GetRequiredService<TokenCredential>().Should().BeSameAs(databaseCredential);
            provider.GetRequiredKeyedService<TokenCredential>(AddServiceRegistrationExtension.SharePointCredentialKey)
                .Should().BeSameAs(sharePointCredential);

            using var scope = provider.CreateScope();
            scope.ServiceProvider.GetRequiredService<IReportStore>().Should().BeOfType<SharePointReportStore>();
        }

        [Test]
        public void Then_The_Client_Secret_Credential_Is_Used_For_Cross_Tenant_Access()
        {
            using var provider = BuildProvider(stubSharePointCredential: false);
            ConfigureCrossTenantSettings(provider);

            var credential = provider.GetRequiredKeyedService<TokenCredential>(AddServiceRegistrationExtension.SharePointCredentialKey);

            credential.Should().BeOfType<ClientSecretCredential>();
            provider.GetRequiredKeyedService<TokenCredential>(AddServiceRegistrationExtension.SharePointCredentialKey).Should().BeSameAs(credential);
        }

        [TestCase("tenant", null, "vault", "secret")]
        [TestCase(null, "client", "vault", "secret")]
        [TestCase("tenant", "client", null, "secret")]
        [TestCase("tenant", "client", "vault", null)]
        [TestCase("tenant", "client", "vault", "secret")]
        public async Task Then_Incomplete_Cross_Tenant_Settings_Fail_On_Token_Request_Without_Falling_Back(
            string tenantId, string clientId, string keyVaultIdentifier, string keyVaultSecretName)
        {
            using var provider = BuildProvider(stubSharePointCredential: false);
            _configuration.SharePointTenantId = tenantId;
            _configuration.SharePointClientId = clientId;
            _configuration.SharePointClientSecretConfiguration = keyVaultIdentifier == null && keyVaultSecretName == null
                ? null
                : new SharePointClientSecretConfiguration
                {
                    KeyVaultIdentifier = keyVaultIdentifier,
                    KeyVaultSecretName = keyVaultSecretName
                };

            // resolving must not throw, otherwise the import service could not be constructed
            var credential = provider.GetRequiredKeyedService<TokenCredential>(AddServiceRegistrationExtension.SharePointCredentialKey);
            credential.Should().BeOfType<MisconfiguredTokenCredential>();

            var act = async () => await credential.GetTokenAsync(new TokenRequestContext(["scope"]), CancellationToken.None);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage(
                "SharePointTenantId, SharePointClientId and SharePointClientSecretConfiguration:KeyVaultIdentifier and KeyVaultSecretName must all be configured for cross-tenant SharePoint access, and the secret must be loaded.");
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

        private void ConfigureCrossTenantSettings(ServiceProvider provider)
        {
            _configuration.SharePointTenantId = "11111111-1111-1111-1111-111111111111";
            _configuration.SharePointClientId = "22222222-2222-2222-2222-222222222222";
            _configuration.SharePointClientSecretConfiguration = new SharePointClientSecretConfiguration
            {
                KeyVaultIdentifier = "example-vault",
                KeyVaultSecretName = "SharePointClientSecret"
            };
            provider.GetRequiredService<SharePointClientSecretHolder>().Value = "test-only-client-secret";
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
